using Sahar.Core.Jobs;

namespace Sahar.Core.Tests.Jobs;

/// <summary>0.32 Task 0: the shapes of a local research; what was stored before them still opens.</summary>
public class InsideContractsTests
{
    [Fact]
    public void Report_WithoutTrail_Opens()
    {
        var r = JobWire.ResultFrom("""{"options":[],"recommendOption":null,"recommendWhy":null,"gaps":[]}""");
        Assert.NotNull(r);
        Assert.Null(r!.Trail);
    }

    [Fact]
    public void Trail_RoundTrips()
    {
        var r = JobWire.ResultFrom(JobWire.Result(new([], null, null, [], new(["قلعة حلب", "Citadel of Aleppo"], "wikipedia", 8, 11))));
        Assert.Equal(["قلعة حلب", "Citadel of Aleppo"], r!.Trail!.Queries);
        Assert.Equal(("wikipedia", 8, 11), (r.Trail.Source, r.Trail.Pages, r.Trail.Quotes));
    }

    /// <summary>The codes are stored and drawn: they never change and never meet.</summary>
    [Fact]
    public void Codes_AreTheAgreedWords() => Assert.Equal(
        ["ok", "nothing", "none", "search-blocked", "offline", "search-limit", "no-pages", "local-only", "slot", "inside-load", "wiki-weak"],
        [InsideCode.Ok, InsideCode.Nothing, InsideCode.None, InsideCode.Blocked, InsideCode.Offline, InsideCode.Limit, InsideCode.NoPages,
            InsideCode.LocalOnly, InsideCode.Slot, InsideCode.Load, InsideCode.Weak]);
}
