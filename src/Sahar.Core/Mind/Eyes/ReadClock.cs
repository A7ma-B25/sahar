using System.Diagnostics;

namespace Sahar.Core.Mind.Eyes;

/// <summary>
/// 24/12: one clock for a whole read of another program's window. Each request asks it first and gets what is left of the time (never
/// more than its own limit); when the time is over the read ends there and lets go of the lock, instead of going on after nobody waits
/// for it. Pure (<paramref name="elapsed"/>: tests).
/// </summary>
public sealed class ReadClock(TimeSpan limit, Func<TimeSpan>? elapsed = null)
{
    private readonly long _start = Stopwatch.GetTimestamp();

    private double LeftMs => (limit - (elapsed?.Invoke() ?? Stopwatch.GetElapsedTime(_start))).TotalMilliseconds;

    public bool Over => LeftMs < 1;

    /// <summary>How long the next request may take, in ms. Throws <see cref="TimeoutException"/> when the time is over.</summary>
    public uint Next(uint most) => LeftMs is >= 1 and var left ? (uint)Math.Min(most, left) : throw new TimeoutException();
}
