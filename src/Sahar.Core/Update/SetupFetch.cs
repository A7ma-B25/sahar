using System.Net;
using System.Net.Http.Headers;

namespace Sahar.Core.Update;

/// <summary>The network gave nothing for several tries in a row (the part is kept; a later try continues it).</summary>
public sealed class SetupFetchGaveUp(Exception last) : IOException("network", last);

/// <summary>A refusal that trying again would not fix: an address outside the rules, a too-big answer, a 4xx.</summary>
public sealed class SetupFetchRefused(string reason) : Exception(reason);

/// <summary>
/// 0.19.1 (owner, 2026-11-29: "every time the internet gets weak the update starts again from zero"): downloads the
/// setup into <c>part</c>, continuing from the bytes already there. A dropped or silent connection (no bytes for
/// <see cref="ReadTimeout"/>), a 5xx or a 429 is tried again with a Range for the rest, after short waits; it gives up
/// (an <see cref="IOException"/>, the part kept for the next try) only after <see cref="MaxDryTries"/> tries in a row
/// brought nothing. A whole (200) answer to a Range starts the part over; 416 means the part is already complete.
/// Redirects are followed by hand and every hop must pass <c>hopAllowed(url, hop)</c>. The caller checks the SHA-256.
/// </summary>
public sealed class SetupFetch(HttpMessageHandler handler, Func<string, int, bool> hopAllowed)
{
    private const int MaxHops = 5;
    private static readonly int[] WaitSeconds = [2, 5, 10, 20, 30];
    private readonly HttpClient _http = new(handler, disposeHandler: false) { Timeout = Timeout.InfiniteTimeSpan };

    public TimeSpan ReadTimeout { get; init; } = TimeSpan.FromSeconds(60);
    public long MaxBytes { get; init; } = 200L << 20;
    public int MaxDryTries { get; init; } = 6;
    public Func<TimeSpan, CancellationToken, Task> Wait { get; init; } = Task.Delay;

    /// <summary>The part's final length. <paramref name="progress"/>: bytes so far and the whole file's length.</summary>
    public async Task<long> RunAsync(string url, string part, Action<long, long?>? progress, CancellationToken ct)
    {
        int dry = 0;
        while (true)
        {
            long before = File.Exists(part) ? new FileInfo(part).Length : 0;
            try
            {
                if (await TryAsync(url, part, before, progress, ct) is { } done) return done;
            }
            catch (Exception e) when (!ct.IsCancellationRequested && e.HResult is not (UpdateFailures.DiskFull or UpdateFailures.HandleDiskFull)   // 1ج: a full disk is itself, not the network
                && e is IOException or HttpRequestException or OperationCanceledException or BusyException)
            {
                long now = File.Exists(part) ? new FileInfo(part).Length : 0;
                dry = now > before ? 0 : dry + 1;
                if (dry >= MaxDryTries) throw new SetupFetchGaveUp(e);
                await Wait(TimeSpan.FromSeconds(WaitSeconds[Math.Min(dry, WaitSeconds.Length - 1)]), ct);
            }
        }
    }

    /// <summary>One request: the final length when the file is complete, null when the body ended short.</summary>
    private async Task<long?> TryAsync(string url, string part, long from, Action<long, long?>? progress, CancellationToken ct)
    {
        using var resp = await SendAsync(url, from, ct);
        int code = (int)resp.StatusCode;
        if (code == 416 && from > 0) return from;   // nothing left to send: the part is whole (its hash decides)
        if (code == 429 || code >= 500) throw new BusyException();
        if (!resp.IsSuccessStatusCode) throw new SetupFetchRefused($"HTTP {code}");
        if (resp.StatusCode != HttpStatusCode.PartialContent) from = 0;   // a whole answer: start the part over
        long? total = resp.Content.Headers.ContentLength is { } len ? from + len : null;
        if (total > MaxBytes) throw new SetupFetchRefused("setup too big");
        await using var file = new FileStream(part, FileMode.OpenOrCreate, FileAccess.Write, FileShare.Read, 1 << 16, useAsync: true);
        file.SetLength(from);
        file.Position = from;
        progress?.Invoke(from, total);
        await using var body = await resp.Content.ReadAsStreamAsync(ct);
        var buffer = new byte[81920];
        long done = from;
        while (true)
        {
            int n = await ReadAsync(body, buffer, ct);
            if (n == 0) break;
            done += n;
            if (done > MaxBytes) throw new SetupFetchRefused("setup too big");
            await file.WriteAsync(buffer.AsMemory(0, n), ct);
            progress?.Invoke(done, total);
        }
        await file.FlushAsync(CancellationToken.None);
        if (total is { } t && done < t) throw new IOException("short");
        return done;
    }

    private async Task<int> ReadAsync(Stream body, byte[] buffer, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(ReadTimeout);
        try { return await body.ReadAsync(buffer, cts.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new IOException("stalled"); }
    }

    private async Task<HttpResponseMessage> SendAsync(string url, long from, CancellationToken ct)
    {
        for (int hop = 0; hop <= MaxHops; hop++)
        {
            if (!hopAllowed(url, hop)) throw new SetupFetchRefused(hop == 0 ? "address not allowed" : "redirect not allowed");
            using var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.UserAgent.ParseAdd(UpdateRules.UserAgent);
            if (from > 0) req.Headers.Range = new RangeHeaderValue(from, null);
            using var connect = CancellationTokenSource.CreateLinkedTokenSource(ct);
            connect.CancelAfter(ReadTimeout);
            HttpResponseMessage resp;
            try { resp = await _http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, connect.Token); }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new IOException("no answer"); }
            int code = (int)resp.StatusCode;
            if (code is 301 or 302 or 303 or 307 or 308 && resp.Headers.Location is { } next)
            {
                url = new Uri(new Uri(url), next).ToString();
                resp.Dispose();
                continue;
            }
            return resp;
        }
        throw new SetupFetchRefused("too many redirects");
    }

    private sealed class BusyException : Exception;
}
