using System.Numerics;
using Sahar.Core.Geometry;

namespace Sahar.Core.Motion;

/// <summary>0.25: what the pointer is doing with her (sheet M2 #40, 43, 47, 48).</summary>
public enum MouseGesture { None, Over, Tickle, HighFive, Shake }

/// <summary>
/// 0.25 the owner's sheet M2: the pointer and her, from its position (sampled about 30 times a second while it moves,
/// and once a second at rest) — never a click: #47 it rests on her (1.2 s inside her body, hardly moving) → she leans in;
/// #43 it rubs over her (4 turns of at least 6 DIP inside her within 1.5 s) → she laughs; #48 it is shaken near her
/// (5 turns of at least 60 DIP within 2 body widths in 1.2 s) → she gets dizzy (her existing Dizzy); #40 it arrives fast
/// (≥ 1500 DIP/s) and stops on her within 0.4 s → a high five. Each gesture at most once per 15 s. Pure.
/// </summary>
public sealed class MousePlay
{
    public const float OverSeconds = 1.2f, OverStillDip = 30, TickleTurnDip = 6, ShakeTurnDip = 60, FastDipPerSecond = 1500;
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(15);

    private readonly List<(DateTimeOffset At, float X)> _turns = [];
    private Vector2? _last;
    private DateTimeOffset _lastAt;
    private float _dirX, _runX;
    private DateTimeOffset? _overSince;
    private Vector2 _overFrom;
    private DateTimeOffset? _fastAt;
    private readonly Dictionary<MouseGesture, DateTimeOffset> _done = [];

    public MouseGesture Update(DateTimeOffset now, Vector2 cursor, RectF body, float dpi)
    {
        dpi = MathF.Max(0.5f, dpi);
        bool inside = body.Contains(cursor.X, cursor.Y);
        float pad = body.Width * 2;
        bool near = cursor.X >= body.X - pad && cursor.X <= body.Right + pad && cursor.Y >= body.Y - pad && cursor.Y <= body.Bottom + pad;
        var gesture = MouseGesture.None;

        if (_last is { } last)
        {
            float dt = (float)(now - _lastAt).TotalSeconds;
            var d = (cursor - last) / dpi;
            if (dt > 0 && dt < 0.5f && d.Length() / dt >= FastDipPerSecond && !inside) _fastAt = now;
            // Turns along x: a run of at least a few DIP one way, then the other.
            if (MathF.Abs(d.X) > 0.5f)
            {
                float dir = MathF.Sign(d.X);
                if (dir == _dirX) _runX += MathF.Abs(d.X);
                else
                {
                    if (_dirX != 0 && _runX >= TickleTurnDip) _turns.Add((now, _runX));
                    _dirX = dir;
                    _runX = MathF.Abs(d.X);
                }
            }
        }
        _last = cursor;
        _lastAt = now;
        _turns.RemoveAll(t => now - t.At > TimeSpan.FromSeconds(1.5));

        // #48 a shake near her: big turns, quickly.
        var big = _turns.Count(t => now - t.At <= TimeSpan.FromSeconds(1.2) && t.X >= ShakeTurnDip);
        if (near && big >= 5) gesture = MouseGesture.Shake;
        // #43 rubbing over her: small turns, on her.
        else if (inside && _turns.Count >= 4 && _turns.All(t => t.X < ShakeTurnDip)) gesture = MouseGesture.Tickle;
        // #40 fast in, stopped on her.
        else if (inside && _fastAt is { } f && now - f <= TimeSpan.FromSeconds(0.4) && now > f) { gesture = MouseGesture.HighFive; _fastAt = null; }

        // #47 resting on her.
        if (inside)
        {
            if (_overSince is null || Vector2.Distance(cursor, _overFrom) / dpi > OverStillDip) { _overSince = now; _overFrom = cursor; }
            else if (gesture == MouseGesture.None && (now - _overSince.Value).TotalSeconds >= OverSeconds) gesture = MouseGesture.Over;
        }
        else _overSince = null;

        if (gesture == MouseGesture.None) return gesture;
        if (_done.TryGetValue(gesture, out var at) && now - at < Every && now >= at) return MouseGesture.None;
        _done[gesture] = now;
        _turns.Clear();
        _overSince = null;
        return gesture;
    }

    /// <summary>The move a gesture plays (#48 is her existing Dizzy).</summary>
    public static MotionKind? MotionFor(MouseGesture g) => g switch
    {
        MouseGesture.Over => MotionKind.LeanIn,
        MouseGesture.Tickle => MotionKind.Tickle,
        MouseGesture.HighFive => MotionKind.HighFive,
        MouseGesture.Shake => MotionKind.Dizzy,
        _ => null,
    };
}

/// <summary>0.25 (sheet M3 #51–53): what happened to the window he was in front of.</summary>
public enum WindowChange { None, Closed, Minimized, Maximized }

/// <summary>
/// 0.25: watches the window in front (an app window she could perch on), once a second, by its state alone — closed
/// (gone), minimized, or newly maximized — and says what changed, with where it was. Pure.
/// </summary>
public sealed class WindowWatch
{
    private nint _hwnd;
    private RectF _rect;
    private bool _zoomed;

    public RectF Last => _rect;

    /// <param name="front">The window in front now and its facts (0 = none she watches).</param>
    /// <param name="watchedExists">Does the window watched last time still exist?</param>
    /// <param name="watchedIconic">Is it minimized now?</param>
    public (WindowChange Change, RectF Where) Update(nint front, RectF frontRect, bool frontZoomed, bool watchedExists, bool watchedIconic)
    {
        var old = _hwnd;
        (WindowChange, RectF) result = (WindowChange.None, _rect);
        if (old != 0)
        {
            if (!watchedExists) result = (WindowChange.Closed, _rect);
            else if (watchedIconic) result = (WindowChange.Minimized, _rect);
            else if (front == old && frontZoomed && !_zoomed) result = (WindowChange.Maximized, frontRect);
        }
        // Next time: the window in front now (never the one that just closed or went down).
        bool gone = result.Item1 is WindowChange.Closed or WindowChange.Minimized;
        _hwnd = gone && front == old ? 0 : front;
        if (_hwnd != 0) { _rect = frontRect; _zoomed = frontZoomed; }
        else _zoomed = false;
        return result;
    }

    /// <summary>The window watched now (0 = none).</summary>
    public nint Watched => _hwnd;

    public static MotionKind? MotionFor(WindowChange c) => c switch
    {
        WindowChange.Closed => MotionKind.WindowPeek,
        WindowChange.Maximized => MotionKind.WindowTop,
        WindowChange.Minimized => MotionKind.WindowFollow,
        _ => null,
    };
}
