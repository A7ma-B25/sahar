namespace Sahar.Core.Mind.Runtime;

/// <summary>1ج: her brain's process fell by itself while «يا سحر» needs it: how long to wait before it starts again. Three tries,
/// each later than the one before, then no more until an hour passed without a fall (never a loop).</summary>
public sealed class MindRevive
{
    private static readonly TimeSpan[] Waits = [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(2)];
    private int _falls;
    private DateTimeOffset _last = DateTimeOffset.MinValue;

    public TimeSpan? Next(DateTimeOffset now)
    {
        if (now - _last > TimeSpan.FromHours(1)) _falls = 0;
        _last = now;
        return _falls < Waits.Length ? Waits[_falls++] : null;
    }
}
