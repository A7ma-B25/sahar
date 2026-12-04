namespace Sahar.Core.Find;

/// <summary>0.32.1 (spec §12): no daily count, only <see cref="FindLimits.Gap"/> between two searches, so the engine is not
/// flooded. Kept in memory; never logs.</summary>
public sealed class SearchQuota(Func<DateTimeOffset> now)
{
    /// <summary>A timer of <see cref="FindLimits.Gap"/> may fire a moment early.</summary>
    private static readonly TimeSpan Early = TimeSpan.FromMilliseconds(100);
    private readonly object _gate = new();
    private DateTimeOffset? _last;

    /// <summary>ok | busy.</summary>
    public string Take()
    {
        lock (_gate)
        {
            var t = now();
            if (t - _last is { } since && since >= TimeSpan.Zero && since < FindLimits.Gap - Early) return FindCode.Busy;
            _last = t;
            return FindCode.Ok;
        }
    }
}
