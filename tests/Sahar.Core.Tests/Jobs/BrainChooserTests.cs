using Sahar.Core.Jobs;

namespace Sahar.Core.Tests.Jobs;

/// <summary>0.27 Task 11 (spec §7.1): online, else her big local brain, else pause. 0.32: only a brain it has a key for, and «محلي فقط».</summary>
public sealed class BrainChooserTests
{
    private static readonly BrainInputs All = new(false, true, true, true, 25, false, true, true, false);

    [Fact]
    public void Choose_Table()
    {
        Assert.Equal(JobBrain.Online, BrainChooser.Choose(All));
        Assert.Equal(JobBrain.Online, BrainChooser.Choose(All with { OnlineLeft = 12 }));
        Assert.Equal(JobBrain.Online, BrainChooser.Choose(All with { InsideReady = true }));
        Assert.Equal(JobBrain.Local, BrainChooser.Choose(All with { HasOnlineKey = false }));      // the bug
        Assert.Equal(JobBrain.Local, BrainChooser.Choose(All with { OnlineLeft = 11 }));
        Assert.Equal(JobBrain.Local, BrainChooser.Choose(All with { QuotaHitToday = true }));
        Assert.Null(BrainChooser.Choose(All with { OnlineLeft = 11, HasLocalKey = false }));
        Assert.Null(BrainChooser.Choose(All with { OnlineLeft = 0, BigModelPresent = false }));
        Assert.Null(BrainChooser.Choose(All with { OnlineLeft = 0, RamGuardOk = false }));
        Assert.Null(BrainChooser.Choose(All with { HermesUp = false }));
        // 24/12: «محلي فقط» leaves out the online brain, never a search he asked for
        Assert.Equal(JobBrain.Local, BrainChooser.Choose(All with { LocalOnly = true }));
        foreach (var none in new[] { All with { HasLocalKey = false }, All with { BigModelPresent = false }, All with { RamGuardOk = false }, All with { HermesUp = false } })
        {
            Assert.Null(BrainChooser.Choose(none with { LocalOnly = true }));
            Assert.Equal(JobBrain.Inside, BrainChooser.Choose(none with { LocalOnly = true, InsideReady = true }));
        }
        Assert.Equal(JobBrain.Inside, BrainChooser.Choose(All with { HermesUp = false, InsideReady = true }));
        // spec §8.4: her own loop works on the small model; the big one is only for Hermes' local profile
        Assert.Equal(JobBrain.Inside, BrainChooser.Choose(All with { HermesUp = false, InsideReady = true, BigModelPresent = false }));
        Assert.Equal(JobBrain.Inside, BrainChooser.Choose(All with { HermesUp = false, InsideReady = true, RamGuardOk = false }));
    }

    [Fact] public void LocalFirst_BigReady_TakesLocal_WithOnlineLeft() => Assert.Equal(JobBrain.Local, BrainChooser.Choose(All with { LocalFirst = true }));
    [Fact] public void LocalFirst_NoBigModel_FallsToOnline() => Assert.Equal(JobBrain.Online, BrainChooser.Choose(All with { LocalFirst = true, BigModelPresent = false }));
    [Fact] public void LocalFirst_QuotaShort_StillLocal() => Assert.Equal(JobBrain.Local, BrainChooser.Choose(All with { LocalFirst = true, OnlineLeft = 3 }));
    [Fact] public void OnlineFirst_IsTodaysOrder() => Assert.Equal(JobBrain.Online, BrainChooser.Choose(All with { LocalFirst = false, OnlineLeft = 25 }));
    [Fact] public void LocalFirst_LocalOnly_NoBigModel_NeverOnline() => Assert.Null(BrainChooser.Choose(All with { LocalFirst = true, LocalOnly = true, BigModelPresent = false }));

    /// <summary>25/12: «إذن لكل بحث»: under «محلي فقط» he is asked only when nothing here can do the search and an online key can.</summary>
    [Fact]
    public void NeedsLeave_OnlyWhenNothingHereCan()
    {
        var his = All with { LocalOnly = true, HasLocalKey = false };   // his laptop on 25/12: the online key only
        Assert.True(BrainChooser.NeedsLeave(his));
        Assert.True(BrainChooser.NeedsLeave(All with { LocalOnly = true, BigModelPresent = false }));
        Assert.True(BrainChooser.NeedsLeave(his with { OnlineLeft = 0 }));                       // the quota is said after his yes, as on any day
        Assert.False(BrainChooser.NeedsLeave(his with { LocalOnly = false }));
        Assert.False(BrainChooser.NeedsLeave(his with { HasOnlineKey = false }));
        Assert.False(BrainChooser.NeedsLeave(his with { HermesUp = false }));
        Assert.False(BrainChooser.NeedsLeave(his with { InsideReady = true }));
        Assert.False(BrainChooser.NeedsLeave(All with { LocalOnly = true }));                    // her big brain does it here
        Assert.False(BrainChooser.NeedsLeave(All with { LocalOnly = true, RamGuardOk = false })); // it only waits for room
    }

    [Fact]
    public void Why_Table()
    {
        Assert.Equal("local-only", BrainChooser.Why(All with { LocalOnly = true, HasLocalKey = false }));
        Assert.Equal("local-only", BrainChooser.Why(All with { LocalOnly = true, BigModelPresent = false, RamGuardOk = false }));
        Assert.Equal("quota", BrainChooser.Why(All with { QuotaHitToday = true, BigModelPresent = false }));
        Assert.Equal("quota-short", BrainChooser.Why(All with { OnlineLeft = 11, BigModelPresent = false }));
        Assert.Equal("no-brain", BrainChooser.Why(All with { HasOnlineKey = false, BigModelPresent = false }));
        Assert.Equal("no-brain", BrainChooser.Why(All with { HasOnlineKey = false, QuotaHitToday = true, BigModelPresent = false }));   // no key: tomorrow changes nothing
        // review M2: the big model is there with its key, only no room for it now; a file that is not there is no wait
        var local = All with { HasOnlineKey = false };
        Assert.Equal("local-busy", BrainChooser.Why(local with { RamGuardOk = false }));
        Assert.Equal("no-brain", BrainChooser.Why(local with { RamGuardOk = false, BigModelPresent = false }));
        Assert.Equal("no-brain", BrainChooser.Why(local with { RamGuardOk = false, HasLocalKey = false }));
        Assert.Equal("quota", BrainChooser.Why(All with { QuotaHitToday = true, RamGuardOk = false }));   // an online key: «بكرا؟» as before
        Assert.Equal("local-busy", BrainChooser.Why(All with { LocalOnly = true, RamGuardOk = false }));   // 24/12: it only waits for room
    }
}
