using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;

namespace Sahar.Core.Jobs;

/// <summary>
/// Fetches one cited page herself, SSRF-safe, and returns its plain text for <see cref="QuoteCheck"/> (spec §9).
/// https only; redirects are followed by hand (≤ 3) and every hop is re-vetted: scheme, DNS, every resolved address.
/// Production wiring is <see cref="CreateHandler"/>, which dials only a vetted address (so a DNS change between the check
/// and the connect cannot reach a private one) while TLS still validates the original host. null = unreachable, never "not found".
/// Nothing here logs a URL, host or body. <paramref name="test"/> (0.27 Task 20, CI only — never in production): the names the
/// jarvis stage's fake serves on loopback (<see cref="TestHosts"/>); pass the same one to <see cref="CreateHandler"/>.
/// </summary>
public sealed class PageFetcher(HttpMessageHandler inner, Func<string, CancellationToken, Task<IPAddress[]>> resolve, TestHosts? test = null)
{
    // Bug 9: windows-1256, shift_jis & co. live in the code-pages provider (shared framework, AOT-safe); register it once.
    static PageFetcher() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public const int MaxRedirects = 3;
    public const int MaxBytes = 2 * 1024 * 1024;
    /// <summary>0.28: a page he gave her to study may be longer.</summary>
    public const int StudyMaxBytes = 5 * 1024 * 1024;
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(25);
    public static readonly TimeSpan StudyTimeout = TimeSpan.FromSeconds(20);
    /// <summary>Final fix wave I4: a fixed, browser-like User-Agent (fewer bot blocks on the pages he will read); no token names her.</summary>
    public const string UserAgent = "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36";

    /// <summary>2هـ-1: what the Mind host wants told about each page's raw text (scanned before the tags are stripped; it only counts).</summary>
    public Action<Sahar.Core.Security.InboundScan, string>? Seen { get; set; }

    public Task<string?> TextAsync(string url, CancellationToken ct) => TwiceAsync(url, MaxBytes, Timeout, study: false, ct);

    /// <summary>0.28 Task 4: the page as it is, for her article reader — the same walls, 5 MB, Arabic Windows pages too.</summary>
    public Task<string?> HtmlAsync(string url, CancellationToken ct) => TwiceAsync(url, StudyMaxBytes, StudyTimeout, study: true, ct);

    private async Task<string?> TwiceAsync(string url, int max, TimeSpan timeout, bool study, CancellationToken ct)
    {
        // A fault or a timeout is tried once more (his line is slow at times); an answer of any kind is final.
        for (var attempt = 0; ; attempt++)
        {
            using var budget = CancellationTokenSource.CreateLinkedTokenSource(ct);
            budget.CancelAfter(timeout);
            try { return await FetchAsync(url, max, study, budget.Token).ConfigureAwait(false); }
            // Everything the server (or a redirect it chose) can provoke — bad gzip/br bodies, over-long hosts, malformed Location —
            // is "unreachable". Only the caller's own cancellation propagates.
            catch (Exception) when (!ct.IsCancellationRequested) { if (attempt > 0) return null; }
        }
    }

    private async Task<string?> FetchAsync(string url, int max, bool study, CancellationToken ct)
    {
        using var http = new HttpClient(inner, disposeHandler: false) { Timeout = System.Threading.Timeout.InfiniteTimeSpan };
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)) return null;
        for (var hop = 0; ; hop++)
        {
            if (!await VettedAsync(uri, resolve, ct, test).ConfigureAwait(false)) return null;
            using var req = new HttpRequestMessage(HttpMethod.Get, uri);
            req.Headers.UserAgent.ParseAdd(UserAgent);
            req.Headers.Accept.ParseAdd("text/html,text/plain;q=0.9");
            using var res = await http.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
            if (res.StatusCode is HttpStatusCode.MovedPermanently or HttpStatusCode.Found or HttpStatusCode.SeeOther
                or HttpStatusCode.TemporaryRedirect or HttpStatusCode.PermanentRedirect)
            {
                if (hop >= MaxRedirects || res.Headers.Location is not { } loc) return null;
                uri = loc.IsAbsoluteUri ? loc : new Uri(uri, loc);
                continue;
            }
            if (res.StatusCode != HttpStatusCode.OK) return null;   // 0.32: only a 200 is the page (a 202 is a wall or "later")
            var type = res.Content.Headers.ContentType?.MediaType;
            if (!string.Equals(type, "text/html", StringComparison.OrdinalIgnoreCase)
                && !string.Equals(type, "text/plain", StringComparison.OrdinalIgnoreCase)) return null;
            if (res.Content.Headers.ContentLength > max) return null;

            var body = await ReadCappedAsync(res.Content, max, ct).ConfigureAwait(false);
            if (body is null) return null;
            if (DecodeBody(body, res.Content.Headers.ContentType?.CharSet) is not { } decoded) return null;   // a charset it cannot read: ⚠
            // R29: scan what the page says (tags, head and scripts dropped, entities decoded), hidden letters still in it
            var pageText = HtmlText.WithInvisible(decoded);
            try { Seen?.Invoke(Sahar.Core.Security.Inbound.Scan(pageText, []), pageText); }
            catch (Exception) { }   // a counter that fails never costs the page
            var text = study ? decoded : Sahar.Core.Mind.Tools.ToolOutput.Visible(pageText);
            return string.IsNullOrWhiteSpace(text) ? null : text;
        }
    }

    private static async Task<byte[]?> ReadCappedAsync(HttpContent content, int max, CancellationToken ct)
    {
        await using var s = await content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var ms = new MemoryStream();
        var buf = new byte[16 * 1024];
        int n;
        while ((n = await s.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
        {
            if (ms.Length + n > max) return null;
            ms.Write(buf, 0, n);
        }
        return ms.ToArray();
    }

    /// <summary>The body in its declared charset (none = UTF-8). Final fix wave I4: a charset this build cannot decode (e.g.
    /// windows-1256 without the code-pages provider) is null = unreachable (⚠), never a silent UTF-8 decode whose garbage would
    /// read as «the quote is not on the page» (✖).</summary>
    private static string? DecodeBody(byte[] body, string? charset)
    {
        Encoding enc = Encoding.UTF8;
        if (string.IsNullOrWhiteSpace(charset)) charset = MetaCharset(body);
        if (!string.IsNullOrWhiteSpace(charset))
        {
            var name = charset.Trim('"', '\'', ' ');
            try { enc = Encoding.GetEncoding(name.Equals("utf8", StringComparison.OrdinalIgnoreCase) ? "utf-8" : name); }
            catch (ArgumentException) { return null; }
        }
        return enc.GetString(body).TrimStart('\uFEFF');
    }

    /// <summary>The charset a page names in its own start (old Arabic pages, no word of it in the header); null: none.</summary>
    private static string? MetaCharset(byte[] body)
    {
        if (body.AsSpan().StartsWith(Encoding.UTF8.Preamble)) return null;
        var head = Encoding.Latin1.GetString(body, 0, Math.Min(body.Length, 2048));
        // only inside a <meta ...> tag: a script, comment or URL further up may say "charset=" too
        int at = -1;
        for (int m = head.IndexOf("<meta", StringComparison.OrdinalIgnoreCase); m >= 0; m = head.IndexOf("<meta", m + 5, StringComparison.OrdinalIgnoreCase))
        {
            int end = head.IndexOf('>', m);
            if (end < 0) end = head.Length;
            at = head.IndexOf("charset=", m, end - m, StringComparison.OrdinalIgnoreCase);
            if (at >= 0) break;
        }
        if (at < 0) return null;
        var name = new string(head[(at + 8)..].TrimStart('"', '\'', ' ').TakeWhile(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_').ToArray());
        return name.Length is > 0 and < 30 ? name : null;
    }

    /// <summary>Scheme ok, and the host (a literal, or every address DNS gives) is non-empty and all public — or, under the
    /// tests only, one of <paramref name="test"/>'s names (https still required).</summary>
    internal static async Task<bool> VettedAsync(Uri uri, Func<string, CancellationToken, Task<IPAddress[]>> resolve, CancellationToken ct, TestHosts? test = null)
    {
        if (!UrlGuard.SchemeOk(uri)) return false;
        if (test?.Maps(uri.Host) == true) return true;
        var addrs = await AddressesAsync(uri.Host, resolve, ct).ConfigureAwait(false);
        return addrs.Length > 0 && addrs.All(UrlGuard.AddressOk);
    }

    private static async Task<IPAddress[]> AddressesAsync(string host, Func<string, CancellationToken, Task<IPAddress[]>> resolve, CancellationToken ct)
    {
        if (IPAddress.TryParse(host.Trim('[', ']'), out var literal)) return [literal];
        return await resolve(host, ct).ConfigureAwait(false);
    }

    /// <summary>The system DNS resolver, for production.</summary>
    public static Task<IPAddress[]> SystemResolve(string host, CancellationToken ct) => Dns.GetHostAddressesAsync(host, ct);

    /// <summary>
    /// Production handler: no proxy, no cookies, no automatic redirects, and a ConnectCallback that resolves again and
    /// dials only when every address is public — the socket goes to a vetted IP, TLS (SNI + certificate) still uses the request host.
    /// <paramref name="test"/> (CI only, <see cref="TestHosts"/>): its names dial 127.0.0.1; TLS is still validated as always.
    /// </summary>
    public static SocketsHttpHandler CreateHandler(Func<string, CancellationToken, Task<IPAddress[]>> resolve, TestHosts? test = null) => new()
    {
        AllowAutoRedirect = false,
        UseProxy = false,
        UseCookies = false,
        AutomaticDecompression = DecompressionMethods.All,
        ConnectTimeout = Timeout,
        ConnectCallback = async (ctx, ct) =>
        {
            var mapped = test?.Maps(ctx.DnsEndPoint.Host) == true;
            var addrs = mapped ? [IPAddress.Loopback] : await AddressesAsync(ctx.DnsEndPoint.Host, resolve, ct).ConfigureAwait(false);
            if (!mapped && (addrs.Length == 0 || !addrs.All(UrlGuard.AddressOk))) throw new HttpRequestException("address refused");
            Exception? last = null;
            foreach (var a in addrs)
            {
                var socket = new Socket(a.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                try
                {
                    await socket.ConnectAsync(new IPEndPoint(a, ctx.DnsEndPoint.Port), ct).ConfigureAwait(false);
                    return new NetworkStream(socket, ownsSocket: true);
                }
                catch (Exception e) when (e is SocketException) { socket.Dispose(); last = e; }
                catch { socket.Dispose(); throw; }
            }
            throw new HttpRequestException("connect failed", last);
        },
    };
}
