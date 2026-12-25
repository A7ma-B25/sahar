using Sahar.Core.Find;
using Sahar.Core.Mind.Eyes;
using Sahar.Core.Senses;
using Sahar.Engine.Host;

namespace Sahar.Engine.Glances;

/// <summary>
/// 0.24 her eyes: the facts the rules need about one window, read at the moment she might look — hers or not (her
/// windows, or any program in her own folder: the settings app, her chat), visible (not minimized or cloaked), the
/// program's path, the class, the title (in memory for <see cref="EyeRules"/> only; never logged or kept), and, for the
/// window in front, UI Automation's focused password field. A window that is not in front has no keyboard focus, so no
/// password field of it can be focused.
/// </summary>
internal static unsafe class EyeFacts
{
    private const uint DWMWA_CLOAKED = 14;
    private static readonly TimeSpan UiaLimit = TimeSpan.FromMilliseconds(1500), WordsLimit = TimeSpan.FromMilliseconds(1200),
        AddressLimit = TimeSpan.FromSeconds(3);   // an online look waits for the page's address: without it there is none (any other program: for the search for a password box)
    private static readonly LastPage Page = new();

    /// <summary>
    /// 24/12: «may she look at this window now?», the one question before every picture of his screen (EyeDoorTests: there is no way
    /// around it); off her UI thread. The window's rules, then in a browser its page's (the address: a bank or a sign-in page is never looked
    /// at), then the window's again (he may have moved on while it was read). Online every program is searched for a password box too. Only a look he asked for, for her local brain, also gets the
    /// program's name and the words Windows reads off the window. Data = <see cref="ScreenFacts.Json"/>.
    /// </summary>
    public static (EyeVerdict Verdict, string Data) Look(nint hwnd, bool locked, IReadOnlyList<string> blocked, EyeLook look)
    {
        var f = Read(hwnd, locked);
        var v = EyeRules.Check(f, blocked);
        if (!v.Look || look == EyeLook.Glance && !EyeRules.IsBrowser(PrivacyLists.ExeName(f.Exe))) return (v, ScreenFacts.Json(hwnd, "", ""));
        var known = look == EyeLook.Glance ? Page.Same(hwnd, f.Title, DateTimeOffset.Now) : null;   // refused a moment ago: the page is not walked again
        var (why, text) = known is not null ? (known, "") : UiaPage.Words(hwnd, f, look == EyeLook.Online ? AddressLimit : WordsLimit, blocked, look);
        var after = known is not null ? f : Read(hwnd, locked);
        if (look == EyeLook.Glance && known is null && after.Title == f.Title) Page.Saw(hwnd, f.Title, why, DateTimeOffset.Now);
        v = ChromeRules.Picture(why, look) is { } refused ? new(false, refused) : EyeRules.Check(after, blocked);
        if (look != EyeLook.Asked) return (v, ScreenFacts.Json(hwnd, "", ""));
        return (v, v.Look ? ScreenFacts.Json(hwnd, ScreenFacts.AppName(f.Exe, Sahar.Engine.Hands.Apps.Describe(f.Exe)), text) : "");
    }

    /// <summary>On show: not minimized or cloaked, with a size.</summary>
    public static bool Shown(nint hwnd)
    {
        int cloaked = 0;
        RECT r = default;
        return Native.IsWindowVisible(hwnd) != 0 && Native.IsIconic(hwnd) == 0
            && !(Native.DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, &cloaked, 4) == 0 && cloaked != 0)
            && Native.GetWindowRect(hwnd, &r) != 0 && r.Right - r.Left > 0 && r.Bottom - r.Top > 0;
    }

    /// <summary>The program behind a window. A store app's window belongs to Windows' frame (ApplicationFrameHost); the app itself owns
    /// the CoreWindow inside it: his blocklist, the bank and lock rules and her words are about the app.</summary>
    private static string Program(nint hwnd)
    {
        var exe = Native.WindowProcessPath(hwnd);
        if (Sahar.Core.Senses.PrivacyLists.ExeName(exe) != "applicationframehost") return exe;
        nint app;
        fixed (char* core = "Windows.UI.Core.CoreWindow") app = Native.FindWindowEx(hwnd, 0, core, null);
        return app != 0 && Native.WindowProcessPath(app) is { Length: > 0 } own ? own : exe;
    }

    public static WindowFacts Read(nint hwnd, bool locked)
    {
        if (hwnd == 0 || Native.IsWindow(hwnd) == 0) return new WindowFacts { Visible = false };
        var exe = Program(hwnd);
        bool hers = Win.Own.Contains(hwnd) || (exe.Length > 0 && exe.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase));
        bool visible = Shown(hwnd);
        int n = Native.GetWindowTextLength(hwnd);
        string? title = null;
        if (n > 0)
        {
            var buf = new char[Math.Min(n, 1024) + 1];
            fixed (char* p = buf) { int got = Native.GetWindowText(hwnd, p, buf.Length); title = new string(p, 0, Math.Max(0, got)); }
        }
        bool front = Native.GetForegroundWindow() == hwnd;
        bool? password = false;
        // 24/12: any process: a store app's and a WebView app's fields belong to another one than their window's (a sign-in box there was missed).
        if (front && !hers && visible) password = Uia.FocusedIsPassword(0, UiaLimit);
        var cls = Native.ClassName(hwnd);
        var browser = Sahar.Core.Senses.PrivacyLists.ExeName(exe);
        string? frame = !hers && visible && cls == "Chrome_WidgetWin_1" && EyeRules.IsBrowser(browser) ? UiaPage.Frame(hwnd, browser is "chrome" or "msedge", UiaLimit) : "";
        return new WindowFacts
        {
            Hers = hers, Visible = visible, Exe = exe, Class = cls, Title = title, Frame = frame, PasswordFocused = password, Locked = locked,
        };
    }
}
