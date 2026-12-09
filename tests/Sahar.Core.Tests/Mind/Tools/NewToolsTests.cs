using System.Text.Json;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Log;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Hands;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Settings;
using Sahar.Core.Tests.Mind.Online;
using static Sahar.Core.Tests.Mind.Turn.TurnRunnerTests;

namespace Sahar.Core.Tests.Mind.Tools;

/// <summary>2ج Task 5 (spec §6ب.2): page, screen, day and clock as tools.</summary>
public sealed class NewToolsTests
{
    private static readonly DateTimeOffset Wed = new(2026, 12, 9, 20, 15, 0, TimeSpan.FromHours(3));

    [Fact]
    public void ClockNow_IsTheLocalTime()
    {
        var o = DayTools.Clock(Wed);
        Assert.True(o.Ok);
        Assert.Contains("المسا", o.Summary);
        Assert.Contains("الأربعا", o.Summary);
        using var d = JsonDocument.Parse(o.Data!);
        Assert.Equal("2026-12-09T20:15", d.RootElement.GetProperty("local").GetString());
        Assert.Equal("wed", d.RootElement.GetProperty("day").GetString());
    }

    [Theory]
    [InlineData(7, "الصبح")]
    [InlineData(13, "الضهر")]
    [InlineData(2, "بالليل")]
    public void ClockNow_PartOfDay(int hour, string part) =>
        Assert.Contains(part, DayTools.Clock(new DateTimeOffset(2026, 12, 9, hour, 0, 0, TimeSpan.FromHours(3))).Summary);

    [Fact]
    public void DaySummary_EmptyLog_SaysNothingRecorded()
    {
        var log = MindParts.ActionLog(new MemBox(), _ => null, () => Wed);
        Assert.Equal(DayTools.NothingToday, DayTools.Day(log, Wed).Summary);
    }

    [Fact]
    public void DaySummary_FromTheLogNotInvented_DoneOnly()
    {
        var log = MindParts.ActionLog(new MemBox(), _ => null, () => Wed);
        log.Append("timer.start", "شغّلت مؤقت ٥ دقايق", ActSource.User, null, ActionOutcome.Done, null);
        log.Append("app.open", "فتحت المفكرة", ActSource.User, null, ActionOutcome.AskedNo, null);
        var o = DayTools.Day(log, Wed);
        Assert.Contains("شغّلت مؤقت ٥ دقايق", o.Summary);
        Assert.DoesNotContain("فتحت المفكرة", o.Summary);   // he said no: it did not happen
    }

    [Theory]
    [InlineData("page.read")]
    [InlineData("screen.look")]
    [InlineData("day.summary")]
    [InlineData("clock.now")]
    public void Specs_NoArgs_ExtraRefused(string name)
    {
        var spec = ToolCatalog.Get(name)!;
        Assert.True(spec.ReadOnly);
        Assert.Equal(ActionClass.Read, spec.Class);
        var reg = MindParts.ToolRegistry([spec]);
        Assert.True(reg.Validate(new ToolCall(name, JsonDocument.Parse("{}").RootElement.Clone())).Ok);
        Assert.False(reg.Validate(new ToolCall(name, JsonDocument.Parse("{\"x\":1}").RootElement.Clone())).Ok);
    }

    [Theory]
    [InlineData("page.read")]
    [InlineData("screen.look")]
    [InlineData("clipboard.read")]
    public void WebPageScreenClipboard_TaintTheTurn(string name) => Assert.True(HandsCatalog.ReadsUntrusted(name));

    [Fact]
    public async Task LocalBrain_LooksThroughTheTool_PictureInOneToolLessStep()
    {
        // 2ج: with the fast path only for when no brain is there, «شو عالشاشة؟» is her local brain's call too.
        var llm = new FakeLlm();
        llm.Reply(Decision(actions: "[{\"tool\":\"screen.look\",\"args\":{}}]", next: "need-results"));
        llm.Reply(Decision(say: "شايفة محرر كود"));
        var hello = new MindMsg { T = "hello", Address = new MindAddress(Gender.Male, null), Tools = ToolCatalog.All, Caps = new MindCaps(true, true, Sahar.Core.Mind.Memory.MindVoice.Complementary) };
        var io = new FakeIO { Engine = c => new MindMsg { T = "tool-result", Id = c.Id, Call = c.Call, Ok = true, Text = "شفت الشاشة", Data = "{\"hwnd\":7}" } };
        var png = new byte[] { 9, 9 };
        string? asked = null;
        await new TurnRunner(llm, new FakePrompts(), new FakeStore()) { Eyes = () => (true, true), Shot = d => { asked = d; return png; } }
            .RunAsync(new MindMsg { T = "turn", Id = "t1", Source = "chat", Text = "شو في عالشاشة" }, hello, io, default);
        Assert.Contains("screen.look", llm.Requests[0].JsonSchema!);
        Assert.Equal("{\"hwnd\":7}", asked);
        var read = llm.Requests[1];
        Assert.Same(png, read.Messages[^1].Png);
        Assert.DoesNotContain("screen.look", read.JsonSchema!);   // the reading step runs nothing
        Assert.Equal("شايفة محرر كود", io.Final.Text);
    }

    [Fact]
    public async Task LocalBrain_ScreenWithoutEyes_SaysSo_NoGuess()
    {
        var llm = new FakeLlm();
        llm.Reply(Decision(actions: "[{\"tool\":\"screen.look\",\"args\":{}}]", next: "need-results", say: "شايفة فيلم"));
        var hello = new MindMsg { T = "hello", Address = new MindAddress(Gender.Male, null), Tools = ToolCatalog.All, Caps = new MindCaps(true, true, Sahar.Core.Mind.Memory.MindVoice.Complementary) };
        var io = new FakeIO { Engine = c => new MindMsg { T = "tool-result", Id = c.Id, Call = c.Call, Ok = true, Text = "شفت الشاشة", Data = "{\"hwnd\":7}" } };
        await new TurnRunner(llm, new FakePrompts(), new FakeStore()) { Eyes = () => (false, true), Shot = _ => [1] }
            .RunAsync(new MindMsg { T = "turn", Id = "t1", Source = "chat", Text = "شو في عالشاشة" }, hello, io, default);
        Assert.Single(llm.Requests);
        Assert.Equal(Sahar.Core.Mind.Eyes.EyesWords.NoEyes, io.Final.Text);
    }
}
