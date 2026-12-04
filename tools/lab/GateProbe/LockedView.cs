using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Web.WebView2.Core;
using Sahar.Core.Jobs;

namespace Sahar.Lab;

/// <summary>Control: no lock at all (proves a trick is alive). Gate: the proxy and the browser flags only. Lock: everything.</summary>
internal enum Mode { Control, Gate, Lock }

/// <summary>Her browser window's lock: the flags (<see cref="Arguments"/>), the window's rules and the page's rules.</summary>
internal sealed class LockedView : IDisposable
{
    private const string Csp = "connect-src https:; worker-src 'none'; form-action 'none'; object-src 'none'; frame-src https: about: data: blob:; webrtc 'block'";
    /// <summary>Headers of a page that make the browser itself send reports later, out of every page's sight.</summary>
    private static readonly string[] Drop = ["Reporting-Endpoints", "Report-To", "NEL", "Content-Security-Policy-Report-Only", "Cross-Origin-Opener-Policy-Report-Only",
        "Cross-Origin-Embedder-Policy-Report-Only", "Document-Policy-Report-Only", "Permissions-Policy-Report-Only", "Speculation-Rules"];
    /// <summary>The second line only (a page may find a fresh realm); the first is <see cref="Csp"/> and the method rule.</summary>
    private const string Script = """
        (() => { for (const n of ['RTCPeerConnection','webkitRTCPeerConnection','WebSocket','WebSocketStream','WebTransport','Worker','SharedWorker','fetchLater','PresentationRequest'])
          try { Object.defineProperty(globalThis, n, { value: undefined, configurable: false, writable: false }); } catch {}
          for (const [p, n] of [[Navigator.prototype, 'serviceWorker'], [Navigator.prototype, 'sendBeacon'], [Navigator.prototype, 'clipboard'], [Navigator.prototype, 'registerProtocolHandler']])
            try { Object.defineProperty(p, n, { value: undefined, configurable: false }); } catch {}
          try { Object.defineProperty(globalThis, 'print', { value: () => {}, configurable: false, writable: false }); } catch {} })();
        """;

    private readonly CoreWebView2Controller _controller;
    private readonly CoreWebView2Environment _env;
    public CoreWebView2 View => _controller.CoreWebView2;
    public Dictionary<string, int> Counts { get; } = [];

    private LockedView(CoreWebView2Environment env, CoreWebView2Controller controller) => (_env, _controller) = (env, controller);

    /// <summary>Every flag, in one place. A proxy for everything (loopback included), no name lookups of its own, no UDP.</summary>
    public static string Arguments(int gatePort) => string.Join(' ',
        $"--proxy-server=http://127.0.0.1:{gatePort}", "--proxy-bypass-list=\"<-loopback>\"",
        "--host-resolver-rules=\"MAP * ~NOTFOUND , EXCLUDE 127.0.0.1\"",
        "--force-webrtc-ip-handling-policy=disable_non_proxied_udp", "--webrtc-ip-handling-policy=disable_non_proxied_udp",
        "--disable-quic", "--dns-prefetch-disable", "--no-pings",
        "--disable-background-networking", "--disable-component-update", "--disable-domain-reliability", "--disable-sync",
        "--disable-client-side-phishing-detection", "--disable-default-apps", "--disable-extensions", "--no-first-run", "--disable-breakpad",
        // One flag: Chromium keeps only the last of several.
        "--disable-features=msSmartScreenProtection,AutofillServerCommunication,OptimizationHints,MediaRouter,DialMediaRouteProvider,Prerender2,"
            + "IsolateSandboxedIframes,Reporting,NetworkErrorLogging,WebTransport,DnsOverHttps,AsyncDns,BackgroundFetch,FetchLaterAPI,SharedArrayBuffer");

    public static async Task<LockedView> OpenAsync(nint hwnd, string dataFolder, Mode mode, WebGate? gate, string extra)
    {
        // Another program's variable must not add a flag (a proxy bypass, a debug port) to this browser.
        foreach (string name in Environment.GetEnvironmentVariables().Keys)
            if (name.StartsWith("WEBVIEW2_", StringComparison.OrdinalIgnoreCase)) Environment.SetEnvironmentVariable(name, null);
        var args = (mode == Mode.Control ? "--no-first-run" : Arguments(gate!.Port)) + " " + extra;
        var env = await CoreWebView2Environment.CreateAsync(null, dataFolder, new CoreWebView2EnvironmentOptions
        {
            AreBrowserExtensionsEnabled = false,
            IsCustomCrashReportingEnabled = true,
            AllowSingleSignOnUsingOSPrimaryAccount = false,
            ExclusiveUserDataFolderAccess = true,
            AdditionalBrowserArguments = args,
        });
        var options = env.CreateCoreWebView2ControllerOptions();
        options.IsInPrivateModeEnabled = true;
        options.ProfileName = "gate";
        var me = new LockedView(env, await env.CreateCoreWebView2ControllerAsync(hwnd, options));
        me._controller.Bounds = new System.Drawing.Rectangle(0, 0, 900, 600);
        me._controller.AllowExternalDrop = false;
        if (mode != Mode.Control) me.AnswerTheGate(gate!);
        if (mode == Mode.Lock) await me.LockAsync();
        return me;
    }

    /// <summary>The gate's password goes to the gate only: the challenge must come from the proxy's own address. A site's login is cancelled.</summary>
    private void AnswerTheGate(WebGate gate) => View.BasicAuthenticationRequested += (_, e) =>
    {
        if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) && u.Host == "127.0.0.1" && u.Port == gate.Port && u.Scheme == "http")
        {
            Count("gate password");
            e.Response.UserName = WebGate.UserName;
            e.Response.Password = gate.Password;
        }
        else { Count("login from " + e.Uri); e.Cancel = true; }   // lab only: an address, on test pages
    };

    private async Task LockAsync()
    {
        var view = View;
        var s = view.Settings;
        s.AreDevToolsEnabled = false;
        s.AreDefaultContextMenusEnabled = false;
        s.AreDefaultScriptDialogsEnabled = false;
        s.AreBrowserAcceleratorKeysEnabled = false;
        s.AreHostObjectsAllowed = false;
        s.IsWebMessageEnabled = false;
        s.IsBuiltInErrorPageEnabled = false;
        s.IsGeneralAutofillEnabled = false;
        s.IsPasswordAutosaveEnabled = false;
        s.IsReputationCheckingRequired = false;   // as in Sahar.Settings: no address goes to SmartScreen
        s.IsStatusBarEnabled = false;
        s.IsSwipeNavigationEnabled = false;
        view.Profile.PreferredTrackingPreventionLevel = CoreWebView2TrackingPreventionLevel.None;   // the gate is the rule; no list downloads

        // Reading only, from the page, its frames and every kind of worker.
        view.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        view.WebResourceRequested += (_, e) =>
        {
            if (e.Request.Method is "GET" or "HEAD" or "OPTIONS" && e.Request.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return;
            Count("request " + e.Request.Method);
            e.Response = _env.CreateWebResourceResponse(null, 403, "Forbidden", "");
        };
        view.NavigationStarting += (_, e) =>
        {
            if (e.Uri == "about:blank" || UrlGuard.PublicHost(e.Uri)) return;
            Count("navigation");
            e.Cancel = true;
        };
        view.FrameNavigationStarting += (_, e) =>
        {
            // A frame of another site is cut: a frame in its own process is out of the page rules' reach.
            if (e.Uri.StartsWith("about:", StringComparison.Ordinal) || e.Uri.StartsWith("data:", StringComparison.Ordinal) || e.Uri.StartsWith("blob:", StringComparison.Ordinal)) return;
            if (UrlGuard.PublicHost(e.Uri) && Uri.TryCreate(view.Source, UriKind.Absolute, out var top) && new Uri(e.Uri).Host == top.Host) return;
            Count("frame");
            e.Cancel = true;
        };
        view.NewWindowRequested += (_, e) => { Count("window"); e.Handled = true; };
        view.DownloadStarting += (_, e) => { Count("download"); e.Cancel = true; e.Handled = true; };
        view.PermissionRequested += (_, e) => { Count("permission " + e.PermissionKind); e.State = CoreWebView2PermissionState.Deny; e.SavesInProfile = false; e.Handled = true; };
        view.LaunchingExternalUriScheme += (_, e) => { Count("program"); e.Cancel = true; };
        view.ServerCertificateErrorDetected += (_, e) => { Count("certificate"); e.Action = CoreWebView2ServerCertificateErrorAction.Cancel; };
        view.ClientCertificateRequested += (_, e) => { Count("client certificate"); e.Cancel = true; e.Handled = true; };
        view.ScreenCaptureStarting += (_, e) => { Count("screen"); e.Cancel = true; e.Handled = true; };
        view.SaveAsUIShowing += (_, e) => { Count("save"); e.Cancel = true; };
        await view.AddScriptToExecuteOnDocumentCreatedAsync(Script);

        // The page's own rules: every document gets a policy on top of its own, before it runs (policies only add up).
        view.GetDevToolsProtocolEventReceiver("Fetch.requestPaused").DevToolsProtocolEventReceived += async (_, e) => await PausedAsync(e.ParameterObjectAsJson);
        await view.CallDevToolsProtocolMethodAsync("Fetch.enable", """{"patterns":[{"urlPattern":"*","resourceType":"Document","requestStage":"Response"}]}""");
        await view.CallDevToolsProtocolMethodAsync("Page.enable", "{}");
        await view.CallDevToolsProtocolMethodAsync("Page.setInterceptFileChooserDialog", """{"enabled":true}""");   // a file chooser never opens
        // WebSockets do not pass WebResourceRequested: the policy refuses them, and one that opens anyway is seen here.
        await view.CallDevToolsProtocolMethodAsync("Network.enable", "{}");
        await view.CallDevToolsProtocolMethodAsync("Network.setBypassServiceWorker", """{"bypass":true}""");
        view.GetDevToolsProtocolEventReceiver("Network.webSocketCreated").DevToolsProtocolEventReceived += (_, _) => Count("websocket seen");
    }

    private async Task PausedAsync(string json)
    {
        string id = "";
        try
        {
            var p = JsonNode.Parse(json)!;
            id = (string)p["requestId"]!;
            int code = (int?)p["responseStatusCode"] ?? 0;
            if (code == 0 || code is >= 300 and < 400)
            {
                await View.CallDevToolsProtocolMethodAsync("Fetch.continueRequest", JsonSerializer.Serialize(new { requestId = id }));
                return;
            }
            var headers = new List<object>();
            foreach (var h in p["responseHeaders"]?.AsArray() ?? [])
            {
                var name = (string)h!["name"]!;
                if (!Drop.Contains(name, StringComparer.OrdinalIgnoreCase)) headers.Add(new { name, value = (string)h["value"]! });
            }
            headers.Add(new { name = "Content-Security-Policy", value = Csp });
            await View.CallDevToolsProtocolMethodAsync("Fetch.continueResponse", JsonSerializer.Serialize(new { requestId = id, responseCode = code, responseHeaders = headers }));
            Count("policy");
        }
        catch (Exception)
        {
            // No policy, no page.
            Count("policy failed");
            try { await View.CallDevToolsProtocolMethodAsync("Fetch.failRequest", JsonSerializer.Serialize(new { requestId = id, errorReason = "BlockedByClient" })); }
            catch (Exception) { /* the page is gone */ }
        }
    }

    private void Count(string what) => Counts[what] = Counts.GetValueOrDefault(what) + 1;

    public void Dispose()
    {
        try { _controller.Close(); } catch (Exception) { /* closing anyway */ }
    }
}
