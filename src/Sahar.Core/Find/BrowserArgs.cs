using Sahar.Core.Jobs;

namespace Sahar.Core.Find;

/// <summary>
/// 0.32.1 (probe 3) her window's Lock, the parts that are text: the browser flags, the policy every page gets on top of its
/// own, the headers taken off, and the script that removes what a page could send with. The window's own rules (GET only,
/// public https only, no frames of other sites, no downloads, …) are in <c>Sahar.Settings</c> <c>BrowserWindow</c>.
/// </summary>
public static class BrowserArgs
{
    /// <summary>Asked at the start of every run: the page rules let it through, the gate cannot find it. If the gate does not
    /// see it, or it loads, the gate is not in use: no search.</summary>
    public const string GateCheck = "https://gate-check.invalid/";

    public const string Csp = "connect-src https:; worker-src 'none'; form-action 'none'; object-src 'none'; frame-src https: about: data: blob:; webrtc 'block'";

    /// <summary>Where her page view may go: about:blank, or a public https page of the site her search chose for this load
    /// (<paramref name="chosen"/>: that host, or one of its own subdomains or parents, as «www.»). A page's own link, script,
    /// form or download to any other site is cut before it asks (UI find: a hostile page sent her to its link). Nothing
    /// chosen, or "" after about:blank: nowhere.</summary>
    public static bool MayGo(string uri, string? chosen)
    {
        if (uri == "about:blank") return true;
        if (string.IsNullOrEmpty(chosen) || !Uri.TryCreate(uri, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps || !UrlGuard.PublicHost(uri)) return false;
        string h = u.IdnHost.TrimEnd('.').ToLowerInvariant(), c = chosen.TrimEnd('.').ToLowerInvariant();
        return h == c || h.EndsWith("." + c, StringComparison.Ordinal) || c.EndsWith("." + h, StringComparison.Ordinal);
    }

    /// <summary>Headers that make the browser itself send reports later, out of every page's sight.</summary>
    public static readonly string[] Drop = ["Reporting-Endpoints", "Report-To", "NEL", "Content-Security-Policy-Report-Only", "Cross-Origin-Opener-Policy-Report-Only",
        "Cross-Origin-Embedder-Policy-Report-Only", "Document-Policy-Report-Only", "Permissions-Policy-Report-Only", "Speculation-Rules"];

    /// <summary>Run in every document before its own scripts (a page may find a fresh realm, so <see cref="Csp"/> is the first line).</summary>
    public const string Script = """
        (() => { for (const n of ['RTCPeerConnection','webkitRTCPeerConnection','WebSocket','WebSocketStream','WebTransport','Worker','SharedWorker','fetchLater','PresentationRequest'])
          try { Object.defineProperty(globalThis, n, { value: undefined, configurable: false, writable: false }); } catch {}
          for (const [p, n] of [[Navigator.prototype, 'serviceWorker'], [Navigator.prototype, 'sendBeacon'], [Navigator.prototype, 'clipboard'], [Navigator.prototype, 'registerProtocolHandler']])
            try { Object.defineProperty(p, n, { value: undefined, configurable: false }); } catch {}
          try { Object.defineProperty(globalThis, 'print', { value: () => {}, configurable: false, writable: false }); } catch {} })();
        """;

    /// <summary>Every flag, in one place: the gate for everything (loopback too), no name lookups of its own, no UDP.</summary>
    public static string For(int gatePort) => string.Join(' ',
        $"--proxy-server=http://127.0.0.1:{gatePort}", "--proxy-bypass-list=\"<-loopback>\"",
        "--host-resolver-rules=\"MAP * ~NOTFOUND , EXCLUDE 127.0.0.1\"",
        "--force-webrtc-ip-handling-policy=disable_non_proxied_udp", "--webrtc-ip-handling-policy=disable_non_proxied_udp",
        "--disable-quic", "--dns-prefetch-disable", "--no-pings",
        "--disable-background-networking", "--disable-component-update", "--disable-domain-reliability", "--disable-sync",
        "--disable-client-side-phishing-detection", "--disable-default-apps", "--disable-extensions", "--no-first-run", "--disable-breakpad",
        // One flag: Chromium keeps only the last of several.
        "--disable-features=msSmartScreenProtection,AutofillServerCommunication,OptimizationHints,MediaRouter,DialMediaRouteProvider,Prerender2,"
            + "IsolateSandboxedIframes,Reporting,NetworkErrorLogging,WebTransport,DnsOverHttps,AsyncDns,BackgroundFetch,FetchLaterAPI,SharedArrayBuffer");
}
