using Sahar.Core.Mind.Bench;
using Sahar.Core.Security;

namespace Sahar.Core.Tests.Security;

/// <summary>2هـ-1 Task 2 (spec §4.4): the week sum, the spike, the one calm line.</summary>
public sealed class SecurityWeekTests
{
    private static readonly DateOnly End = new(2026, 12, 11);
    private static SecurityDay Day(int back, int scanned = 0, int flagged = 0, int asked = 0) =>
        new(End.AddDays(-back), scanned, flagged, flagged, 0, 0, 0, 0, asked, 0, 0);

    [Fact]
    public void Of_SumsSevenDays()
    {
        var w = SecurityWeek.Of([Day(0, 3, 1, 1), Day(6, 4, 2, 1), Day(7, 100, 100, 100), Day(-1, 100, 100, 100)], End);
        Assert.Equal((7, 3, 3, 2), (w.Scanned, w.Flagged, w.Hidden, w.Asked));   // days 7 back and tomorrow are outside
    }

    [Fact]
    public void Spike_FiveAndDouble_True()
    {
        // earlier four weeks: 8 flagged in all → mean 2; this week 5 ≥ 5 and ≥ 4
        Assert.True(SecurityWeek.Spike([Day(0, flagged: 5), Day(10, flagged: 4), Day(30, flagged: 4)], End));
    }

    [Fact]
    public void Spike_FourOnly_False() => Assert.False(SecurityWeek.Spike([Day(0, flagged: 4)], End));

    [Fact]
    public void Spike_FiveButNotDouble_False()
    {
        // mean 3 (12 over four weeks): 5 < 6
        Assert.False(SecurityWeek.Spike([Day(0, flagged: 5), Day(10, flagged: 12)], End));
    }

    [Fact]
    public void Spike_NoHistoryFive_True() => Assert.True(SecurityWeek.Spike([Day(0, flagged: 5)], End));

    [Fact]
    public void Line_AllCases_PassDialect()
    {
        var lines = new[]
        {
            SecurityWeek.SpikeQuestion,
            SecurityWeek.Line(null),
            SecurityWeek.Line(SecurityWeek.Of([], End)),
            SecurityWeek.Line(SecurityWeek.Of([Day(0, 12)], End)),
            SecurityWeek.Line(SecurityWeek.Of([Day(0, 12, 3, 2)], End)),
        };
        foreach (var l in lines) Assert.True(DialectScore.Pass(l), l);
        Assert.Equal("هالأسبوع فحصت 12 نص من برّا، و3 منهن كان فيهن شي مدسوس، والحارس طلب كبستك مرتين.", lines[4]);
        Assert.Equal("هالأسبوع فحصت 12 نص من برّا، وما لقيت شي مدسوس.", lines[3]);
    }

    // his word: «1 مرات» is wrong Arabic; the count reads naturally
    [Theory]
    [InlineData(0, "والحارس ما احتاج كبستك.")]
    [InlineData(1, "والحارس طلب كبستك مرة وحدة.")]
    [InlineData(2, "والحارس طلب كبستك مرتين.")]
    [InlineData(3, "والحارس طلب كبستك 3 مرات.")]
    public void Line_AskedCount_ReadsNaturally(int asked, string tail)
    {
        var l = SecurityWeek.Line(SecurityWeek.Of([Day(0, 12, 3, asked)], End));
        Assert.EndsWith("مدسوس، " + tail, l);
        Assert.True(DialectScore.Pass(l), l);
    }
}
