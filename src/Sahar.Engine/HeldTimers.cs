using Windows.System;

namespace Sahar.Engine;

/// <summary>Audit 2026-12-12: a DispatcherQueueTimer nobody holds may be collected and stop ticking (the timer card froze at 4:55;
/// CI 46249924442 never fell back). These hold them: for the app's life, or a one-shot until it fires.</summary>
internal static class HeldTimers
{
    private static readonly HashSet<DispatcherQueueTimer> Held = [];

    /// <summary>A timer held for the app's life.</summary>
    public static DispatcherQueueTimer CreateHeldTimer(this DispatcherQueue ui)
    {
        var t = ui.CreateTimer();
        lock (Held) Held.Add(t);
        return t;
    }

    /// <summary>Runs <paramref name="tick"/> once after <paramref name="after"/>; held until then, let go after.</summary>
    public static void Once(this DispatcherQueue ui, TimeSpan after, Action tick)
    {
        var t = ui.CreateTimer();
        t.IsRepeating = false;
        t.Interval = after;
        t.Tick += (s, _) =>
        {
            lock (Held) Held.Remove(s);
            tick();
        };
        lock (Held) Held.Add(t);
        t.Start();
    }
}
