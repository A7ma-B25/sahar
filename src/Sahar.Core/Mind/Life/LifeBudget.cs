namespace Sahar.Core.Mind.Life;

/// <summary>
/// «وقت تفكيري باليوم» (0.26, spec §4.2, §7.3): her brain's minutes a day for inner life, set by him (0–60, step 5,
/// default 20; 0 = off). A job is charged to the local day it started on, so a job across midnight counts once.
/// </summary>
public sealed class LifeBudget(int limitMinutes)
{
    public int LimitMinutes { get; } = Math.Clamp(limitMinutes, 0, 60);

    public bool Allows(DateOnly day, int usedSeconds) => LimitMinutes > 0 && usedSeconds < LimitMinutes * 60;

    public static (DateOnly Day, int Seconds) Charge(DateTimeOffset started, TimeSpan used) =>
        (DateOnly.FromDateTime(started.DateTime), (int)Math.Max(0, Math.Round(used.TotalSeconds)));
}
