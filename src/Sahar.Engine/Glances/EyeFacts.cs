using Sahar.Core.Mind.Eyes;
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

    public static WindowFacts Read(nint hwnd, bool locked)
    {
        if (hwnd == 0 || Native.IsWindow(hwnd) == 0) return new WindowFacts { Visible = false };
        var exe = Native.WindowProcessPath(hwnd);
        bool hers = Win.Own.Contains(hwnd) || (exe.Length > 0 && exe.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase));
        int cloaked = 0;
        RECT r = default;
        bool visible = Native.IsWindowVisible(hwnd) != 0 && Native.IsIconic(hwnd) == 0
            && !(Native.DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, &cloaked, 4) == 0 && cloaked != 0)
            && Native.GetWindowRect(hwnd, &r) != 0 && r.Right - r.Left > 0 && r.Bottom - r.Top > 0;
        int n = Native.GetWindowTextLength(hwnd);
        string? title = null;
        if (n > 0)
        {
            var buf = new char[Math.Min(n, 1024) + 1];
            fixed (char* p = buf) { int got = Native.GetWindowText(hwnd, p, buf.Length); title = new string(p, 0, Math.Max(0, got)); }
        }
        bool front = Native.GetForegroundWindow() == hwnd;
        bool? password = false;
        if (front && !hers && visible)
        {
            uint pid = 0;
            Native.GetWindowThreadProcessId(hwnd, &pid);
            password = Uia.FocusedIsPassword(pid, TimeSpan.FromMilliseconds(1500));
        }
        return new WindowFacts
        {
            Hers = hers, Visible = visible, Exe = exe, Class = Native.ClassName(hwnd), Title = title, PasswordFocused = password, Locked = locked,
        };
    }
}
