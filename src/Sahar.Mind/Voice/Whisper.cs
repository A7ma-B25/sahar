using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text.Json;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Download;
using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Mind.Voice;

namespace Sahar.Mind.Voice;

/// <summary>
/// 0.23 her local ear: the official whisper.cpp server (v1.9.2, bundled under <c>runtime\whisper</c>) as a child on
/// 127.0.0.1 with a random port, inside her kill-on-close job, below-normal priority; the pinned small multilingual model
/// and silero VAD under <c>%LocalAppData%\Sahar\ear</c>, downloaded on first use and checked against their SHA-256. It
/// hears «سحر» before anything may leave the PC, and is her fallback understanding offline. Its output is never read or
/// logged; transcripts never reach the log.
/// </summary>
internal sealed class WhisperHost : IAsyncDisposable
{
    private readonly bool big;
    /// <summary>1ب: the larger ear leaves the RAM after 5 quiet minutes (it stayed until her brain closed); the small one waits for «سحر».</summary>
    private readonly Timer? _rest;
    private long _usedAt;
    private int _hearing;

    /// <summary>25/12: her larger ear on the graphics card: 0.2 s for his words where the processor took 19. The file that does it stands beside whisper's own
    /// and is named to it only when there is a card, so the small ear never wakes one.</summary>
    private readonly Func<Task<string?>>? _card;
    private bool _onCard, _noCard;
    private static string CardFile => Path.Combine(Path.GetDirectoryName(Exe)!, "gpu", "ggml-vulkan.dll");

    public WhisperHost(bool big = false, Func<Task<string?>>? card = null)
    {
        this.big = big;
        _card = card;
        if (big) _rest = new Timer(_ => Rest(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }

    private void Rest()
    {
        if (Volatile.Read(ref _hearing) > 0 || Environment.TickCount64 - Volatile.Read(ref _usedAt) < TimeSpan.FromMinutes(5).TotalMilliseconds || !_gate.Wait(0)) return;
        try
        {
            if (_up is null) return;
            Stop();
            MindLog.Write("ear: larger model rests");
        }
        finally { _gate.Release(); }
    }

    private readonly WhisperPins _pins = WhisperPins.Load();
    private string? _bigPath;   // 0.34.1: the larger model, once found and checked
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly HttpClient _http = new(new SocketsHttpHandler { UseProxy = false }) { Timeout = Timeout.InfiniteTimeSpan };
    private Process? _server;
    /// <summary>Audit 2026-12-12: the server once it answered (_server is set at its start, so Stop can end it while it loads).</summary>
    private Process? _up;
    private int _port;
    private CancellationTokenSource? _download;

    public string ModelPath => big ? _bigPath ?? "" : Path.Combine(MindPaths.Ear, _pins.Model.File);
    public string VadPath => Path.Combine(MindPaths.Ear, _pins.Vad.File);
    public static string Exe => Path.Combine(AppContext.BaseDirectory, "runtime", "whisper", "whisper-server.exe");

    /// <summary>The model and the VAD are both there in full (their checked sizes).</summary>
    public bool ModelReady => Ready(ModelPath, _pins.Model.Bytes) && Ready(VadPath, _pins.Vad.Bytes);
    public bool RuntimeReady => File.Exists(Exe);
    public long ModelBytes => _pins.Model.Bytes + _pins.Vad.Bytes;
    public long ModelDone { get; private set; }
    public string? DownloadState { get; private set; }

    private static bool Ready(string path, long bytes)
    {
        try { return File.Exists(path) && new FileInfo(path).Length == bytes; } catch (IOException) { return false; }
    }

    /// <summary>Downloads both files (his wake word turned on is his yes); progress through <paramref name="changed"/>.</summary>
    public async Task<bool> DownloadAsync(Action changed, CancellationToken ct)
    {
        if (ModelReady) return true;
        if (_download is not null) return false;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        _download = cts;
        try
        {
            Directory.CreateDirectory(MindPaths.Ear);
            var dl = new Downloader(new SocketsHttpHandler { AllowAutoRedirect = false }, () => DateTimeOffset.Now, FreeBytes);
            long before = 0;
            foreach (var m in new[] { _pins.Vad, _pins.Model })
            {
                var file = Path.Combine(MindPaths.Ear, m.File);
                if (Ready(file, m.Bytes)) { before += m.Bytes; continue; }
                DownloadState = "downloading";
                changed();
                var plan = new DownloadPlan("ear-" + m.Id, WhisperPins.Url(m), file, m.Bytes, m.Sha256, DateTimeOffset.Now);
                long done0 = before;
                var r = await dl.RunResumingAsync(plan, new Progress(p => { ModelDone = done0 + p.Done; changed(); }), cts.Token);
                MindLog.Write($"ear: download {m.Id} {r.State}");
                if (r.State != "done") { DownloadState = r.State; changed(); return false; }
                before += m.Bytes;
            }
            ModelDone = ModelBytes;
            DownloadState = "done";
            changed();
            return true;
        }
        catch (OperationCanceledException) { DownloadState = "paused"; changed(); return false; }
        catch (Exception e) when (e is IOException or HttpRequestException or UnauthorizedAccessException)
        {
            MindLog.Write($"ear: download failed ({e.GetType().Name})");
            DownloadState = "failed";
            changed();
            return false;
        }
        finally { _download = null; }
    }

    private sealed class Progress(Action<DownloadProgress> on) : IProgress<DownloadProgress>
    {
        public void Report(DownloadProgress value) => on(value);
    }

    private static long FreeBytes(string dir)
    {
        try { return new DriveInfo(Path.GetPathRoot(dir)!).AvailableFreeSpace; } catch (Exception) { return long.MaxValue; }
    }

    private async Task<bool> EnsureAsync(CancellationToken ct)
    {
        if (_up is { HasExited: false }) return true;
        await _gate.WaitAsync(ct);
        try
        {
            if (_up is { HasExited: false }) return true;
            if (big && _bigPath is null)
            {
                if (_pins.Large is not { } pin) return false;
                _bigPath = await Task.Run(() => EarFinder.Resolve([Native.Downloads()], MindPaths.Ear, pin, Sha256), ct);
                if (_bigPath is null) return false;
                MindLog.Write("ear: larger model found");
            }
            if (!RuntimeReady || !(big ? Ready(VadPath, _pins.Vad.Bytes) : ModelReady)) return false;
            if (_server is { HasExited: false } old) { try { old.Kill(); } catch (Exception) { } }   // a start that never answered
            _up = null;
            _port = FreePort();
            var card = _card is null || _noCard || !File.Exists(CardFile) ? null : await _card();
            _onCard = card is not null;
            var psi = new ProcessStartInfo(Exe)
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = Path.GetDirectoryName(Exe)!,
                RedirectStandardError = true, RedirectStandardOutput = true,
            };
            if (card is not null) psi.Environment["GGML_BACKEND_PATH"] = CardFile;
            int threads = Math.Clamp(Environment.ProcessorCount / 2, 2, card is null ? 6 : 4);
            // whisper's own speech filter keeps noise from being read as words, and by its own 30 ms margin it cut the soft «س» of «سحر» off
            // (his recordings of 24/12/2026: her name in 13 of 20; with this margin in 16, and still none in 20 noises).
            const string SpeechPadMs = "400";
            foreach (var a in new[] { "-m", ModelPath, "--host", "127.0.0.1", "--port", _port.ToString(System.Globalization.CultureInfo.InvariantCulture),
                         "-t", threads.ToString(System.Globalization.CultureInfo.InvariantCulture), "-l", "ar", "-nt", "--vad", "--vad-model", VadPath, "--vad-speech-pad-ms", SpeechPadMs })
                psi.ArgumentList.Add(a);
            if (card is not null) { psi.ArgumentList.Add("--device"); psi.ArgumentList.Add(card); }   // the same numbers as llama-server's Vulkan0, Vulkan1
            var sw = Stopwatch.StartNew();
            var p = Process.Start(psi);
            if (p is null) return false;
            Native.KillWithMe(p.Handle);
            try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception) { }
            p.OutputDataReceived += (_, _) => { };   // drained, never read
            p.ErrorDataReceived += (_, _) => { };
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            _server = p;
            try
            {
                for (int i = 0; i < 120 && !p.HasExited; i++)
                {
                    try
                    {
                        using var res = await _http.GetAsync($"http://127.0.0.1:{_port}/health", ct);
                        if (res.IsSuccessStatusCode) { MindLog.Write($"ear: whisper ready {sw.ElapsedMilliseconds}ms{(_onCard ? " (card)" : "")}"); _up = p; return true; }
                    }
                    catch (HttpRequestException) { }
                    await Task.Delay(500, ct);
                }
            }
            catch (OperationCanceledException)
            {
                try { p.Kill(); } catch (Exception) { }
                _server = null;
                throw;
            }
            MindLog.Write("ear: whisper did not start");
            try { p.Kill(); } catch (Exception) { }
            _server = null;
            return false;
        }
        finally { _gate.Release(); }
    }

    /// <summary>25/12: his dictation starts it while he speaks, so its loading is not waited for after his last word.</summary>
    public async Task WarmAsync(CancellationToken ct)
    {
        Volatile.Write(ref _usedAt, Environment.TickCount64);   // it does not rest while he speaks
        // on the card the very first sound after a new driver takes ten seconds (it prepares its programs): a second of silence takes it
        if (await EnsureAsync(ct) && _onCard && Interlocked.Exchange(ref _warmed, 1) == 0) await TranscribeAsync(Sahar.Core.Mind.Voice.Wav.Write(new short[16000]), null, null, ct, vad: false);
    }

    private int _warmed;

    /// <summary>What local whisper hears in <paramref name="wav"/> (the first <paramref name="durationMs"/> only when
    /// given); null when it could not run.</summary>
    public async Task<string?> TranscribeAsync(byte[] wav, string? prompt, int? durationMs, CancellationToken ct, string language = "ar", int limitSeconds = 30, bool vad = true)
    {
        var (text, card) = await OnceAsync(wav, prompt, durationMs, ct, language, limitSeconds, vad);
        if (text is not null || !card) return text;
        // The card failed him (its memory is full, its driver fell): his words are heard on the processor, and so are the next ones.
        MindLog.Write("ear: the card failed, the processor hears from now on");
        _noCard = true;
        await _gate.WaitAsync(ct);
        try { if (_onCard) Stop(); } finally { _gate.Release(); }   // not the processor's, when another of his pieces already started it
        return (await OnceAsync(wav, prompt, durationMs, ct, language, limitSeconds, vad)).Text;
    }

    /// <summary>One try: what it heard, and whether it was the card's.</summary>
    private async Task<(string? Text, bool Card)> OnceAsync(byte[] wav, string? prompt, int? durationMs, CancellationToken ct, string language, int limitSeconds, bool vad)
    {
        Interlocked.Increment(ref _hearing);
        bool card = false;
        try
        {
            bool up = await EnsureAsync(ct);
            card = _onCard;
            if (!up) return (null, card);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(TimeSpan.FromSeconds(limitSeconds));
            using var form = Form(wav, prompt, durationMs is { } d ? ("duration", d.ToString(System.Globalization.CultureInfo.InvariantCulture)) : null);
            form.Add(new StringContent(language), "language");
            if (!vad) form.Add(new StringContent("false"), "vad");
            using var res = await _http.PostAsync($"http://127.0.0.1:{_port}/inference", form, limit.Token);
            return (res.IsSuccessStatusCode ? Text(await res.Content.ReadAsStringAsync(limit.Token)) : null, card);
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException && !ct.IsCancellationRequested) { return (null, card); }
        finally { Volatile.Write(ref _usedAt, Environment.TickCount64); Interlocked.Decrement(ref _hearing); }
    }

    internal static MultipartFormDataContent Form(byte[] wav, string? prompt, (string, string)? extra = null)
    {
        var form = new MultipartFormDataContent();
        var file = new ByteArrayContent(wav);
        file.Headers.ContentType = new MediaTypeHeaderValue("audio/wav");
        form.Add(file, "file", "audio.wav");
        form.Add(new StringContent("json"), "response_format");
        form.Add(new StringContent("0"), "temperature");
        if (!string.IsNullOrWhiteSpace(prompt)) form.Add(new StringContent(prompt), "prompt");
        if (extra is { } x) form.Add(new StringContent(x.Item2), x.Item1);
        return form;
    }

    internal static string? Text(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            return doc.RootElement.TryGetProperty("text", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()!.Trim() : null;
        }
        catch (JsonException) { return null; }
    }

    private static string? Sha256(string path)
    {
        try
        {
            using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 20, FileOptions.SequentialScan);
            return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(fs));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    public void Stop()
    {
        try { if (_server is { HasExited: false } p) p.Kill(); } catch (Exception) { }
        _server = _up = null;
    }

    public ValueTask DisposeAsync()
    {
        _rest?.Dispose();
        _download?.Cancel();
        Stop();
        _http.Dispose();
        return ValueTask.CompletedTask;
    }
}

/// <summary>
/// 0.23 his words after «سحر»: Groq's Whisper (<c>whisper-large-v3-turbo</c>, Arabic) with his own Groq key, his learning
/// file as the prompt. Codes: ok | no-key | key-bad | quota | offline | timeout | http-NNN. The audio and the text are never
/// logged; CI's loopback base stands in for Groq.
/// </summary>
internal sealed class GroqEar
{
    public const string Model = "whisper-large-v3-turbo";
    private readonly HttpClient _http = new(new SocketsHttpHandler { UseProxy = ProviderProfiles.TestBase is null, AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(10) })
    { Timeout = Timeout.InfiniteTimeSpan };

    public static Uri Url() => new(ProviderProfiles.Groq().BaseUrl, "audio/transcriptions");

    public async Task<(string? Text, string Code)> TranscribeAsync(byte[] wav, string? key, string? prompt, CancellationToken ct)
    {
        if (key is null) return (null, "no-key");
        var sw = Stopwatch.StartNew();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            using var form = WhisperHost.Form(wav, prompt);
            form.Add(new StringContent(Model), "model");
            form.Add(new StringContent("ar"), "language");
            using var req = new HttpRequestMessage(HttpMethod.Post, Url()) { Content = form };
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
            using var res = await _http.SendAsync(req, limit.Token);
            var code = res.IsSuccessStatusCode ? "ok" : res.StatusCode switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => "key-bad",
                HttpStatusCode.TooManyRequests => "quota",
                _ => "http-" + ((int)res.StatusCode).ToString(System.Globalization.CultureInfo.InvariantCulture),
            };
            MindLog.Write($"ear: groq {code} {sw.ElapsedMilliseconds}ms");
            if (code != "ok") return (null, code);
            return (WhisperHost.Text(await res.Content.ReadAsStringAsync(limit.Token)), "ok");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { MindLog.Write("ear: groq timeout"); return (null, "timeout"); }
        catch (HttpRequestException e) { MindLog.Write($"ear: groq offline ({e.HttpRequestError})"); return (null, "offline"); }
    }
}
