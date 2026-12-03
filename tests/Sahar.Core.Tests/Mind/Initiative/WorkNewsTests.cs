using Sahar.Core.Jobs;
using Sahar.Core.Mind.Initiative;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Mind.Initiative;

/// <summary>0.30 Task 5: the morning summary and the decision he left open.</summary>
public class WorkNewsTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 3, 9, 0, 0, TimeSpan.FromHours(3));
    private static readonly DateOnly Today = new(2026, 12, 3);

    [Theory]
    [InlineData(9, null, true)]
    [InlineData(4, null, false)]
    [InlineData(5, null, true)]
    [InlineData(12, null, false)]   // opened at noon: no morning today
    [InlineData(9, "2026-12-02", true)]
    [InlineData(9, "2026-12-03", false)]   // once a day
    public void MorningIsOnce_FromFiveToNoon(int hour, string? last, bool due) =>
        Assert.Equal(due, WorkNews.MorningDue(Now.AddHours(hour - 9), last is null ? null : DateOnly.Parse(last, System.Globalization.CultureInfo.InvariantCulture)));

    [Fact]
    public void NothingToSay_IsSilence() => Assert.Null(WorkNews.Morning(new WorkFacts(0, null, 0, 0, 0)));

    [Fact]
    public void TheLine_SaysOnlyWhatIsThere()
    {
        Assert.Equal("صباح الخير 🌙 اليوم عندك تذكيرين (أولهن 10:30).", WorkNews.Morning(new WorkFacts(2, new TimeOnly(10, 30), 0, 0, 0)));
        Assert.Equal("صباح الخير 🌙 اليوم عندك تذكير 08:05، وقرار ناطرك من بحث.", WorkNews.Morning(new WorkFacts(1, new TimeOnly(8, 5), 1, 0, 0)));
        Assert.Equal("صباح الخير 🌙 اليوم عندك 3 قرارات ناطرينك من البحث، وبحث لسا شغّال، وصفحة تغيّرت من يلي عم راقبهن.", WorkNews.Morning(new WorkFacts(0, null, 3, 1, 1)));
        Assert.Equal("صباح الخير 🌙 اليوم عندك 5 تذكيرات (أولهن 07:00)، وقرارين ناطرينك من البحث، وبحثين لسا شغّالين، و4 صفحات تغيّروا من يلي عم راقبهن.", WorkNews.Morning(new WorkFacts(5, new TimeOnly(7, 0), 2, 2, 4)));
    }

    private static Job Ready(string id, double hoursOld, bool shown = true, string? choice = null, JobState state = JobState.Ready) =>
        new(id, "research", "سؤال", 10, 1, state, JobBrain.Online, null, null, 0, 0, 0, Now.AddHours(-hoursOld), null, null, JobProposal.Research, null, null, choice, Shown: shown);

    [Fact]
    public void ADecision_WaitsADay_AndIsDroppedAfterTwoWeeks()
    {
        var s = new WorkMemo();
        Assert.Null(DecisionNudge.Next([Ready("a", 19)], s, Now));
        Assert.Equal("a", DecisionNudge.Next([Ready("a", 21)], s, Now)!.Id);
        Assert.Null(DecisionNudge.Next([Ready("a", 24 * 15)], s, Now));
        Assert.Null(DecisionNudge.Next([Ready("a", 30, shown: false), Ready("b", 30, choice: "1"), Ready("c", 30, state: JobState.Decided)], s, Now));
    }

    [Fact]
    public void AtMostTwice_ADayApart_AndOneAtATime()
    {
        var s = new WorkMemo();
        Job[] jobs = [Ready("a", 40), Ready("b", 30)];
        Assert.Equal("a", DecisionNudge.Next(jobs, s, Now)!.Id);
        s = s.Nudged("a", Now);
        Assert.Null(DecisionNudge.Next(jobs, s, Now.AddHours(5)));            // one a day, whichever it is
        s = s.Nudged("b", Now.AddHours(25));
        Assert.Equal("a", DecisionNudge.Next(jobs, s, Now.AddHours(50))!.Id);
        s = s.Nudged("a", Now.AddHours(50));
        Assert.Equal("b", DecisionNudge.Next(jobs, s, Now.AddHours(75))!.Id);
        s = s.Nudged("b", Now.AddHours(75));
        Assert.Null(DecisionNudge.Next(jobs, s, Now.AddHours(100)));
    }

    [Fact]
    public void TheQuestion_IsOnTheLaptopOnly()
    {
        Assert.Equal("لسا ناطرك قرار من بحث «أحسن مايك للتسجيل». بدك نشوفو سوا؟", DecisionNudge.Line(Ready("a", 30) with { Goal = "أحسن مايك للتسجيل" }));
        Assert.Contains("…»", DecisionNudge.Line(Ready("a", 30) with { Goal = new string('س', 90) }));
        Assert.DoesNotContain("سؤال", DecisionNudge.OutsideLine);
    }

    [Fact]
    public void TheState_IsKept_AndABrokenOneIsEmpty()
    {
        var dir = Directory.CreateTempSubdirectory("sahar-work-").FullName;
        try
        {
            var box = new SecretBox(dir, new TestKeyWrap());
            var s = new WorkMemo { Morning = Today }.Nudged("a", Now);
            s.Save(box);
            var back = WorkMemo.Load(box)!;
            Assert.Null(WorkMemo.Load(new WatchTests.BusyBox(box) { Busy = true }));   // review I5: busy is not «nothing said yet»
            Assert.Equal(Today, back.Morning);
            Assert.Equal(1, back.Nudges["a"].Count);
            box.Write(WorkMemo.File, [1, 2, 3]);
            Assert.Null(WorkMemo.Load(box)!.Morning);
        }
        finally { Directory.Delete(dir, true); }
    }
}
