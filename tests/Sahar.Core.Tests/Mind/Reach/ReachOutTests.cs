using Sahar.Core.Mind.Reach;

namespace Sahar.Core.Tests.Mind.Reach;

/// <summary>0.30 Task 4: when she may write to him out there.</summary>
public class ReachOutTests
{
    private static readonly DateTimeOffset Noon = new(2026, 12, 3, 12, 0, 0, TimeSpan.FromHours(3));

    [Theory]
    [InlineData(true, true, false, true)]
    [InlineData(false, true, false, false)]   // he did not turn it on
    [InlineData(true, false, false, false)]   // he is here: she tells him here
    [InlineData(true, true, true, false)]     // quiet hours
    public void OnlyWhenOn_Away_AndNotQuiet(bool on, bool away, bool quiet, bool want) =>
        Assert.Equal(want, new ReachOut().May(on, away, quiet, Noon));

    [Fact]
    public void SixADay_AndTomorrowAgain()
    {
        var r = new ReachOut();
        for (int i = 0; i < ReachOut.MaxADay; i++)
        {
            Assert.True(r.May(true, true, false, Noon));
            r.Sent(Noon);
        }
        Assert.Equal(6, ReachOut.MaxADay);
        Assert.False(r.May(true, true, false, Noon.AddHours(5)));
        Assert.True(r.May(true, true, false, Noon.AddDays(1)));
    }

    [Fact]
    public void AFinishedResearch_SaysHowMany_NeverTheQuestion()
    {
        Assert.Equal("خلصت البحث: 3 خيارات مؤكدة ناطرينك عاللابتوب.", ReachOut.ResearchLine(3));
        Assert.Equal("خلصت البحث: خيار واحد مؤكد ناطرك عاللابتوب.", ReachOut.ResearchLine(1));
        Assert.Equal("خلصت البحث: خيارين مؤكدين ناطرينك عاللابتوب.", ReachOut.ResearchLine(2));
        Assert.Equal("خلصت البحث، بس ما طلع ولا خيار مؤكد. التفاصيل عاللابتوب.", ReachOut.ResearchLine(0));
    }

    [Fact]
    public void ALongLine_IsCut() => Assert.Equal(ReachOut.MaxText, ReachOut.Cut(new string('ا', 5000)).Length);

    [Theory]
    [InlineData(0, "ok")]
    [InlineData(1, "failed")]
    [InlineData(2, "failed")]
    public void HermesExit_IsACode(int exit, string code) => Assert.Equal(code, ReachOut.Code(exit));

    [Fact]
    public void Arguments_AreHisProfile_TheTextByStdin() =>
        Assert.Equal(["-p", "sahar", "send", "--to", "telegram", "-q", "-f", "-"], ReachOut.Arguments);
}
