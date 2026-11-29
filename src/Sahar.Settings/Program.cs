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

    [STAThread]
    private static int Main(string[] args)
    {
        var options = Options.Parse(args);
        // 0.16: her warm surface host (pickers, inputs, ask bubbles, tray menu, «الدرج», the chat), started by the engine.
        if (args.Contains("--surfaces")) return Surfaces.SurfaceHost.Run(options);
        using var mutex = new Mutex(initiallyOwned: true, @"Local\Sahar.Settings", out bool first);
        if (!first)
        {
            nint other = Native.FindWindowW(HostWindow.ClassName, null);
            if (other != 0)
            {
                if (Native.IsIconic(other)) Native.ShowWindow(other, Native.SW_RESTORE);
                Native.SetForegroundWindow(other);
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
            };
            // 0.14 «النماذج»: «اختاري ملف» opens Windows' own file dialog for a .gguf.
            MindBridges.PickGguf = () => Task.FromResult(GgufDialog.Pick(window.Hwnd));
            MindBridges.PickExe = () => Task.FromResult(GgufDialog.PickExe(window.Hwnd));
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
}
