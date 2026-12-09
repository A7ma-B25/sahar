using System.Runtime.InteropServices;
using Sahar.Core.Geometry;
using Sahar.Engine.Diagnostics;

namespace Sahar.Engine.Host;

/// <summary>Something that handles a window's messages. Return null to fall back to DefWindowProc.</summary>
internal interface IWindowHandler
{
    nint? OnMessage(nint hwnd, uint msg, nuint wParam, nint lParam);
}

/// <summary>One window class for every engine window; messages are routed by HWND.</summary>
internal static unsafe class Win
{
    private const string ClassName = "Sahar.Engine";
    private static readonly Dictionary<nint, IWindowHandler> Handlers = [];
    private static IWindowHandler? _pending;
    private static bool _registered;

    /// <summary>Every window the engine owns (never counted as "something fullscreen").</summary>
    public static readonly HashSet<nint> Own = [];

    public static nint Instance => Native.GetModuleHandle(null);

    public static nint Create(IWindowHandler handler, uint exStyle, uint style, RECT r, string title)
    {
        EnsureClass();
        _pending = handler;
        nint hwnd;
        fixed (char* cls = ClassName)
        fixed (char* t = title)
            hwnd = Native.CreateWindowEx(exStyle, cls, t, style, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top,
                0, 0, Instance, 0);
        _pending = null;
        if (hwnd == 0) throw new InvalidOperationException($"CreateWindowEx failed: {Marshal.GetLastPInvokeError()}");
        Handlers[hwnd] = handler;
        Own.Add(hwnd);
        return hwnd;
    }

    private static void EnsureClass()
    {
        if (_registered) return;
        fixed (char* name = ClassName)
        {
            var cls = new WNDCLASSEXW
            {
                CbSize = (uint)sizeof(WNDCLASSEXW),
                LpfnWndProc = &WndProc,
                HInstance = Instance,
                HCursor = Native.LoadCursor(0, Native.IDC_ARROW),
                LpszClassName = name,
            };
            if (Native.RegisterClassEx(&cls) == 0)
                throw new InvalidOperationException($"RegisterClassEx failed: {Marshal.GetLastPInvokeError()}");
        }
        _registered = true;
    }

    [UnmanagedCallersOnly]
    private static nint WndProc(nint hwnd, uint msg, nuint wParam, nint lParam)
    {
        try
        {
            if (!Handlers.TryGetValue(hwnd, out var handler))
            {
                // Messages sent during CreateWindowEx arrive before the HWND is known.
                handler = _pending;
                if (handler != null) Handlers[hwnd] = handler;
            }
            if (handler?.OnMessage(hwnd, msg, wParam, lParam) is { } result) return result;
            if (msg == Native.WM_DESTROY) { Handlers.Remove(hwnd); Own.Remove(hwnd); Capture.Remove(hwnd); }
        }
        catch (Exception e)
        {
            Log.Write($"wndproc error: {Sahar.Core.Diagnostics.LogRules.Describe(e)}");
        }
        return Native.DefWindowProc(hwnd, msg, wParam, lParam);
    }

    public static RECT ToRECT(RectI r) => new() { Left = r.Left, Top = r.Top, Right = r.Right, Bottom = r.Bottom };

    /// <summary>Moves windows together, in one batch (one DeferWindowPos), so they never lag each other.</summary>
    public static void Apply(WindowMove? a, WindowMove? b = null)
    {
        var moves = new[] { a, b }.Where(m => m is not null).Select(m => m!.Value).ToArray();
        if (moves.Length == 0) return;
        nint batch = Native.BeginDeferWindowPos(moves.Length);
        foreach (var w in moves)
            if (batch != 0) batch = Native.DeferWindowPos(batch, w.Hwnd, w.After, w.Rect.Left, w.Rect.Top, w.Rect.Width, w.Rect.Height, w.Flags);
        if (batch != 0 && Native.EndDeferWindowPos(batch) != 0) return;
        // A failed batch is dropped whole by Windows: move them one by one.
        foreach (var w in moves) Native.SetWindowPos(w.Hwnd, w.After, w.Rect.Left, w.Rect.Top, w.Rect.Width, w.Rect.Height, w.Flags);
    }

    /// <summary>A catcher's area: the monitor at a point, 1 px short on its taskbar's side only — never the whole monitor,
    /// which the shell would take for a fullscreen app (Now Bar hides, notifications go quiet), yet a click on the other
    /// three outermost rows (a hide-and-seek spot, a corner) is still caught. Hide spots never use the taskbar's edge.</summary>
    public static RECT CatcherArea(System.Numerics.Vector2 at)
    {
        var m = Senses.Monitors.At(at);
        var (_, bar, _) = Senses.Taskbar.Get(m.Handle);
        int edge = bar switch { Sahar.Core.Motion.Edge.Left => 0, Sahar.Core.Motion.Edge.Top => 1, Sahar.Core.Motion.Edge.Right => 2, _ => 3 };
        return ToRECT(OverlayPlan.ShortOnOneSide(m.Bounds, edge));
    }

    /// <summary>Times her windows were raised again (test diagnostics).</summary>
    public static int Raised { get; private set; }

    /// <summary>
    /// 0.14.1 fix 2 (owner: she stayed under the taskbar): topmost windows share one band, and the last one raised is on
    /// top — the taskbar after a click, an always-on-top app. Walks the band from the top (a few windows; cheap): when a
    /// visible, uncloaked window that is not hers sits above one of hers and overlaps <paramref name="area"/>, all her
    /// visible windows go back on top, bottom first, so their own order (card over body, field over card) is kept.
    /// Nothing while <paramref name="area"/> is empty (she is hidden: real fullscreen keeps her away).
    /// </summary>
    public static unsafe bool KeepOnTop(RectI area)
    {
        if (area.Width <= 0 || area.Height <= 0) return false;
        var ours = new List<nint>();
        bool foreign = false, under = false;
        int guard = 0;
        for (nint h = Native.GetTopWindow(0); h != 0 && guard++ < 4096; h = Native.GetWindow(h, 2 /* GW_HWNDNEXT */))
        {
            if (((long)Native.GetWindowLongPtr(h, -20 /* GWL_EXSTYLE */) & Native.WS_EX_TOPMOST) == 0) break;   // the band ends
            if (Native.IsWindowVisible(h) == 0) continue;
            if (Own.Contains(h)) { ours.Add(h); under |= foreign; continue; }
            if (foreign) continue;
            int cloaked = 0;
            if (Native.DwmGetWindowAttribute(h, 14 /* DWMWA_CLOAKED */, &cloaked, sizeof(int)) == 0 && cloaked != 0) continue;
            if (Transient(h)) continue;   // a tooltip or the taskbar's previews: they go by themselves, never covered
            RECT r;
            if (Native.GetWindowRect(h, &r) != 0 && r.Right > area.Left && r.Left < area.Right && r.Bottom > area.Top && r.Top < area.Bottom) foreign = true;
        }
        if (!under) return false;
        for (int i = ours.Count - 1; i >= 0; i--)
            Native.SetWindowPos(ours[i], Native.HWND_TOPMOST, 0, 0, 0, 0, Native.SWP_NOSIZE | 0x0002 /* NOMOVE */ | Native.SWP_NOACTIVATE | 0x0200 /* NOOWNERZORDER */);
        Raised++;
        return true;
    }

    private static readonly HashSet<string> TransientClasses = new(StringComparer.Ordinal)
    {
        "tooltips_class32", "TaskListThumbnailWnd", "TaskListOverlayWnd", "Xaml_WindowedPopupClass", "TopLevelWindowForOverflowXamlIsland",
        "NotifyIconOverflowWindow", "#32768" /* a menu */,
    };

    private static unsafe string Title(nint h)
    {
        char* buf = stackalloc char[64];
        return new string(buf, 0, Math.Max(0, Native.GetWindowText(h, buf, 64)));
    }

    private static unsafe bool Transient(nint h)
    {
        char* buf = stackalloc char[64];
        int n = Native.GetClassName(h, buf, 64);
        return n > 0 && TransientClasses.Contains(new string(buf, 0, n));
    }

    /// <summary>T8 (0.15): every window that asked to be left out of screen capture, so his «اسمح بتصويرها» reaches
    /// them all, live.</summary>
    private static readonly Sahar.Core.Settings.CaptureRegistry Capture = new();

    /// <summary>A window of hers asks to be left out of screen capture (or not: --capturable); his choice decides.</summary>
    public static void SetCaptureExcluded(nint hwnd, bool excluded) => Affinity(hwnd, Capture.Add(hwnd, excluded));

    /// <summary>His «اسمح بتصويرها»: every window of hers still open is set again (nothing when it did not change).</summary>
    public static void AllowCapture(bool allowed)
    {
        int n = 0;
        foreach (var (hwnd, excluded) in Capture.SetAllowed(allowed))
        {
            if (Native.IsWindow(hwnd) == 0) { Capture.Remove(hwnd); continue; }
            Affinity(hwnd, excluded);
            n++;
        }
        if (n > 0) Log.Write($"capture: {(allowed ? "allowed" : "hidden")} ({n} windows)");
    }

    /// <summary>Test mode: his choice, and what Windows says of her open windows (GetWindowDisplayAffinity).</summary>
    public static unsafe string DescribeCapture()
    {
        int windows = 0, hidden = 0;
        foreach (var hwnd in Own)
        {
            uint a;
            if (Native.IsWindow(hwnd) == 0 || Native.GetWindowDisplayAffinity(hwnd, &a) == 0) continue;
            windows++;
            if (a != Native.WDA_NONE) hidden++;
        }
        int wanting = Capture.Wanting.Count(h => Native.IsWindow(h) != 0);
        // 0.34.1: her catchers (menu, game) must never have asked: the call alone froze other apps' popups (bug 1).
        int catchers = Own.Count(h => Capture.Has(h) && Title(h) is "Sahar menu" or "Sahar game");
        return $"allowed={(Capture.Allowed ? "true" : "false")} windows={windows} hidden={hidden} wanting={wanting} registered={Capture.Count} catchers={catchers}";
    }

    private static void Affinity(nint hwnd, bool excluded)
    {
        if (Native.SetWindowDisplayAffinity(hwnd, excluded ? Native.WDA_EXCLUDEFROMCAPTURE : Native.WDA_NONE) == 0)
            Log.Write($"SetWindowDisplayAffinity failed: {Marshal.GetLastPInvokeError()}");
    }
}

/// <summary>
/// The transparent, click-through drawing surface, in physical pixels (per-monitor-v2), whose content is a
/// composition visual tree. It is only as big as she needs (<see cref="OverlayStage"/>): a window covering a whole
/// monitor is a fullscreen app to Windows, Now Bar and other taskbar tools. Mixed DPI is handled by the renderer.
/// </summary>
internal sealed class OverlayWindow : IWindowHandler
{
    public nint Hwnd { get; }
    /// <summary>Where the window is now (screen pixels).</summary>
    public RectI Rect { get; private set; }
    public event Action? DisplayChanged;
    /// <summary>A system setting changed (WM_SETTINGCHANGE): e.g. "Animation effects" on or off.</summary>
    public event Action? SettingChanged;

    public OverlayWindow(bool capturable, RectI initial, bool visible = true, string title = "Sahar")
    {
        Rect = initial;
        Hwnd = Win.Create(this,
            Native.WS_EX_NOREDIRECTIONBITMAP | Native.WS_EX_LAYERED | Native.WS_EX_TRANSPARENT |
            Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE,
            Native.WS_POPUP | (visible ? Native.WS_VISIBLE : 0), Win.ToRECT(initial), title);
        Native.SetLayeredWindowAttributes(Hwnd, 0, 255, Native.LWA_ALPHA);
        Win.SetCaptureExcluded(Hwnd, !capturable);
    }

    /// <summary>Reads where the window really is (Windows may have moved it, e.g. after a display change).</summary>
    public unsafe void Refresh()
    {
        RECT r;
        if (Native.GetWindowRect(Hwnd, &r) != 0) Rect = new RectI(r.Left, r.Top, r.Right, r.Bottom);
    }

    /// <summary>The move to <paramref name="r"/> (none if it is there already): position only when the size is the same.</summary>
    public WindowMove? MoveTo(RectI r)
    {
        if (r.Equals(Rect)) return null;
        bool sameSize = r.Width == Rect.Width && r.Height == Rect.Height;
        Rect = r;
        return new WindowMove(Hwnd, 0, r, Native.SWP_NOACTIVATE | Native.SWP_NOZORDER | (sameSize ? Native.SWP_NOSIZE : 0));
    }

    public nint? OnMessage(nint hwnd, uint msg, nuint wParam, nint lParam)
    {
        switch (msg)
        {
            case Native.WM_MOUSEACTIVATE:
                return Native.MA_NOACTIVATE;
            case Native.WM_DPICHANGED:
                return 0; // the stage sizes it; never let Windows resize it for a new DPI
            case Native.WM_DISPLAYCHANGE:
                DisplayChanged?.Invoke();
                return null;
            case Native.WM_SETTINGCHANGE:
                // Only a work-area change (the taskbar moved or resized) re-plans the screens; any other setting (light or
                // dark apps, animation effects…) must not close her menu (review 0.11 #8).
                if ((uint)wParam == 0x002F /* SPI_SETWORKAREA */) DisplayChanged?.Invoke();
                SettingChanged?.Invoke();
                return null;
            default:
                return null;
        }
    }
}

/// <summary>One window's new place, for a batched move (<see cref="Win.Apply"/>).</summary>
internal readonly record struct WindowMove(nint Hwnd, nint After, RectI Rect, uint Flags);

/// <summary>An almost invisible (alpha 1) window that follows Sahar's body and takes her mouse input.</summary>
internal sealed class InputWindow : IWindowHandler
{
    public nint Hwnd { get; }
    public RectI Rect { get; private set; }
    public Func<nint, uint, nuint, nint, nint?>? Handler { get; set; }

    /// <param name="title">0.21.1: her own fixed words per role (sahar_windows tells them apart): «Sahar input» is the body.</param>
    public InputWindow(bool capturable, RectI initial, string title = "Sahar input")
    {
        Rect = initial;
        Hwnd = Win.Create(this,
            Native.WS_EX_LAYERED | Native.WS_EX_TOPMOST | Native.WS_EX_TOOLWINDOW | Native.WS_EX_NOACTIVATE,
            Native.WS_POPUP | Native.WS_VISIBLE,
            new RECT { Left = initial.Left, Top = initial.Top, Right = initial.Right, Bottom = initial.Bottom },
            title);
        Native.SetLayeredWindowAttributes(Hwnd, 0, 1, Native.LWA_ALPHA);
        Win.SetCaptureExcluded(Hwnd, !capturable);
    }

    /// <summary>The move to <paramref name="r"/> (none if it is there already); it stays on top of the topmost band.</summary>
    public WindowMove? MoveTo(RectI r)
    {
        if (r.Equals(Rect)) return null;
        Rect = r;
        return new WindowMove(Hwnd, Native.HWND_TOPMOST, r, Native.SWP_NOACTIVATE);
    }

    private RectI[] _shape = [];

    /// <summary>0.27 live bug 9: the window is only these parts (rounded, relative to its corner); a click anywhere else in
    /// its rect goes to the window under it. Windows owns the region once it is set.</summary>
    public void Shape(RectI[] parts, int corner)
    {
        if (parts.AsSpan().SequenceEqual(_shape)) return;
        _shape = parts;
        nint all = 0;
        foreach (var p in parts)
        {
            int c = Math.Min(corner, Math.Min(p.Width, p.Height));
            nint one = Native.CreateRoundRectRgn(p.Left, p.Top, p.Right + 1, p.Bottom + 1, c, c);
            if (all == 0) { all = one; continue; }
            Native.CombineRgn(all, all, one, Native.RGN_OR);
            Native.DeleteObject(one);
        }
        if (Native.SetWindowRgn(Hwnd, all, 0) == 0 && all != 0) Native.DeleteObject(all);
    }

    public void SetVisible(bool visible) => Native.ShowWindow(Hwnd, visible ? Native.SW_SHOWNOACTIVATE : Native.SW_HIDE);

    public nint? OnMessage(nint hwnd, uint msg, nuint wParam, nint lParam)
    {
        if (msg == Native.WM_MOUSEACTIVATE) return Native.MA_NOACTIVATE;
        return Handler?.Invoke(hwnd, msg, wParam, lParam);
    }
}
