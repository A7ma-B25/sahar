using System.Diagnostics;
using System.Net;
using System.Text;
using System.Text.Json;
using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Turn;

namespace Sahar.Mind.Tools;

/// <summary>
/// 0.19 spec §8: the two built-in media tools. <c>image.make</c>: Pollinations (no key; one picture at a time, at least
/// 45 s apart — a 402 or 429 says how long to wait, she tells him, no retry, no queue). <c>voice.make</c>: Groq's Saudi
/// Orpheus voice with his 0.17 key (≤ 200 characters). Both go through the system proxy (his VPN), 90 s at most, and save
/// into <c>Pictures\Sahar</c>. Logs codes and ms only — never a prompt, a word or a file name.
/// </summary>
internal sealed class MediaHost
{
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(90);
    /// <summary>45 s (Pollinations' published per-IP gap). CI only (with the loopback test base): <c>SAHAR_MIND_IMAGE_GAP_S</c>.</summary>
    public static readonly TimeSpan ImageGap = ProviderProfiles.TestBase is not null && int.TryParse(Environment.GetEnvironmentVariable("SAHAR_MIND_IMAGE_GAP_S"), out var g) && g is >= 0 and <= 45
        ? TimeSpan.FromSeconds(g) : TimeSpan.FromSeconds(45);
    public const string Voice = "noura";
    /// <summary>0.25 bug 24: the wait before the one retry when Pollinations is busy. CI (loopback test base only):
    /// <c>SAHAR_MIND_IMAGE_RETRY_S</c> (0–10).</summary>
    public static readonly TimeSpan ImageRetry = ProviderProfiles.TestBase is not null && int.TryParse(Environment.GetEnvironmentVariable("SAHAR_MIND_IMAGE_RETRY_S"), out var rs) && rs is >= 0 and <= 10
        ? TimeSpan.FromSeconds(rs) : MediaTools.ImageRetryAfter;

    private readonly HttpClient _images = new(new SocketsHttpHandler { UseProxy = ProviderProfiles.TestBase is null, AllowAutoRedirect = true, MaxAutomaticRedirections = 3, ConnectTimeout = TimeSpan.FromSeconds(15) })
    { Timeout = Timeout.InfiniteTimeSpan };
    private readonly HttpClient _groq = new(new SocketsHttpHandler { UseProxy = ProviderProfiles.TestBase is null, AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(15) })
    { Timeout = Timeout.InfiniteTimeSpan };
    private DateTimeOffset _lastImage = DateTimeOffset.MinValue;
    private readonly VoiceQuota _voiceQuota = new();
    /// <summary>Groq said «none left today»: voice.make is not offered again until tomorrow (she said so once).</summary>
    public bool VoiceOutToday => _voiceQuota.Out(DateOnly.FromDateTime(DateTime.Now));

    /// <summary>Pictures\Sahar (created on first use).</summary>
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Sahar");

    /// <summary>0.20: the quiet check (by itself at her start, after a change, again later after a failure, or «جرّب»):
    /// Pollinations' model list — no prompt, no picture, and the 45 s gap stays free. Codes: ok | network | http-NNN.</summary>
    public async Task<string> CheckImageAsync(CancellationToken ct) => await ListAsync(_images, MediaTools.ImageCheckUri(), null, "image", ct);

    /// <summary>A GET of a list: ok | network | key-bad | http-NNN (logs the code and ms only).</summary>
    private static async Task<string> ListAsync(HttpClient http, Uri uri, string? key, string kind, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(TimeSpan.FromSeconds(20));
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, uri);
            if (key is not null) req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", key);
            using var res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            var code = res.IsSuccessStatusCode ? "ok" : res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden && key is not null ? "key-bad" : MediaTools.HttpCode((int)res.StatusCode);
            MindLog.Write($"tool: {kind} check {code} {sw.ElapsedMilliseconds}ms");
            return code;
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { MindLog.Write($"tool: {kind} check network (timeout)"); return "network"; }
        catch (HttpRequestException e) { MindLog.Write($"tool: {kind} check network ({e.HttpRequestError})"); return "network"; }
    }

    /// <summary><paramref name="progress"/>: inside Pollinations' 45 s gap she waits the rest herself and says so once
    /// (0.20: his test got a refusal instead).</summary>
    public async Task<MindToolResult> ImageAsync(string prompt, bool save, Action<string>? progress, CancellationToken ct)
    {
        var since = DateTimeOffset.UtcNow - _lastImage;
        if (since < ImageGap)
        {
            progress?.Invoke(ToolTemplates.ImagePreparing);
            await Task.Delay(ImageGap - since, ct);
        }
        var sw = Stopwatch.StartNew();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Limit);
        try
        {
            _lastImage = DateTimeOffset.UtcNow;
            var res = await _images.GetAsync(MediaTools.ImageUri(prompt, Random.Shared.Next(1, int.MaxValue)), HttpCompletionOption.ResponseHeadersRead, limit.Token);
            MindLog.Write($"tool: image {(int)res.StatusCode} {sw.ElapsedMilliseconds}ms");
            // 0.25 bug 24: busy (5xx) — one more try after a short wait, then a plain «busy, try later».
            if (MediaTools.ImageBusy((int)res.StatusCode))
            {
                res.Dispose();
                await Task.Delay(ImageRetry, limit.Token);
                _lastImage = DateTimeOffset.UtcNow;
                res = await _images.GetAsync(MediaTools.ImageUri(prompt, Random.Shared.Next(1, int.MaxValue)), HttpCompletionOption.ResponseHeadersRead, limit.Token);
                MindLog.Write($"tool: image retry {(int)res.StatusCode} {sw.ElapsedMilliseconds}ms");
                if (MediaTools.ImageBusy((int)res.StatusCode))
                {
                    res.Dispose();
                    return new MindToolResult(false, "none", ToolTemplates.ImageBusy, Error: "busy");
                }
            }
            using var _res = res;
            if (res.StatusCode is HttpStatusCode.PaymentRequired or HttpStatusCode.TooManyRequests) return Wait(RetryAfter(res) ?? 45);
            if (!res.IsSuccessStatusCode) return Fail(MediaTools.HttpCode((int)res.StatusCode));
            var bytes = await res.Content.ReadAsByteArrayAsync(limit.Token);
            string? ext = bytes is [0xFF, 0xD8, 0xFF, ..] ? "jpg" : bytes is [0x89, 0x50, 0x4E, 0x47, ..] ? "png" : null;
            if (ext is null || bytes.Length > 20 << 20) return Fail("failed");
            if (!save) return new MindToolResult(true, "image", ToolTemplates.MindDone(MediaTools.Image));
            var name = Save("image", bytes, ext);
            return name is null ? Fail("failed") : new MindToolResult(true, "image", ToolTemplates.MindDone(MediaTools.Image), File: name);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { MindLog.Write("tool: image timeout"); return new(false, "none", ToolTemplates.ToolTimeout, Error: "timeout"); }
        catch (HttpRequestException e) { MindLog.Write($"tool: image offline ({e.HttpRequestError})"); return new(false, "none", ToolTemplates.NoInternet, Error: "offline"); }
    }

    /// <summary>The voice check. <paramref name="speak"/>: one short line (one of the day's requests; the only way to learn
    /// whether he accepted the model's terms) — else Groq's model list (key and network only). Codes: ok | no-key |
    /// key-bad | terms | quota | network | http-NNN | failed.</summary>
    public async Task<string> CheckVoiceAsync(string? key, bool speak, CancellationToken ct)
    {
        if (key is null) return "no-key";
        if (!speak) return await ListAsync(_groq, MediaTools.VoiceCheckUri(), key, "voice", ct);
        var r = await VoiceAsync("أهلين", key, save: false, ct);
        return r.Ok ? "ok" : r.Error is "offline" or "timeout" ? "network" : r.Error ?? "failed";
    }

    public async Task<MindToolResult> VoiceAsync(string text, string? key, bool save, CancellationToken ct)
    {
        text = text.Trim();
        if (key is null) return new(false, "none", ToolTemplates.Unavailable, Error: "no-key");
        if (text.Length > MediaTools.VoiceMax) return new(false, "none", ToolTemplates.VoiceTooLong, Error: "too-long");
        var sw = Stopwatch.StartNew();
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Limit);
        try
        {
            using var body = new MemoryStream();
            using (var w = new Utf8JsonWriter(body))
            {
                w.WriteStartObject();
                w.WriteString("model", MediaTools.VoiceModel);
                w.WriteString("input", text);
                w.WriteString("voice", Voice);
                w.WriteString("response_format", "wav");
                w.WriteEndObject();
            }
            using var req = new HttpRequestMessage(HttpMethod.Post, MediaTools.VoiceUri()) { Content = new ByteArrayContent(body.ToArray()) };
            req.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
            req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", key);
            using var res = await _groq.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, limit.Token);
            MindLog.Write($"tool: voice {(int)res.StatusCode} {sw.ElapsedMilliseconds}ms");
            if (res.StatusCode == HttpStatusCode.TooManyRequests)
            {
                _voiceQuota.MarkOut(DateOnly.FromDateTime(DateTime.Now));
                return new(false, "none", ToolTemplates.VoiceOut, Error: "quota");
            }
            if (res.StatusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden) return new(false, "none", ToolTemplates.ToolFailed, Error: "key-bad");
            if (!res.IsSuccessStatusCode)
            {
                // 0.20: a 400 may be «accept the model's terms first»: its first 4 KB are read for that word only (never logged).
                string? answer = null;
                if (res.StatusCode == HttpStatusCode.BadRequest)
                {
                    var buf = new byte[4096];
                    await using var st = await res.Content.ReadAsStreamAsync(limit.Token);
                    int got = 0, r;
                    while (got < buf.Length && (r = await st.ReadAsync(buf.AsMemory(got), limit.Token)) > 0) got += r;
                    answer = Encoding.UTF8.GetString(buf, 0, got);
                }
                var code = MediaTools.VoiceCode((int)res.StatusCode, answer);
                return new(false, "none", code == "terms" ? ToolTemplates.VoiceTerms : ToolTemplates.ToolFailed, Error: code);
            }
            var bytes = await res.Content.ReadAsByteArrayAsync(limit.Token);
            if (bytes is not [0x52, 0x49, 0x46, 0x46, ..] || bytes.Length > 30 << 20) return Fail("failed");   // RIFF
            if (!save) return new MindToolResult(true, "voice", ToolTemplates.MindDone(MediaTools.Voice));
            var name = Save("voice", bytes, "wav");
            return name is null ? Fail("failed") : new MindToolResult(true, "voice", ToolTemplates.MindDone(MediaTools.Voice), File: name);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { MindLog.Write("tool: voice timeout"); return new(false, "none", ToolTemplates.ToolTimeout, Error: "timeout"); }
        catch (HttpRequestException e) { MindLog.Write($"tool: voice offline ({e.HttpRequestError})"); return new(false, "none", ToolTemplates.NoInternet, Error: "offline"); }
    }

    private static MindToolResult Wait(int seconds) =>
        new(false, "none", ToolTemplates.ImageWait(Math.Clamp(seconds, 1, 3600)), Error: "wait:" + Math.Clamp(seconds, 1, 3600).ToString(System.Globalization.CultureInfo.InvariantCulture));

    private static MindToolResult Fail(string code) => new(false, "none", ToolTemplates.ToolFailed, Error: code);

    private static int? RetryAfter(HttpResponseMessage res)
    {
        if (res.Headers.RetryAfter is { } ra)
        {
            if (ra.Delta is { } d) return (int)Math.Ceiling(d.TotalSeconds);
            if (ra.Date is { } at) return (int)Math.Ceiling((at - DateTimeOffset.UtcNow).TotalSeconds);
        }
        return null;
    }

    /// <summary>Saves into Pictures\Sahar as sahar-&lt;kind&gt;-yyyyMMdd-HHmmss(.n).ext; the bare name, or null.</summary>
    private static string? Save(string kind, byte[] bytes, string ext)
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var stem = Path.GetFileNameWithoutExtension(MediaTools.FileName(kind, DateTimeOffset.Now));
            for (int i = 1; i < 60; i++)
            {
                var name = stem + (i == 1 ? "" : "-" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)) + "." + ext;
                var path = Path.Combine(Folder, name);
                try
                {
                    using var f = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
                    f.Write(bytes);
                    return name;
                }
                catch (IOException) when (File.Exists(path)) { }
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { MindLog.Write($"tool: {kind} not saved ({e.GetType().Name})"); }
        return null;
    }
}
