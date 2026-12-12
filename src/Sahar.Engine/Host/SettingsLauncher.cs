using System.Diagnostics;
using Microsoft.Win32;
using Sahar.Engine.Diagnostics;

namespace Sahar.Engine.Host;

/// <summary>
/// The «إعداداتي» door (spec §5 footer): the settings app (0.10c) — <c>&lt;engine dir&gt;\Sahar.Settings\Sahar.Settings.exe</c> —
/// needs the WebView2 runtime. Until both exist the footer button is hidden (owner rule: hidden, not greyed out).
/// </summary>
internal static class SettingsLauncher
{
    private const string WebView2 = @"Microsoft\EdgeUpdate\Clients\{F3017226-FE2A-4295-8BDF-00C3A9A7E4C5}";

    public static string ExePath => Path.Combine(AppContext.BaseDirectory, "Sahar.Settings", "Sahar.Settings.exe");

    public static bool Available => File.Exists(ExePath) && WebView2Installed();

    private static bool WebView2Installed()
    {
        static bool Ok(RegistryKey root, string path)
        {
            try
            {
                using var k = root.OpenSubKey(path);
                return k?.GetValue("pv") is string v && v.Length > 0 && v != "0.0.0.0";
            }
            catch (Exception) { return false; }
        }
        return Ok(Registry.LocalMachine, @"SOFTWARE\WOW6432Node\" + WebView2) || Ok(Registry.CurrentUser, @"Software\" + WebView2);
    }

    /// <summary>The settings app could not start WebView2 (it exited 2); raised on a worker thread.</summary>
    public static Action? StartFailed { get; set; }

    /// <param name="focus">0.21 review M10: false for her link (the settings window never takes his keyboard for Claude).</param>
    public static bool Open(bool testMode, string? page = null, bool focus = true)
    {
        if (!Available) return false;
        try
        {
            // A second start only brings the open window to the front (the app's own single-instance rule); she may let
            // it take the foreground, as the click was hers.
            if (focus) Native.AllowSetForegroundWindow(0xFFFFFFFF /* ASFW_ANY */);
            var psi = new ProcessStartInfo(ExePath) { UseShellExecute = false };
            if (testMode) psi.ArgumentList.Add("--test-mode");
            if (page is not null && Sahar.Core.Link.LinkPages.IsAllowed(page)) { psi.ArgumentList.Add("--page"); psi.ArgumentList.Add(page); }   // 0.21: her link's sahar_open
            var p = Process.Start(psi);
            Log.Write("settings: opened");
            // 0.16: no Windows message box from the settings app any more — it exits 2 and she says why, in her voice.
            // Audit 2026-12-12: every handle is let go (one leaked per open).
            if (p is null) return true;
            if (StartFailed is { } failed)
                _ = p.WaitForExitAsync().ContinueWith(_ => { try { if (p.ExitCode == 2) failed(); } catch (Exception) { } finally { p.Dispose(); } });
            else p.Dispose();
            return true;
        }
        catch (Exception e)
        {
            Log.Write($"settings: not opened ({e.GetType().Name})");
            return false;
        }
    }
}
