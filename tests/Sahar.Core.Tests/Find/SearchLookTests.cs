using Sahar.Core.Find;

namespace Sahar.Core.Tests.Find;

/// <summary>25/12: what one look at the engine's page means. A page still coming when the time is up is a slow line, never «ما في نت»
/// (his laptop: the page answered in 0.7 s, its files took longer than the 8 s, and she said there was no internet).</summary>
public class SearchLookTests
{
    private static readonly SearchReply Nothing = new(FindCode.None, []), Robot = new(FindCode.Blocked, []);
    private static SearchReply Hits(int n) => new(FindCode.Ok, [.. Enumerable.Range(1, n).Select(i => new SearchHit($"https://a{i}.example/", "t", ""))]);

    private static string? Look(SearchReply read, bool parsed = false, bool done = false, bool ok = false, int status = 0, bool late = false, bool draws = false) =>
        SearchLook.At(read, new PageState(parsed, done, ok, status), late, draws)?.Code;

    [Fact]
    public void StillComing_LooksAgain_ThenItIsSlow()
    {
        Assert.Null(Look(Nothing));
        Assert.Null(Look(Nothing, parsed: true));
        Assert.Equal(FindCode.Slow, Look(Nothing, late: true));
        Assert.Equal(FindCode.Slow, Look(Nothing, parsed: true, late: true, draws: true));   // his laptop on 25/12
    }

    [Fact]
    public void Links_AreTakenOnceThePageIsRead_NotWhenItsFilesEnd()
    {
        Assert.Null(Look(Hits(3)));                                                          // half a page: the rest is on its way
        Assert.Equal(FindCode.Ok, Look(Hits(3), parsed: true));
        Assert.Equal(FindCode.Ok, Look(Hits(FindLimits.Links)));                             // all she takes
        Assert.Equal(FindCode.Ok, Look(Hits(3), late: true));                                // time is up: what came is not thrown away
    }

    [Fact]
    public void NoAnswerAtAll_IsNoInternet()
    {
        Assert.Equal(FindCode.Offline, Look(Nothing, done: true));
        Assert.Equal(FindCode.Offline, Look(Nothing, done: true, late: true, draws: true));
    }

    /// <summary>The line broke in the middle of the page: that is not «ما طلعت ولا نتيجة».</summary>
    [Fact]
    public void CutInTheMiddle_IsSlow()
    {
        Assert.Equal(FindCode.Slow, Look(Nothing, parsed: true, done: true, ok: false, status: 200));
        Assert.Equal(FindCode.Ok, Look(Hits(4), parsed: true, done: true, ok: false, status: 200));
    }

    [Fact]
    public void Refused_IsNeverNothingFound()
    {
        Assert.Equal(FindCode.Blocked, Look(Robot, parsed: true));
        Assert.Equal(FindCode.Blocked, Look(Nothing, parsed: true, done: true, ok: true, status: 202));
        Assert.Equal(FindCode.Blocked, Look(Nothing, parsed: true, done: true, ok: false, status: 503));
    }

    [Fact]
    public void EmptyPage_DrawnLater_IsWaitedFor()
    {
        Assert.Equal(FindCode.None, Look(Nothing, parsed: true, done: true, ok: true, status: 200));
        Assert.Null(Look(Nothing, parsed: true, done: true, ok: true, status: 200, draws: true));
        Assert.Equal(FindCode.None, Look(Nothing, parsed: true, done: true, ok: true, status: 200, late: true, draws: true));
    }

    /// <summary>The full page is the light one's backup: asked when the light page refused or was empty, and its answer counts only
    /// with links; a slow or cut line is not asked for a page twenty times heavier.</summary>
    [Theory]
    [InlineData(FindCode.Ok, false)]
    [InlineData(FindCode.Slow, false)]
    [InlineData(FindCode.Offline, false)]
    [InlineData(FindCode.Blocked, true)]
    [InlineData(FindCode.None, true)]
    public void Backup(string light, bool asks)
    {
        Assert.Equal(asks, SearchLook.AsksFull(light));
        if (!asks) return;
        Assert.Equal(FindCode.Ok, SearchLook.Best(new(light, []), Hits(2)).Code);
        foreach (var full in new[] { FindCode.None, FindCode.Slow, FindCode.Offline, FindCode.Blocked })
            Assert.Equal(light, SearchLook.Best(new(light, []), new(full, [])).Code);
    }
}
