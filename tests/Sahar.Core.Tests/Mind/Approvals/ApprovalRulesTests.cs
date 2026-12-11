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
    public void WatchStop_NoPageAtAsk_Stale()
    {
        var (pinned, _, target) = ApprovalRules.Pin(Call("watch.stop", """{"n":5}"""), At(10, 10, 0), _ => null);
        Assert.Null(target);
        // A watch added later takes any number: with no page pinned, the yes must not stop it.
        Assert.Null(ApprovalRules.Unpin(Stored(pinned), At(11, 10, 0), _ => 1));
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

    /// <summary>Fixwave F1: the box showed «بعمل هيك؟ (حفظت ملاحظة)» for every note, so he could not tell two apart. A waiting
    /// request's question says what it will do with its content (spec §8.5), clipped short.</summary>
    [Fact]
    public void Question_OfAWaitingTool_SaysItsContent()
    {
        var note = ToolTemplates.Question(Call("note.save", """{"text":"اشتري خبز وحليب"}"""));
        Assert.Contains("بحفظ هالملاحظة", note);
        Assert.Contains("اشتري خبز وحليب", note);
        Assert.DoesNotContain("بعمل هيك", note);

        var at = ToolTemplates.Question(Call("reminder.set", """{"at":"20:00","text":"اتصل بأمي"}"""));
        Assert.Contains("اتصل بأمي", at);
        Assert.Contains("الساعة", at);
        Assert.Contains("بعد", ToolTemplates.Question(Call("reminder.set", """{"inMinutes":5,"text":"الشاي"}""")));

        var watch = ToolTemplates.Question(Call("watch.add", """{"url":"https://news.example/a","label":"أخبار"}"""));
        Assert.Contains("أخبار", watch);
        Assert.Contains("news.example", watch);
        Assert.Contains("الأسعار", ToolTemplates.Question(Call("watch.stop", """{"n":2}"""), page: "الأسعار"));
        Assert.Contains("رتّب", ToolTemplates.Question(Call("shelf.tidy", "{}")));
        Assert.Equal("فضّي رفّي؟", ToolTemplates.Question(Call("shelf.clear", "{}")));

        var longNote = ToolTemplates.Question(Call("note.save", $$"""{"text":"{{new string('س', 200)}}"}"""));
        Assert.Contains("…", longNote);
        Assert.True(longNote.Length < 90, longNote);
        foreach (var t in new[] { "note.save", "reminder.set", "watch.add", "watch.stop", "shelf.tidy" })
            Assert.DoesNotContain("بعمل هيك", ToolTemplates.Question(Call(t, """{"text":"x","at":"20:00","url":"https://a.example","label":"l","n":1}""")));
    }
}
