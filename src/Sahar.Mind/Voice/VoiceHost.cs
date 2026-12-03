using System.Diagnostics;
using System.Net;
using System.Text.Json;
using System.Threading.Channels;
using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Voice;

namespace Sahar.Mind.Voice;

/// <summary>
/// 0.23 «الرد بصوت» (spec §4): the sentences the engine hands her (already cut to 300 characters and cleaned) are made
/// into speech by Groq's Orpheus (the temporary voice, his key) one by one and played as soon as each is ready — the
/// next one is made while the last plays. <see cref="Stop"/> (his hotkey, «سحر», a new turn) silences her at once and
/// drops the rest. Offline, no key, a quota or any failure: the rest is dropped quietly (her words are written anyway);
/// nothing waits longer than 15 s. Logs codes and ms only.
/// </summary>
internal sealed class VoiceHost
{
    private readonly Func<string?> _key;
    private readonly Action<MindMsg> _send;
    private readonly bool _testMode;
    private readonly HttpClient _groq = new(new SocketsHttpHandler { UseProxy = ProviderProfiles.TestBase is null, AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(10) })
    { Timeout = Timeout.InfiniteTimeSpan };
    private readonly object _gate = new();
    private Channel<(string Id, string Text)>? _queue;
    private CancellationTokenSource? _cts;
    private string? _id;
    private volatile bool _speaking;
    private int _spoken;

    public VoiceHost(Func<string?> key, Action<MindMsg> send, bool testMode) => (_key, _send, _testMode) = (key, send, testMode);

    public bool Speaking => _speaking;
    /// <summary>Test mode: sentences she has spoken (made and started) since her start.</summary>
    public int Spoken => _spoken;

    public void Say(string id, string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return;
        lock (_gate)
        {
            if (_id != id) StopLocked();   // a new reply: the old one's rest goes
            _id = id;
            if (_queue is null)
            {
                _queue = Channel.CreateUnbounded<(string, string)>();
                _cts = new CancellationTokenSource();
                var q = _queue;
                var ct = _cts.Token;
                _ = Task.Run(() => RunAsync(id, q, ct));
            }
            _queue.Writer.TryWrite((id, text));
        }
    }

    /// <summary>0.29 her reply has no more sentences: when the last one is played she has finished (no wait for another).</summary>
    public void End(string id)
    {
        lock (_gate) if (_id == id) _queue?.Writer.TryComplete();
    }

    public void Stop()
    {
        lock (_gate) StopLocked();
    }

    private void StopLocked()
    {
        _cts?.Cancel();
        _queue?.Writer.TryComplete();
        _queue = null;
        _cts = null;
        Player.Stop();
        if (_speaking) { _speaking = false; _send(new MindMsg { T = "speaking", Phase = "off", Id = _id }); }
    }

    private async Task RunAsync(string id, Channel<(string Id, string Text)> q, CancellationToken ct)
    {
        Task<byte[]?>? next = null;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                byte[]? wav;
                if (next is not null) { wav = await next; next = null; }
                else
                {
                    if (!await q.Reader.WaitToReadAsync(ct)) break;
                    if (!q.Reader.TryRead(out var item)) continue;
                    wav = await MakeAsync(item.Text, ct);
                }
                if (wav is null) { Drop(q); break; }
                if (q.Reader.TryRead(out var after)) next = MakeAsync(after.Text, ct);   // the next sentence is made while this one plays
                if (!_speaking) { _speaking = true; _send(new MindMsg { T = "speaking", Phase = "on", Id = id }); }
                Interlocked.Increment(ref _spoken);
                bool played = Player.Play(wav);
                var length = Wav.Read(wav)?.Duration ?? TimeSpan.Zero;
                if (played) await Task.Delay(length + TimeSpan.FromMilliseconds(80), ct);
                if (next is null && q.Reader.Count == 0)
                {
                    // a short wait for the next sentence of the same reply; then she has finished talking
                    using var wait = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    wait.CancelAfter(TimeSpan.FromSeconds(4));
                    try { if (!await q.Reader.WaitToReadAsync(wait.Token)) break; }
                    catch (OperationCanceledException) when (!ct.IsCancellationRequested) { break; }
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (ChannelClosedException) { }
        finally
        {
            lock (_gate)
            {
                if (ReferenceEquals(_queue, q)) { _queue = null; _cts = null; }
                if (_speaking && _queue is null) { _speaking = false; _send(new MindMsg { T = "speaking", Phase = "off", Id = id, Ok = !ct.IsCancellationRequested }); }   // ok: she finished by herself
            }
        }
    }

    private static void Drop(Channel<(string Id, string Text)> q)
    {
        while (q.Reader.TryRead(out _)) { }
    }

    /// <summary>One sentence as Groq speech (≤ 200 characters per request: a longer sentence is cut at a word); null on any
    /// failure (offline, no key, quota, a bad answer).</summary>
    private async Task<byte[]?> MakeAsync(string text, CancellationToken ct)
    {
        var key = _key();
        if (key is null) { MindLog.Write("voice: no key, words only"); return null; }
        var t = text.Trim();
        if (t.Length > MediaTools.VoiceMax) t = t[..(t.LastIndexOf(' ', MediaTools.VoiceMax - 1) is var at and > 40 ? at : MediaTools.VoiceMax)];
        var sw = Stopwatch.StartNew();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            using var body = new MemoryStream();
            using (var w = new Utf8JsonWriter(body))
            {
                w.WriteStartObject();
                w.WriteString("model", MediaTools.VoiceModel);
                w.WriteString("input", t);
                w.WriteString("voice", MediaHostVoice);
                w.WriteString("response_format", "wav");
                w.WriteEndObject();
            }
            using var req = new HttpRequestMessage(HttpMethod.Post, MediaTools.VoiceUri()) { Content = new ByteArrayContent(body.ToArray()) };
            req.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", key);
            using var res = await _groq.SendAsync(req, limit.Token);
            MindLog.Write($"voice: groq {(int)res.StatusCode} {sw.ElapsedMilliseconds}ms");
            if (res.StatusCode != HttpStatusCode.OK) return null;
            var bytes = await res.Content.ReadAsByteArrayAsync(limit.Token);
            return bytes is [0x52, 0x49, 0x46, 0x46, ..] && bytes.Length < 30 << 20 ? bytes : null;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { MindLog.Write("voice: groq timeout, words only"); return null; }
        catch (HttpRequestException e) { MindLog.Write($"voice: offline, words only ({e.HttpRequestError})"); return null; }
    }

    private const string MediaHostVoice = Tools.MediaHost.Voice;
}
