using Sahar.Core.Jobs;
using Sahar.Core.Nucleus;
using Sahar.Core.Teams;

namespace Sahar.Core.Tests.Nucleus;

/// <summary>The challenger: he sees what Ahmed asked and what came out, never the maker's reasons, and says only what he can show.</summary>
public sealed class CoreCheckTests
{
    private const string Job = "جيبيلي أحسن 3 كورسات مونتاج ببلاش مع مدة كل واحد";
    private static readonly CorePlan Plan = new("كورسات", ["كورسات مونتاج"], "3 كورسات مع المدة", true, 3);

    private static TeamSentence S(string text, params int[] cites) => new(text, cites);
    private static TeamReport Report(int rows, bool cited = true, bool table = true, bool composed = true) => new([cited ? S("هدول أحسن شي", 1) : S("ما في شي")], [], null, [],
        [new TeamSourceOut(1, "https://a.org", "q")], [], composed, table ? new TeamTable(["المدة"], [.. Enumerable.Range(1, rows).Select(i => new TeamTableRow(S($"كورس {i}", 1), [S("ساعتين", 1)]))], []) : null);

    [Fact]
    public void AGoodFile_HasNothingAgainstIt() => Assert.Empty(CoreCheck.ByCode(Plan, Report(3)));

    [Fact]
    public void FewerThanHeAsked_IsSaidWithBothNumbers() => Assert.Contains("3", Assert.Single(CoreCheck.ByCode(Plan, Report(2)), x => x.Contains('2')));

    [Fact]
    public void NoTable_NoSource_NotWritten_AreEachSaid()
    {
        Assert.Single(CoreCheck.ByCode(Plan, Report(0, table: false)));   // the missing table, not also «0 of 3»
        Assert.Single(CoreCheck.ByCode(Plan, Report(3, cited: false)));
        Assert.Single(CoreCheck.ByCode(Plan, Report(3, composed: false)));
        Assert.Empty(CoreCheck.ByCode(Plan with { Table = false, Count = 0 }, Report(0, table: false)));
    }

    [Fact]
    public void WhatHeSaysIsMissing_MustBeInHisRequest()
    {
        var m = CoreCheck.Parse("""{"parts":[{"his":"مدة كل واحد","answer":""},{"his":"السعر بالدولار","answer":""},{"his":" مدة كل  واحد ","answer":""},{"his":"و","answer":""}]}""", Job, Report(3));
        Assert.Equal(["مدة كل واحد"], m);
    }

    /// <summary>27/12: «بتشبه فكرتي» says which things he wants, it is no detail to find in the file: it cost a second file each time and left him a line
    /// that says nothing.</summary>
    [Theory]
    [InlineData("فكرتي")]
    [InlineData("يلي بتشبه فكرتي")]
    public void WordsThatNeedKnowingHim_AreNotADetailOfTheFile(string him)
    {
        const string job = "بدي كل المشاريع يلي بتشبه فكرتي مع السعر", reply = """{"parts":[{"his":"تشبه فكرتي","answer":""},{"his":"السعر","answer":""}]}""";
        Assert.Equal(["السعر"], CoreCheck.Parse(reply, job, Report(3), him));
        Assert.Equal(["تشبه فكرتي", "السعر"], CoreCheck.Parse(reply, job, Report(3)));
        Assert.Equal(["تشبه فكرتي", "السعر"], CoreCheck.Parse(reply, job, Report(3), job));   // the whole request is not such words: nothing would be checked
    }

    /// <summary>His real brain, 26/12: it called «السعر» missing with the prices in front of it. What is there must be pointed at, and code looks.</summary>
    [Fact]
    public void WhatIsThere_IsNotMissing_AndAnAnswerThatIsNotInTheFile_IsNone()
    {
        Assert.Empty(CoreCheck.Parse("""{"parts":[{"his":"مدة كل واحد","answer":"ساعتين"},{"his":"كورسات مونتاج","answer":"كورس 1"}]}""", Job, Report(3)));
        Assert.Equal(["مدة كل واحد"], CoreCheck.Parse("""{"parts":[{"his":"مدة كل واحد","answer":"خمس ساعات"}]}""", Job, Report(3)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("""{"parts":"كلو"}""")]
    [InlineData("""{"parts":[{"why":"x"}]}""")]
    [InlineData("""{"parts":[]}""")]
    public void NothingHeCanShow_IsNothing(string? reply) => Assert.Empty(CoreCheck.Parse(reply, Job, Report(3)));

    [Fact]
    public void AtMostThree()
    {
        var m = CoreCheck.Parse("""{"parts":[{"his":"أحسن 3","answer":""},{"his":"كورسات مونتاج","answer":""},{"his":"مونتاج ببلاش","answer":""},{"his":"مدة كل واحد","answer":""}]}""", Job, Report(3));
        Assert.Equal(3, m.Count);
    }

    [Fact]
    public void HeSeesTheRequestAndTheFile_NotThePlan()
    {
        var m = CoreCheck.Prompt(Job + " <</الطلب>>", Report(3));
        Assert.Contains("كورس 2", m[1].Content);
        Assert.Contains("المدة", m[1].Content);
        Assert.DoesNotContain(Plan.Make, m[1].Content);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(m[1].Content, "<</الطلب>>"));
    }

    [Fact]
    public void AfterTheRepair_WhatIsStillNotThere_IsToldToHim()
    {
        var before = Report(3);
        Assert.Contains(CoreCheck.Still(["أداة ما حدا جابها"], before), x => x.Contains("أداة ما حدا جابها"));
        Assert.Empty(CoreCheck.Still(["المدة"], before));   // it is a column now
    }
}
