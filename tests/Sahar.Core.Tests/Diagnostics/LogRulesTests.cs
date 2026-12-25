using Sahar.Core.Diagnostics;

namespace Sahar.Core.Tests.Diagnostics;

public class LogRulesTests
{
    [Theory]
    [InlineData("2026-11-07 21:29:49.653 exit 0", true)]
    [InlineData("2026-11-07 21:29:49.653 exit 3", true)]
    [InlineData("2026-11-08 12:52:15.155 life: waiting: next turn at 12:57:31", false)]
    [InlineData("2026-11-10 18:21:28.145 show: start at 0", false)]
    [InlineData("", true)]
    [InlineData(null, true)]
    public void EndedCleanly(string? last, bool clean) => Assert.Equal(clean, LogRules.EndedCleanly(last));

    [Fact]
    public void Timestamp_IsTheLinesTimeOnly()
    {
        Assert.Equal("2026-11-08 12:52:15.155", LogRules.Timestamp("2026-11-08 12:52:15.155 life: Stretch"));
        Assert.Null(LogRules.Timestamp("garbage"));
    }

    [Theory]
    [InlineData("next turn at 18:21:43", "next turn")]
    [InlineData("next turn at 09:00:00", "next turn")]
    [InlineData("busy (Wake)", "busy (Wake)")]
    [InlineData("you are away", "you are away")]
    [InlineData("you are typing", "you are typing")]
    public void WaitKind(string reason, string kind) => Assert.Equal(kind, LogRules.WaitKind(reason));
    [Fact]
    public void EndedCleanly_ASessionEndIsClean() =>
        Assert.True(LogRules.EndedCleanly("2026-11-10 23:59:01.000 session: end"));

    [Fact]
    public void OneShot_SaysEachThingOnce()
    {
        var once = new OneShot();
        Assert.True(once.First("settings-not-saved"));
        Assert.False(once.First("settings-not-saved"));
        Assert.True(once.First("other"));
    }

    /// <summary>2أ «المقر»: how the island drew goes to settings.log as whole numbers and one fixed word; whatever else a page could
    /// put in the message never does.</summary>
    [Fact]
    public void HqLine_WholeNumbersAndAFixedWord_OrNothing()
    {
        static string? Line(string json) => LogRules.HqLine(System.Text.Json.JsonDocument.Parse(json).RootElement);
        Assert.Equal("hq: pictures=900 p95=7 ms pieces=80 triangles=390000 end=left",
            Line("""{"type":"hq-frames","frames":900,"p95":7,"calls":80,"triangles":390000,"end":"left","q":"سؤالو"}"""));
        Assert.EndsWith("end=slow", Line("""{"frames":1,"p95":70,"calls":1,"triangles":1,"end":"slow"}"""));
        Assert.EndsWith("end=lost", Line("""{"frames":1,"p95":70,"calls":1,"triangles":1,"end":"lost"}"""));
        Assert.Null(Line("""{"frames":900,"p95":7,"calls":80,"triangles":390000,"end":"شو ما كان"}"""));
        Assert.Null(Line("""{"frames":900,"p95":7,"calls":80,"triangles":390000}"""));
        Assert.Null(Line("""{"frames":"سؤالو","p95":7,"calls":80,"triangles":1,"end":"left"}"""));
        Assert.Null(Line("""{"frames":-1,"p95":7,"calls":80,"triangles":1,"end":"left"}"""));
        Assert.Null(Line("""{"p95":7,"calls":80,"triangles":1,"end":"left"}"""));
    }
}
