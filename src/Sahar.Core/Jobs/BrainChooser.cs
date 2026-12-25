namespace Sahar.Core.Jobs;

/// <summary>0.32 the facts the choice is made from: numbers and yes/no only.</summary>
public sealed record BrainInputs(bool LocalOnly, bool HasOnlineKey, bool HasLocalKey, bool HermesUp, int OnlineLeft,
    bool QuotaHitToday, bool BigModelPresent, bool RamGuardOk, bool InsideReady, bool LocalFirst = false);

/// <summary>0.27 which brain a research job uses (spec §7.1; 0.32 §8.3): Hermes online while it has a key, 12 or more are left and no
/// 429 today; else Hermes on her big local brain when it has a key, the file is there and the RAM guard passes; else her own loop
/// (any model: spec §8.4); else null. «محلي فقط» leaves out the online brain only (owner 24/12/2026: a search he asks for is its own
/// leave; one he did not ask for never gets here, <see cref="JobRunner.His"/>).</summary>
public static class BrainChooser
{
    public const string NoBrain = "no-brain", LocalBusy = "local-busy";

    public static JobBrain? Choose(BrainInputs i)
    {
        // 2د «مين أول بالبحث»: her big local brain first when he chose it and it can run; the online budget only gates Online
        if (i.LocalFirst && i.HermesUp && i.HasLocalKey && i.BigModelPresent && i.RamGuardOk) return JobBrain.Local;
        if (!i.LocalOnly && i.HermesUp && i.HasOnlineKey && i.OnlineLeft >= JobBudget.Reserve && !i.QuotaHitToday) return JobBrain.Online;
        if (i.HermesUp && i.HasLocalKey && i.BigModelPresent && i.RamGuardOk) return JobBrain.Local;
        return i.InsideReady ? JobBrain.Inside : null;
    }

    /// <summary>25/12: only today's room is short for the online brain that would take it (nothing else is wrong). While other jobs hold part of
    /// that room, it waits for what they give back, and is neither put off till tomorrow nor sent to the slow one.</summary>
    public static bool OnlyShort(BrainInputs i) =>
        !i.LocalOnly && i.HermesUp && i.HasOnlineKey && !i.QuotaHitToday && i.OnlineLeft < JobBudget.Reserve
        && !(i.LocalFirst && i.HasLocalKey && i.BigModelPresent && i.RamGuardOk);

    /// <summary>25/12, his plan of 22/12 («إذن لكل بحث، والباقي بيضل محلي»): under «محلي فقط» nothing here can do this search and none
    /// will by waiting, but an online key could: she asks him, each time. What is left of today's quota is said after his yes.</summary>
    public static bool NeedsLeave(BrainInputs i) =>
        i.LocalOnly && i.HermesUp && i.HasOnlineKey && Choose(i) is null && Why(i) == JobRunner.LocalOnlyCode;

    /// <summary>Why there is none (<see cref="Choose"/> is null): a code. Spec §7: a 429 today = «quota», only too little left =
    /// «quota-short» (she asks «بكرا؟»); both need an online key, or tomorrow changes nothing.
    /// «local-busy»: her big model is there with its key and only has no room now. «local-only»: «محلي فقط» is on and her big
    /// brain or its key is not there.</summary>
    public static string Why(BrainInputs i) =>
        i.LocalOnly ? i.HasLocalKey && i.BigModelPresent && !i.RamGuardOk ? LocalBusy : JobRunner.LocalOnlyCode
        : i.HasOnlineKey && i.QuotaHitToday ? "quota"
        : i.HasOnlineKey && i.OnlineLeft < JobBudget.Reserve ? "quota-short"
        : i.HasLocalKey && i.BigModelPresent && !i.RamGuardOk ? LocalBusy
        : NoBrain;
}
