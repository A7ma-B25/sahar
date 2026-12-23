using System.Diagnostics;
using Sahar.Core;
using Sahar.Core.Diagnostics;
using Sahar.Core.Settings;

namespace Sahar.Settings;

/// <summary>
/// «إعداداتي» (plan 0.10c): one window at a time; a second start brings the first to the front and exits 0. Without a
/// working WebView2 it says so (not in test mode) and exits 2. It fully exits when closed.
/// </summary>
internal static class Program
{
    public const int ExitWebView2 = 2;
    public static int ExitCode { get; set; }

    private static bool RuntimeMissing()
    {
        try { return string.IsNullOrEmpty(Microsoft.Web.WebView2.Core.CoreWebView2Environment.GetAvailableBrowserVersionString()); }
        catch (Microsoft.Web.WebView2.Core.WebView2RuntimeNotFoundException) { return true; }
        catch (Exception) { return false; }
    }

    /// <summary>0.21: the open window goes to <paramref name="page"/> (WM_COPYDATA, the id only).</summary>
    private static unsafe void AskPage(nint window, string page)
    {
        fixed (char* p = page)
        {
            var cd = new Native.COPYDATASTRUCT { DwData = Native.PageMarker, CbData = (uint)(page.Length * 2), LpData = (nint)p };
            Native.SendMessage(window, Native.WM_COPYDATA, 0, (nint)(&cd));
        }
    }

    [STAThread]   // WebView2's COM needs it on Main (CI 46245295175: moved off it, every WebView2 start failed)
    private static int Main(string[] args)
    {
        var options = Options.Parse(args);
        // 0.16: her warm surface host (pickers, inputs, ask bubbles, tray menu, «الدرج», the chat), started by the engine.
        if (args.Contains("--surfaces")) return Surfaces.SurfaceHost.Run(options);
        // 0.32.1: her browser window, started by the engine with its own pipe name.
        if (args.Contains("--browser")) return Browser.BrowserHost.Run(options, Array.IndexOf(args, "--pipe") is var p and >= 0 && p + 1 < args.Length ? args[p + 1] : null);
        using var mutex = new Mutex(initiallyOwned: true, @"Local\Sahar.Settings", out bool first);
        if (!first)
        {
            nint other = Native.FindWindowW(HostWindow.ClassName, null);
            if (other != 0)
            {
                if (Native.IsIconic(other)) Native.ShowWindow(other, Native.SW_RESTORE);
                Native.SetForegroundWindow(other);
                if (options.Page is { } page) AskPage(other, page);
            }
            SettingsLog.Write("second start: the open window comes to the front");
            return 0;
        }
        try
        {
            SettingsLog.Write($"start {CoreInfo.Version} (test mode {options.TestMode})");
            var ui = new UiSyncContext();
            SynchronizationContext.SetSynchronizationContext(ui);
            var window = new HostWindow(ui);
            var engine = new EngineLink(options.TestMode);
            var bridge = new SettingsBridge(SettingsStore.DefaultPath, engine, new Locator(), () => DateTimeOffset.Now, CleanStart.RoamingFolder)
            {
                // 0.13: Claude Code's hooks run the engine next to this app («اربطها»); only when it is really there.
                EnginePath = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Sahar.Engine.exe")) is var exe && File.Exists(exe) ? exe : null,
                // 0.15 T7: «ابعت سجلّي» works without her too.
                DiagLocal = () => Diag.Make(options.TestMode),
                Zone = TimeZoneInfo.Local,
                LocalFolder = SettingsLog.Folder,   // 1أ: «امسح كل شي عني» while she is off takes the screen time, the shelf and the lyrics too
                // 0.41: a purge while she is off still leaves its line (kind and count only)
                Log = SettingsLog.Write,
                // 0.21.1 «ضيف سحر لـ Claude»: the shell opens her Sahar.mcpb (Claude Desktop shows its install dialog), or
                // Explorer shows it to drag. She never writes Claude's files. Test mode opens nothing (no Claude in CI).
                OpenFile = path => Shell("open", options.TestMode, () => new ProcessStartInfo(path) { UseShellExecute = true, Verb = "open" }),
                ShowFile = path => Shell("show", options.TestMode, () => new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = false }),
            };
            // 0.14 «النماذج»: «اختار ملف» opens Windows' own file dialog for a .gguf.
            MindBridges.PickGguf = () => Task.FromResult(GgufDialog.Pick(window.Hwnd));
            MindBridges.PickExe = () => Task.FromResult(GgufDialog.PickExe(window.Hwnd));
            // 0.28 «مهاراتي»: a file of his to study. The UI test names its fixture instead of driving Windows' dialog.
            MindBridges.PickSource = () => Task.FromResult(options.TestMode && Environment.GetEnvironmentVariable("SAHAR_TEST_PICK") is { Length: > 0 } test
                ? test : GgufDialog.PickSource(window.Hwnd));
            // 0.20: Groq's terms page for the voice model, in his browser (the bridge passes only that fixed link). Test
            // mode opens nothing (CI has no browser): it only says it would.
            MindBridges.OpenLink = url =>
            {
                if (url != Sahar.Core.Mind.Tools.MediaTools.VoiceTermsUrl) return false;
                SettingsLog.Write("tools: terms link");
                if (options.TestMode) return true;
                try { Process.Start(new ProcessStartInfo(url) { UseShellExecute = true })?.Dispose(); return true; }
                catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
            };
            var web = new WebHost(window, options, bridge);
            bool closing = false;
            window.CloseRequested += async () =>
            {
                if (closing) return;
                closing = true;
                SettingsLog.Write("close");
                await web.FlushAsync();   // a name typed a moment ago is saved first (review fix m8)
                web.Close();
                window.Close();
            };
            if (options.TestMode) new TestPipe(ui, window, web, options).Start();
            // 0.21: a page asked for (her link's sahar_open): at start once the page is ready, or from a second start.
            void Navigate(string page)
            {
                if (!SettingsBridge.Pages.Contains(page)) return;
                web.Push("{\"type\":\"navigate\",\"page\":\"" + page + "\"}");
                SettingsLog.Write("page: asked to open a page");
            }
            if (options.Page is { } asked) { bool once = false; web.PageReady += () => { if (!once) { once = true; Navigate(asked); } }; }
            window.PageAsked += page => ui.Post(_ => Navigate(page), null);
            window.ShownPage = () => bridge.Shown;
            ui.Post(async _ =>
            {
                try
                {
                    await web.StartAsync();
                    window.Show();
                    web.Shown();
                }
                catch (Exception e)
                {
                    // WebView2 is named only when it is really missing (review fix m9).
                    bool missing = RuntimeMissing();
                    SettingsLog.Write($"webview2: failed ({(missing ? "runtime missing" : "runtime present")}, {LogRules.Kind(e)})");
                    ExitCode = ExitWebView2;
                    // 0.16: no white Windows message box — she says it herself (the engine reads exit code 2).
                    window.Close();
                }
            }, null);
            int code = HostWindow.Loop();
            SettingsLog.Write($"exit {code}");
            return code;
        }
        catch (Exception e)
        {
            SettingsLog.Write($"fatal: {LogRules.Kind(e)}");
            return 1;
        }
        finally
        {
            mutex.ReleaseMutex();
        }
    }

    /// <summary>0.21.1: one shell action on her own Sahar.mcpb; settings.log gets the action only (never the path).</summary>
    private static bool Shell(string what, bool testMode, Func<ProcessStartInfo> psi)
    {
        SettingsLog.Write($"link: extension {what}{(testMode ? " (test)" : "")}");
        if (testMode) return true;
        try { Process.Start(psi())?.Dispose(); return true; }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            SettingsLog.Write($"link: extension {what} failed ({Sahar.Core.Diagnostics.LogRules.Kind(e)})");
            return false;
        }
    }
}
