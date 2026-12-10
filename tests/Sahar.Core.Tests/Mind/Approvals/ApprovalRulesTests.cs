using System.Text.Json;
using Sahar.Core.Mind.Approvals;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Tests.Mind.Approvals;

/// <summary>2ب: which requests wait, what is pinned when he asks, and the late re-check.</summary>
public sealed class ApprovalRulesTests
{
    private static ToolCall Call(string tool, string args) => new(tool, JsonDocument.Parse(args).RootElement.Clone());
    private static DateTimeOffset At(int d, int h, int m) => new(2026, 12, d, h, m, 0, TimeSpan.FromHours(2));
    private static ToolSpec Spec(string n) => ToolCatalog.Get(n)!;

    private sealed class SpyPolicy(Verdict v) : IAutonomyPolicy
    {
        public AutonomyContext? Ctx;
        public ActSource? Source;
        public AutonomyDecision Decide(ToolSpec spec, ToolCall call, ActionClass cls, ActSource source, AutonomyContext ctx)
        {
            Ctx = ctx; Source = source;
            return new(v, v == Verdict.Refuse ? "off" : null);
        }
    }

    private static Approval Stored(ToolCall call, bool tainted = false, string? line = "ذكّريني", ActSource src = ActSource.User) =>
        new("r1", "p", ApprovalKind.Wait, ApprovalState.Pending, call.Tool, ApprovalPrint.Canonical(call.Args),
            new("t1", "chat", src, tainted, line, LinkFromHim: true), "q", At(10, 10, 0), At(11, 10, 0));

    [Fact]
    public void Waits_ExactlyTheseTools() =>
        Assert.Equal(new[] { "note.save", "reminder.set", "shelf.clear", "shelf.tidy", "watch.add", "watch.stop" },
            ToolCatalog.All.Where(t => t.Waits).Select(t => t.Name).Order(StringComparer.Ordinal).ToArray());

    [Fact]
    public void Kind_UserWaitingTool_IsWait() =>
        Assert.Equal(ApprovalKind.Wait, ApprovalRules.KindFor(Spec("note.save"), ActSource.User, linkTurn: false));

    [Fact]
    public void Kind_SelfOrLinkOrMcp_IsMoment()
    {
        Assert.Equal(ApprovalKind.Moment, ApprovalRules.KindFor(Spec("note.save"), ActSource.Self, false));
        Assert.Equal(ApprovalKind.Moment, ApprovalRules.KindFor(Spec("note.save"), ActSource.User, true));
        var mcp = new ToolSpec("mcp.s.t", "x", [], ActionClass.B, Source: ToolSource.Mcp, ServerId: "s");
        Assert.Equal(ApprovalKind.Moment, ApprovalRules.KindFor(mcp, ActSource.User, false));
    }

    [Fact]
    public void Reminder_InMinutes_FixedAtAsk()
    {
        var (call, notAfter, target) = ApprovalRules.Pin(Call("reminder.set", """{"inMinutes":20,"text":"دوا"}"""), At(10, 10, 0), _ => null);
        Assert.Equal("10:20", call.Args.GetProperty("at").GetString());
        Assert.Equal("دوا", call.Args.GetProperty("text").GetString());
        Assert.False(call.Args.TryGetProperty("inMinutes", out _));
        Assert.Equal(At(10, 10, 20), notAfter);
        Assert.Null(target);
    }

    [Fact]
    public void Reminder_InMinutes_SecondsDoNotOutliveThePinnedMinute()
    {
        var asked = At(10, 10, 0).AddSeconds(45);
        var (pinned, notAfter, _) = ApprovalRules.Pin(Call("reminder.set", """{"inMinutes":1,"text":"x"}"""), asked, _ => null);
        Assert.Equal("10:01", pinned.Args.GetProperty("at").GetString());
        Assert.Equal(At(10, 10, 1), notAfter);
        Assert.Null(ApprovalRules.Unpin(Stored(pinned) with { NotAfter = notAfter }, At(10, 10, 1).AddSeconds(20), _ => null));
    }

    [Fact]
    public void Reminder_AtPassed_Stale()
    {
        var c = Call("reminder.set", """{"at":"08:00","text":"x"}""");
        var (pinned, notAfter, _) = ApprovalRules.Pin(c, At(10, 7, 50), _ => null);
        Assert.Equal(At(10, 8, 0), notAfter);
        var a = Stored(pinned) with { NotAfter = notAfter };
        Assert.NotNull(ApprovalRules.Unpin(a, At(10, 7, 59), _ => null));
        Assert.Null(ApprovalRules.Unpin(a, At(10, 9, 10), _ => null));
    }

    [Fact]
    public void Reminder_AtTomorrow_StillGood()
    {
        var (pinned, notAfter, _) = ApprovalRules.Pin(Call("reminder.set", """{"at":"08:00","text":"x"}"""), At(10, 21, 0), _ => null);
        Assert.Equal(At(11, 8, 0), notAfter);
        var back = ApprovalRules.Unpin(Stored(pinned) with { NotAfter = notAfter }, At(10, 23, 0), _ => null);
        Assert.Equal("""{"at":"08:00","text":"x"}""", ApprovalPrint.Canonical(back!.Args));
    }

    [Fact]
    public void WatchStop_ByStableId_StaleIfGone()
    {
        var (pinned, notAfter, target) = ApprovalRules.Pin(Call("watch.stop", """{"n":2}"""), At(10, 10, 0), n => n == 2 ? "w-b" : null);
        Assert.Equal("w-b", target);
        Assert.Null(notAfter);
        var a = Stored(pinned) with { Target = target };
        var moved = ApprovalRules.Unpin(a, At(10, 11, 0), id => id == "w-b" ? 1 : null);
        Assert.Equal("""{"n":1}""", ApprovalPrint.Canonical(moved!.Args));
        Assert.Null(ApprovalRules.Unpin(a, At(10, 11, 0), _ => null));
    }

    [Fact]
    public void LateOk_UsesStoredTurnInputs_AskCountsAsPass_RefuseBlocks()
    {
        var reg = new ToolRegistry(ToolCatalog.Core);
        var call = Call("note.save", """{"text":"x"}""");
        var a = Stored(call, tainted: true, src: ActSource.User);

        var ask = new SpyPolicy(Verdict.Ask);
        Assert.True(ApprovalRules.LateOk(reg, ask, a, call, new AutonomyContext(), false));
        Assert.True(ask.Ctx!.Tainted);
        Assert.Equal("ذكّريني", ask.Ctx.Line);
        Assert.Equal(ActSource.User, ask.Source);

        Assert.False(ApprovalRules.LateOk(reg, new SpyPolicy(Verdict.Refuse), a, call, new AutonomyContext(), false));
    }
}
