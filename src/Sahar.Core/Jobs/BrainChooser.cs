namespace Sahar.Core.Jobs;

/// <summary>0.27 which brain a research job uses (spec §7.1): online while 12 or more are left and no 429 today; else her
/// big local brain when its file is there and the RAM guard passes; else null (the job pauses until tomorrow's quota).</summary>
public static class BrainChooser
{
    public static JobBrain? Choose(int onlineLeft, bool quotaHitToday, bool bigModelPresent, bool ramGuardOk)
    {
        if (onlineLeft >= JobBudget.Reserve && !quotaHitToday) return JobBrain.Online;
        if (bigModelPresent && ramGuardOk) return JobBrain.Local;
        return null;
    }
}
