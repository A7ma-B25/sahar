using Sahar.Core.Geometry;

namespace Sahar.Core.Brain;

public static class Fullscreen
{
    /// <summary>Her own surface windows (the door covers her whole monitor): she never hides from herself.</summary>
    public const string OwnSurface = "SaharSurface";

    private static readonly string[] ShellClasses =
    [
        "Progman", "WorkerW", "Shell_TrayWnd", "Shell_SecondaryTrayWnd",
        "XamlExplorerHostIslandWindow",   // Windows 11 Task View and Alt+Tab
        "MultitaskingViewFrame",          // Windows 10 Task View
        "Windows.UI.Core.CoreWindow",     // Start, search, action centre
        "ForegroundStaging", "TaskSwitcherWnd",
        OwnSurface,
    ];

    /// <summary>A borderless, non-shell window that covers the whole monitor.</summary>
    /// <param name="maximized">With <paramref name="resizable"/> (a sizing frame): a maximized app window is never
    /// fullscreen, even one with no caption covering the monitor (Electron apps, a browser with the taskbar auto-hidden).
    /// Real fullscreen drops the sizing frame, so a maximized window without one still counts.</param>
    public static bool IsFullscreen(RectI window, RectI monitor, string windowClass, bool hasCaption, bool maximized = false,
        bool resizable = false) =>
        !hasCaption && !(maximized && resizable)
        && Array.IndexOf(ShellClasses, windowClass) < 0
        && window.Left <= monitor.Left && window.Top <= monitor.Top
        && window.Right >= monitor.Right && window.Bottom >= monitor.Bottom;
}

/// <summary>Fullscreen must last <see cref="Delay"/> before she hides (shell flashes never hide her); she shows again at once.</summary>
public sealed class FullscreenDebounce
{
    public static readonly TimeSpan Delay = TimeSpan.FromMilliseconds(750);
    private DateTimeOffset? _since;

    public bool Update(bool fullscreen, DateTimeOffset now)
    {
        if (!fullscreen) { _since = null; return false; }
        _since ??= now;
        return now - _since.Value >= Delay;
    }
}
