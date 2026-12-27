using Sahar.Core.Mind.Models;
using Sahar.Core.Mind.Runtime;

namespace Sahar.Core.Tests.Mind.Runtime;

/// <summary>1ب: her first word comes sooner (she read her instructions before he asked, the big model has its own numbers), and she
/// looks at the free RAM when she loads.</summary>
public sealed class Brain1bTests
{
    private static readonly HardwareProbe HisPc = new(32_510, [new Gpu(Gpu.Intel, 128, false), new Gpu(Gpu.Nvidia, 6_012, false)], true, 200_000);
    private static long Big => ModelCatalog.Find(ModelCatalog.BigId)!.Bytes;
    private const long Small = 4_977_171_584;

    // ---- 18: her instructions are read once per server and text ----

    private sealed class Reads
    {
        public object? Server = new();
        public readonly List<string> Asked = [];
        public Func<Task> Work = () => Task.CompletedTask;
        public Primer Primer => _primer ??= new(() => Server, (s, _) => { lock (Asked) Asked.Add(s); return Work(); }, _ => { });
        private Primer? _primer;
    }

    [Fact]
    public async Task Primer_ReadsOnce_ForEveryWaiter()
    {
        var gate = new TaskCompletionSource();
        var r = new Reads { Work = () => gate.Task };
        var first = r.Primer.ReadyAsync("HER", TestContext.Current.CancellationToken);
        var second = r.Primer.ReadyAsync("HER", TestContext.Current.CancellationToken);
        Assert.False(first.IsCompleted);
        gate.SetResult();
        await Task.WhenAll(first, second);
        await r.Primer.ReadyAsync("HER", TestContext.Current.CancellationToken);
        Assert.Equal(["HER"], r.Asked);
    }

    [Fact]
    public async Task Primer_NewServerOrNewInstructions_ReadsAgain()
    {
        var r = new Reads();
        await r.Primer.ReadyAsync("HER", default);
        r.Server = new();
        await r.Primer.ReadyAsync("HER", default);
        await r.Primer.ReadyAsync("HER 2", default);
        Assert.Equal(["HER", "HER", "HER 2"], r.Asked);
    }

    /// <summary>26/12: the seven used her server in between.</summary>
    [Fact]
    public async Task Primer_AfterSomethingElseWasRead_ReadsAgain_ButNotInTheMiddle()
    {
        var gate = new TaskCompletionSource();
        var r = new Reads { Work = () => gate.Task };
        var first = r.Primer.ReadyAsync("HER", TestContext.Current.CancellationToken);
        r.Primer.Forget();   // her own reading is under way: it counts
        Assert.True(r.Primer.Reading);   // the seven wait for it: what the server reads meanwhile would be kept with it
        gate.SetResult();
        await first;
        Assert.False(r.Primer.Reading);
        await r.Primer.ReadyAsync("HER", TestContext.Current.CancellationToken);
        Assert.Equal(["HER"], r.Asked);
        r.Primer.Forget();
        await r.Primer.ReadyAsync("HER", TestContext.Current.CancellationToken);
        Assert.Equal(["HER", "HER"], r.Asked);
    }

    [Fact]
    public async Task Primer_ACancelledWait_LeavesTheReadingForTheNext()
    {
        var gate = new TaskCompletionSource();
        var r = new Reads { Work = () => gate.Task };
        using var gone = new CancellationTokenSource();
        var first = r.Primer.ReadyAsync("HER", gone.Token);
        gone.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => first);
        var next = r.Primer.ReadyAsync("HER", TestContext.Current.CancellationToken);
        gate.SetResult();
        await next;
        Assert.Single(r.Asked);
    }

    [Fact]
    public async Task Primer_AFailure_NeverStopsHerAnswer_AndIsTriedAgain()
    {
        var r = new Reads { Work = () => throw new InvalidOperationException() };
        await r.Primer.ReadyAsync("HER", default);
        await r.Primer.ReadyAsync("HER", default);
        Assert.Equal(2, r.Asked.Count);
    }

    [Fact]
    public async Task Primer_NothingLoaded_DoesNothing()
    {
        var r = new Reads { Server = null };
        await r.Primer.ReadyAsync("HER", default);
        Assert.Empty(r.Asked);
    }

    // ---- 19: awake longer on the charger ----

    [Theory]
    [InlineData(5, false, 12_000, 30)]   // on the charger with room: half an hour
    [InlineData(5, false, 2_000, 5)]     // his other programs need the RAM
    [InlineData(5, true, 12_000, 1)]     // on battery
    [InlineData(1, false, 12_000, 1)]    // what he chose himself stays
    [InlineData(15, false, 12_000, 15)]
    [InlineData(30, false, 1_000, 30)]
    [InlineData(30, true, 12_000, 1)]
    public void Idle_Minutes(int setting, bool battery, long freeRamMB, int want) => Assert.Equal(want, IdlePolicy.Minutes(setting, battery, freeRamMB));

    // ---- 20: the big model's own numbers (measured on his laptop: the first answer 36 s → 17 s) ----

    private static string? Val(IReadOnlyList<string> a, string flag) => a.ToList().IndexOf(flag) is var i && i >= 0 && i + 1 < a.Count ? a[i + 1] : null;

    [Fact]
    public void BigModel_ReadsInBiggerPieces()
    {
        var a = ServerArgs.For(Tiers.ForModel(Tiers.Plan(HisPc), HisPc, Big), "m", 1, "k", ServerArgs.Threads(24, 0));
        Assert.Equal(("2048", "2048", "10", "10"), (Val(a, "-b"), Val(a, "-ub"), Val(a, "-tb"), Val(a, "-t")));
    }

    [Fact]
    public void SmallModel_KeepsItsNumbers()
    {
        var a = ServerArgs.For(Tiers.Plan(HisPc), "m", 1, "k", ServerArgs.Threads(24, 0));
        Assert.Equal((null, null, "4", "4"), (Val(a, "-b"), Val(a, "-ub"), Val(a, "-tb"), Val(a, "-t")));
    }

    // ---- 21: the RAM that is free now ----

    [Theory]
    [InlineData(17_000, true)]    // his laptop with his usual programs
    [InlineData(12_000, false)]   // a game or many tabs open
    public void FitsNow_BigModel_CountsTheFreeRam(long freeMB, bool fits)
    {
        var p = HisPc with { FreeRamMB = freeMB };
        Assert.Equal(fits, Tiers.FitsNow(Tiers.ForModel(Tiers.Plan(p), p, Big), p, Big));
    }

    [Fact]
    public void FitsNow_SmallModelOnTheGpu_NeedsLittle() =>
        Assert.True(Tiers.FitsNow(Tiers.Plan(HisPc), HisPc with { FreeRamMB = 3_000 }, Small));

    [Fact]
    public void ForNow_TheSmallOneStepsIn_HisChoiceStays()
    {
        var big = ModelCatalog.Find(ModelCatalog.BigId)! with { Installed = true };
        var small = ModelCatalog.Find(ModelCatalog.DefaultId)! with { Installed = true };
        bool Fits(ModelEntry m) => m.Id != big.Id;
        Assert.Equal(small.Id, Tiers.ForNow(big, [big, small], Fits).Id);
        Assert.Equal(big.Id, Tiers.ForNow(big, [big, small], _ => true).Id);
        Assert.Equal(big.Id, Tiers.ForNow(big, [big], Fits).Id);                                  // nothing smaller: slow, never silent
        Assert.Equal(big.Id, Tiers.ForNow(big, [big, small with { Installed = false }], Fits).Id);
        Assert.Equal(small.Id, Tiers.ForNow(small, [big, small], m => m.Id != small.Id).Id);      // never a bigger one
    }

    [Fact]
    public void SmallForNow_HerLine_SaysWhy() => Assert.Contains("رام", RuntimeText.SmallForNow);

    /// <summary>28/12: 60 of her 157 own lines were cut at 45 s: a brain that had been asleep read her instructions (33 s) inside that time.</summary>
    [Theory]
    [InlineData("chat", true)]
    [InlineData("voice", true)]
    [InlineData("initiative", true)]
    [InlineData("reflect", false)]   // ten minutes of its own
    [InlineData("draft", false)]     // other instructions
    public void WhoseInstructions_AreReadBeforeTheClock(string source, bool first) => Assert.Equal(first, Primer.First(source));

}
