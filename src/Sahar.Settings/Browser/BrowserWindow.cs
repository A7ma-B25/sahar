using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Web.WebView2.Core;
using Sahar.Core.Find;
using Sahar.Core.Jobs;
using Sahar.Settings.Surfaces;

namespace Sahar.Settings.Browser;

/// <summary>
/// 0.32.1 her browser window: 420 × 520 DIP beside her, shown without taking his focus (it never comes to the front by
/// itself; he may click it). Two windowed WebView2 views (probe 3: windowed, not composition): the bar (our own page, the
/// only one that may talk to us) and the page, InPrivate and under the full Lock — the gate's flags (<see cref="BrowserArgs"/>),
/// GET/HEAD/OPTIONS over https only, public hosts only, the page itself only on the site her search chose, no frames of
/// other sites, no windows, downloads, permissions,
/// dialogs, autofill, passwords, dev tools, menus, other programs, sound, and a policy on every document. Logs counts only.
/// </summary>
internal sealed class BrowserWindow
{
    public const string ClassName = "SaharBrowser";
    private const string BarHost = "sahar.browser", BarOrigin = "https://" + BarHost + "/";
    private const int WidthDip = 420, HeightDip = 520, BarDip = 44;
    private const uint WS_BORDER = 0x00800000;
    private static SN.WndProc? _proc;
    private static UiSyncContext? _ui;

    private readonly BrowserGate _gate;
    private CoreWebView2Environment? _env;
    private CoreWebView2Controller? _bar, _page;
    private float _scale = 1f;
    /// <summary>The host her search sent the page view to (<see cref="Go"/>), the only site it may go to
    /// (<see cref="BrowserArgs.MayGo"/>), and the hosts its page asked for as parts: all the gate may dial.</summary>
    private readonly BrowserSites _sites = new();

    public nint Hwnd { get; }
    public CoreWebView2 Page => _page!.CoreWebView2;
    /// <summary>What the Lock stopped, by kind (never an address).</summary>
    public Dictionary<string, int> Counts { get; } = [];
    /// <summary>He pressed «وقّفي» in the bar.</summary>
    public event Action? StopPressed;

    public unsafe BrowserWindow(UiSyncContext ui, BrowserGate gate)
    {
        _ui = ui;
        _gate = gate;
        gate.Sites = _sites.MayDial;   // before any page: the gate dials nothing this window did not choose
        _proc = Proc;
        nint instance = SN.GetModuleHandleW(null);
        fixed (char* cls = ClassName)
        {
            var wc = new SN.WNDCLASSEXW
            {
                cbSize = (uint)sizeof(SN.WNDCLASSEXW),
                lpfnWndProc = Marshal.GetFunctionPointerForDelegate(_proc),
                hInstance = instance,
                hCursor = SN.LoadCursorW(0, 32512),
                hIcon = Native.LoadIconW(instance, 32512),
                lpszClassName = cls,
            };
            SN.RegisterClassExW(&wc);
        }
        Hwnd = SN.CreateWindowExW(SN.WS_EX_NOACTIVATE | SN.WS_EX_TOOLWINDOW | SN.WS_EX_TOPMOST, ClassName, "Sahar", SN.WS_POPUP | WS_BORDER,
            0, 0, WidthDip, HeightDip, 0, 0, instance, 0);
        if (Hwnd == 0) throw new InvalidOperationException($"CreateWindowEx failed ({Marshal.GetLastPInvokeError()})");
        ui.Hwnd = Hwnd;
    }

    public async Task StartAsync(string dataFolder)
    {
        // Another program's variable must not add a flag (a proxy bypass, a debug port) to this browser.
        foreach (string name in Environment.GetEnvironmentVariables().Keys)
            if (name.StartsWith("WEBVIEW2_", StringComparison.OrdinalIgnoreCase)) Environment.SetEnvironmentVariable(name, null);
        _env = await CoreWebView2Environment.CreateAsync(null, dataFolder, new CoreWebView2EnvironmentOptions
        {
            AreBrowserExtensionsEnabled = false,
            IsCustomCrashReportingEnabled = true,
            AllowSingleSignOnUsingOSPrimaryAccount = false,
            ExclusiveUserDataFolderAccess = true,
            AdditionalBrowserArguments = BrowserArgs.For(_gate.Port),
        });
        _bar = await Controller("bar");
        _page = await Controller("page");
        ConfigureBar(_bar.CoreWebView2);
        await LockAsync(_page.CoreWebView2);
        Layout();
    }

    private async Task<CoreWebView2Controller> Controller(string profile)
    {
        var o = _env!.CreateCoreWebView2ControllerOptions();
        o.IsInPrivateModeEnabled = true;
        o.ProfileName = profile;   // the bar and the page share nothing
        var c = await _env.CreateCoreWebView2ControllerAsync(Hwnd, o);
        c.AllowExternalDrop = false;
        c.IsVisible = true;
        return c;
    }

    /// <summary>Beside her body's top left (px), inside that monitor's work area, without taking his focus.</summary>
    public unsafe void Show(int x, int y)
    {
        var p = new SN.POINT { X = x, Y = y };
        nint monitor = SN.MonitorFromPoint(p, 2);
        var info = new SN.MONITORINFO { cbSize = (uint)sizeof(SN.MONITORINFO) };
        SN.GetMonitorInfoW(monitor, &info);
        uint dx = 96, dy = 96;
        Native.GetDpiForMonitor(monitor, 0, &dx, &dy);
        _scale = dx / 96f;
        var work = info.rcWork;
        int w = (int)(WidthDip * _scale), h = (int)(HeightDip * _scale);
        bool known = x != 0 || y != 0;
        int left = known ? x - w - (int)(12 * _scale) : work.Right - w;
        if (left < work.Left) left = Math.Min(work.Right - w, known ? x + (int)(12 * _scale) : left);
        int top = Math.Clamp(known ? y : work.Bottom - h, work.Top, Math.Max(work.Top, work.Bottom - h));
        SN.SetWindowPos(Hwnd, SN.HWND_TOPMOST, Math.Max(work.Left, left), top, w, h, SN.SWP_NOACTIVATE | SN.SWP_SHOWWINDOW);
        Layout();
    }

    public void Hide()
    {
        SN.ShowWindow(Hwnd, SN.SW_HIDE);
        try { Go("about:blank"); } catch (Exception) { /* closing */ }
    }

    /// <summary>The page view goes to <paramref name="url"/>, and from now on only to that site.</summary>
    public void Go(string url)
    {
        _sites.Choose(Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.IdnHost : null);
        Page.Navigate(url);
    }

    public void Theme(bool dark, string? lang)
    {
        try { _bar?.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new Dictionary<string, object> { ["dark"] = dark, ["lang"] = lang == "en" ? "en" : "ar" })); }
        catch (Exception) { /* the bar is not ready yet */ }
    }

    private unsafe void Layout()
    {
        Native.RECT r;
        Native.GetClientRect(Hwnd, &r);
        int bar = (int)(BarDip * _scale);
        if (_bar is not null) _bar.Bounds = new System.Drawing.Rectangle(0, 0, r.Right, bar);
        if (_page is not null) _page.Bounds = new System.Drawing.Rectangle(0, bar, r.Right, Math.Max(0, r.Bottom - bar));
    }

    public void Close()
    {
        try { _page?.Close(); _bar?.Close(); } catch (Exception) { /* closing anyway */ }
        Native.DestroyWindow(Hwnd);
    }

    private void ConfigureBar(CoreWebView2 view)
    {
        var s = view.Settings;
        s.AreDevToolsEnabled = false;
        s.AreDefaultContextMenusEnabled = false;
        s.AreBrowserAcceleratorKeysEnabled = false;
        s.AreHostObjectsAllowed = false;
        s.IsStatusBarEnabled = false;
        s.IsZoomControlEnabled = false;
        s.IsReputationCheckingRequired = false;
        view.SetVirtualHostNameToFolderMapping(BarHost, Path.Combine(WebHost.WebFolder, "browser"), CoreWebView2HostResourceAccessKind.DenyCors);
        view.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All);
        view.WebResourceRequested += (_, e) =>
        {
            if (e.Request.Uri.StartsWith(BarOrigin, StringComparison.OrdinalIgnoreCase)) return;
            e.Response = _env!.CreateWebResourceResponse(null, 403, "Forbidden", "");
        };
        view.NavigationStarting += (_, e) => { if (!e.Uri.StartsWith(BarOrigin, StringComparison.OrdinalIgnoreCase)) e.Cancel = true; };
        view.NewWindowRequested += (_, e) => e.Handled = true;
        view.WebMessageReceived += (_, e) =>
        {
            if (e.Source.StartsWith(BarOrigin, StringComparison.OrdinalIgnoreCase) && e.TryGetWebMessageAsString() == "stop") StopPressed?.Invoke();
        };
        view.Navigate(BarOrigin + "bar.html");
    }

    /// <summary>Probe 3's Lock (<c>tools/lab/GateProbe/LockedView.cs</c> on <c>lab/0321-gate</c>): the page's own rules.</summary>
    private async Task LockAsync(CoreWebView2 view)
    {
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
        view.IsMuted = true;
        view.Profile.PreferredTrackingPreventionLevel = CoreWebView2TrackingPreventionLevel.None;   // the gate is the rule; no list downloads

        // The gate's password goes to the gate only: the challenge must come from its own address. A site's login is cancelled.
        view.BasicAuthenticationRequested += (_, e) =>
        {
            if (Uri.TryCreate(e.Uri, UriKind.Absolute, out var u) && u.Host == "127.0.0.1" && u.Port == _gate.Port && u.Scheme == "http")
            {
                e.Response.UserName = BrowserGate.UserName;
                e.Response.Password = _gate.Password;
            }
            else { Count("login"); e.Cancel = true; }
        };
        // Reading only, from the page, its frames and every kind of worker.
        view.AddWebResourceRequestedFilter("*", CoreWebView2WebResourceContext.All, CoreWebView2WebResourceRequestSourceKinds.All);
        view.WebResourceRequested += (_, e) =>
        {
            if (e.Request.Method is "GET" or "HEAD" or "OPTIONS" && e.Request.Uri.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                // A page only of the chosen site; a part's host is noted for the gate (BrowserSites).
                if (_sites.Asked(e.Request.Uri, e.ResourceContext == CoreWebView2WebResourceContext.Document)) return;
                Count("navigation");
            }
            else Count("request");
            e.Response = _env!.CreateWebResourceResponse(null, 403, "Forbidden", "");
        };
        view.NavigationStarting += (_, e) =>
        {
            // Only where her search sent it: a page's link, script, form or a cross-site «download» (Chromium makes it a plain
            // navigation) to another site is cut before any request leaves (UI find CI 47291722115).
            if (BrowserArgs.MayGo(e.Uri, _sites.Chosen)) return;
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
        view.PermissionRequested += (_, e) => { Count("permission"); e.State = CoreWebView2PermissionState.Deny; e.SavesInProfile = false; e.Handled = true; };
        view.LaunchingExternalUriScheme += (_, e) => { Count("program"); e.Cancel = true; };
        view.ServerCertificateErrorDetected += (_, e) => { Count("certificate"); e.Action = CoreWebView2ServerCertificateErrorAction.Cancel; };
        view.ClientCertificateRequested += (_, e) => { Count("client certificate"); e.Cancel = true; e.Handled = true; };
        view.ScreenCaptureStarting += (_, e) => { Count("screen"); e.Cancel = true; e.Handled = true; };
        view.SaveAsUIShowing += (_, e) => { Count("save"); e.Cancel = true; };
        await view.AddScriptToExecuteOnDocumentCreatedAsync(BrowserArgs.Script);

        // Every document gets the policy on top of its own, before it runs (policies only add up).
        view.GetDevToolsProtocolEventReceiver("Fetch.requestPaused").DevToolsProtocolEventReceived += async (_, e) => await PausedAsync(view, e.ParameterObjectAsJson);
        await view.CallDevToolsProtocolMethodAsync("Fetch.enable", """{"patterns":[{"urlPattern":"*","resourceType":"Document","requestStage":"Response"}]}""");
        await view.CallDevToolsProtocolMethodAsync("Page.enable", "{}");
        await view.CallDevToolsProtocolMethodAsync("Page.setInterceptFileChooserDialog", """{"enabled":true}""");   // a file chooser never opens
        // WebSockets do not pass WebResourceRequested: the policy refuses them, and one that opens anyway is counted.
        await view.CallDevToolsProtocolMethodAsync("Network.enable", "{}");
        await view.CallDevToolsProtocolMethodAsync("Network.setBypassServiceWorker", """{"bypass":true}""");
        view.GetDevToolsProtocolEventReceiver("Network.webSocketCreated").DevToolsProtocolEventReceived += (_, _) => Count("websocket");
    }

    private async Task PausedAsync(CoreWebView2 view, string json)
    {
        string id = "";
        try
        {
            var p = JsonNode.Parse(json)!;
            id = (string)p["requestId"]!;
            int code = (int?)p["responseStatusCode"] ?? 0;
            if (code == 0 || code is >= 300 and < 400)
            {
                await view.CallDevToolsProtocolMethodAsync("Fetch.continueRequest", JsonSerializer.Serialize(new { requestId = id }));
                return;
            }
            var headers = new List<object>();
            foreach (var h in p["responseHeaders"]?.AsArray() ?? [])
            {
                var name = (string)h!["name"]!;
                if (!BrowserArgs.Drop.Contains(name, StringComparer.OrdinalIgnoreCase)) headers.Add(new { name, value = (string)h["value"]! });
            }
            headers.Add(new { name = "Content-Security-Policy", value = BrowserArgs.Csp });
            await view.CallDevToolsProtocolMethodAsync("Fetch.continueResponse", JsonSerializer.Serialize(new { requestId = id, responseCode = code, responseHeaders = headers }));
        }
        catch (Exception)
        {
            // No policy, no page.
            Count("policy failed");
            try { await view.CallDevToolsProtocolMethodAsync("Fetch.failRequest", JsonSerializer.Serialize(new { requestId = id, errorReason = "BlockedByClient" })); }
            catch (Exception) { /* the page is gone */ }
        }
    }

    private void Count(string what) => Counts[what] = Counts.GetValueOrDefault(what) + 1;

    private static nint Proc(nint hwnd, uint msg, nint wParam, nint lParam)
    {
        try
        {
            switch (msg)
            {
                case UiSyncContext.WM_RUN:
                    _ui?.Drain();
                    return 0;
                case SN.WM_CLOSE:
                    return 0;   // «وقّفي» is in the bar; the engine closes it
                case SN.WM_DPICHANGED:
                    return 0;   // placed and scaled at every show
            }
        }
        catch (Exception e) { SettingsLog.Write($"browser: window message {msg:X} failed ({e.GetType().Name})"); }
        return SN.DefWindowProcW(hwnd, msg, wParam, lParam);
    }
}
