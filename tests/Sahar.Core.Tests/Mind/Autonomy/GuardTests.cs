using System.Text.Json;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Log;
using Sahar.Core.Mind.Reach;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Tests.Mind.Autonomy;

/// <summary>2أ: the guard's composition, moved out of the engine's HandleCall, one row per path.</summary>
public sealed class GuardTests
{
    private sealed class FixedPolicy(AutonomyDecision d) : IAutonomyPolicy
    {
        public ActionClass? Class;
        public AutonomyContext? Ctx;
        public AutonomyDecision Decide(ToolSpec spec, ToolCall call, ActionClass cls, ActSource source, AutonomyContext ctx)
        {
            Class = cls;
            Ctx = ctx;
            return d;
        }
    }

    private static readonly ToolSpec McpTool = new("mcp.files.read_file", "x", [], ActionClass.B, Source: ToolSource.Mcp, ServerId: "s1");
    private static readonly ToolRegistry Registry = new([.. ToolCatalog.All, McpTool]);
    private static readonly FixedPolicy ActAll = new(new(Verdict.Act));

    private static ToolCall Call(string tool, string args = "{}") => new(tool, JsonDocument.Parse(args).RootElement.Clone());
    private static readonly ToolCall Timer = Call("timer.start", "{\"minutes\":5}");
    private static readonly ToolCall Pause = Call("music.control", "{\"op\":\"pause\"}");

    private static GuardInput In(ActSource source = ActSource.User, string kind = "chat", bool link = false, string? gate = null,
        bool hisTimer = false, bool callPause = false, bool fromHim = true, Action? gateAsked = null) =>
        new(kind, source, Tainted: false, LinkTurn: link, Line: "شغلة", new AutonomyContext(), hisTimer, callPause,
            () => { gateAsked?.Invoke(); return gate; }, _ => fromHim);

    private static (Verdict, string?, string?) Row(GuardResult r) => (r.Verdict, r.Reason, r.Error);

    [Fact]
    public void Check_Table()
    {
        Assert.Equal((Verdict.Refuse, null, "invalid"), Row(Guard.Check(Registry, ActAll, Call("timer.start", "{\"nope\":1}"), In())));
        Assert.Equal((Verdict.Refuse, null, "unavailable"), Row(Guard.Check(Registry, ActAll, Call("no.such"), In())));
        Assert.Equal((Verdict.Refuse, null, "unavailable"), Row(Guard.Check(new ToolRegistry(ToolCatalog.Core), ActAll, Call("web.open", "{\"url\":\"https://a.com\"}"), In())));

        var asks = new FixedPolicy(new(Verdict.Ask, "b-class"));
        Assert.Equal((Verdict.Ask, "b-class", null), Row(Guard.Check(Registry, asks, Call("web.open", "{\"url\":\"https://a.com\"}"), In(fromHim: false))));
        Assert.Equal(ActionClass.B, asks.Class);

        Assert.Equal((Verdict.Refuse, "link", null), Row(Guard.Check(Registry, ActAll, Call(McpTool.Name), In(link: true))));
        Assert.Equal((Verdict.Ask, "link", null), Row(Guard.Check(Registry, ActAll, Timer, In(link: true))));

        var outside = Guard.Check(Registry, ActAll, Pause, In(kind: "outside"));
        Assert.Equal((Verdict.Refuse, "outside", null), Row(outside));
        Assert.Equal(OutsideDoor.NeedsYou, outside.PointTo);

        Assert.Equal((Verdict.Refuse, "gate:prayer", null), Row(Guard.Check(Registry, ActAll, Timer, In(ActSource.Self, gate: "prayer"))));
        Assert.Equal((Verdict.Act, null, null), Row(Guard.Check(Registry, ActAll, Pause, In(ActSource.Self, gate: "prayer", callPause: true))));
        Assert.Equal((Verdict.Ask, "his-timer", null), Row(Guard.Check(Registry, ActAll, Timer, In(ActSource.Self, hisTimer: true))));
        Assert.Equal((Verdict.Act, null, null), Row(Guard.Check(Registry, ActAll, Timer, In(hisTimer: true))));
    }

    [Fact]
    public void LinkAndOutside()
    {
        Assert.Equal(Verdict.Refuse, Guard.Check(Registry, ActAll, Call(McpTool.Name), In(link: true)).Verdict);
        Assert.Equal(Verdict.Ask, Guard.Check(Registry, ActAll, Pause, In(link: true)).Verdict);
        Assert.Equal(Verdict.Act, Guard.Check(Registry, ActAll, Timer, In(kind: "outside")).Verdict);
        Assert.Equal(Verdict.Refuse, Guard.Check(Registry, new FixedPolicy(new(Verdict.Ask, "b-class")), Timer, In(kind: "outside")).Verdict);
    }

    /// <summary>24/12: Claude's research is refused under «محلي فقط» (and when nobody said how it is); his own goes.</summary>
    [Fact]
    public void Research_UnderLocalOnly_HisOnly()
    {
        var reg = new ToolRegistry([ResearchTool.Spec]);
        var call = Call(ResearchTool.Name, "{\"question\":\"x\"}");
        Assert.Equal(Verdict.Refuse, Guard.Check(reg, ActAll, call, In(link: true)).Verdict);
        Assert.Equal(Verdict.Ask, Guard.Check(reg, ActAll, call, In(link: true) with { LocalOnly = false }).Verdict);
        Assert.Equal(Verdict.Act, Guard.Check(reg, ActAll, call, In() with { LocalOnly = true }).Verdict);
    }

    /// <summary>25/12 «إذن لكل بحث»: a research that must go online under «محلي فقط» asks him each time, on his own line too, whatever
    /// its grant; Claude's door and a line from outside never get it.</summary>
    [Fact]
    public void Research_OnlineLeave_AsksEveryTime()
    {
        var policy = new AutonomyPolicy();
        foreach (var spec in new[] { ResearchTool.Spec, DeptTools.For([Sahar.Core.Teams.StaffRegistry.Research])! })
        {
            var call = Call(spec.Name, spec.Name == ResearchTool.Name ? "{\"question\":\"x\"}" : "{\"dept\":\"" + Sahar.Core.Teams.StaffRegistry.Research + "\",\"ask\":\"x\"}");
            Assert.Equal(Verdict.Act, Guard.Check(new ToolRegistry([spec]), policy, call, In() with { LocalOnly = true }).Verdict);
            var reg = new ToolRegistry([spec with { AsksOnline = true }]);
            var asked = Guard.Check(reg, policy, call, In() with { LocalOnly = true });
            Assert.Equal((Verdict.Ask, "online-leave"), (asked.Verdict, asked.Reason));
            Assert.Equal(Verdict.Ask, Guard.Check(reg, policy, call, In() with { LocalOnly = true, Tainted = true }).Verdict);
            Assert.Equal(Verdict.Refuse, Guard.Check(reg, policy, call, In(link: true) with { LocalOnly = true }).Verdict);
            Assert.Equal(Verdict.Refuse, Guard.Check(reg, policy, call, In() with { LocalOnly = true, TurnKind = "outside" }).Verdict);
            Assert.Equal(Verdict.Refuse, Guard.Check(reg, policy, call, In(ActSource.Self) with { LocalOnly = true }).Verdict);
        }
    }

    /// <summary>The engine's answer carries his leave only when he was asked for it and said yes.</summary>
    [Theory]
    [InlineData(true, ActionOutcome.AskedYes, "online")]
    [InlineData(true, ActionOutcome.Done, null)]
    [InlineData(false, ActionOutcome.AskedYes, null)]
    public void OnlineLeave_OnlyFromHisYes(bool asks, ActionOutcome how, string? brain) =>
        Assert.Equal(brain, ToolGrants.Leave(ResearchTool.Spec with { AsksOnline = asks }, how));

    [Fact]
    public void LinkTurn_HidesHisLine_TaintPassesThrough()
    {
        var p = new FixedPolicy(new(Verdict.Act));
        Guard.Check(Registry, p, Timer, In(link: true) with { Tainted = true });
        Assert.Null(p.Ctx!.Line);
        Assert.True(p.Ctx.Tainted);
        Guard.Check(Registry, p, Timer, In());
        Assert.Equal("شغلة", p.Ctx!.Line);
    }

    [Fact]
    public void GateAskedOnlyWhenNeeded()
    {
        int asked = 0;
        Guard.Check(Registry, ActAll, Timer, In(ActSource.User, gate: "prayer", gateAsked: () => asked++));
        Guard.Check(Registry, new FixedPolicy(new(Verdict.Refuse, "away")), Timer, In(ActSource.Self, gate: "prayer", gateAsked: () => asked++));
        Guard.Check(Registry, ActAll, Pause, In(ActSource.Self, gate: "prayer", callPause: true, gateAsked: () => asked++));
        Assert.Equal(0, asked);
        Guard.Check(Registry, ActAll, Timer, In(ActSource.Self, gateAsked: () => asked++));
        Assert.Equal(1, asked);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("draft", true)]
    [InlineData("find", true)]
    [InlineData("chat", false)]
    public void TurnRefuses(string? kind, bool refused) => Assert.Equal(refused, Guard.TurnRefuses(kind));

    // 2د spec §4.3 step 1: dept.ask passes the same guard as research.start; his line starts it, her own turns cannot.
    [Theory]
    [InlineData(ActSource.User, false, Verdict.Act, null)]
    [InlineData(ActSource.Self, false, Verdict.Refuse, "self-tool")]
    [InlineData(ActSource.User, true, Verdict.Ask, "tainted")]
    public void DeptAsk_SameVerdictAsResearchStart(ActSource source, bool tainted, Verdict expected, string? reason)
    {
        var reg = new ToolRegistry([ResearchTool.Spec, DeptTools.For(["البحث"])!]);
        var policy = Sahar.Core.Mind.MindParts.Policy();
        var research = Guard.Check(reg, policy, Call(ResearchTool.Name, """{"question":"سؤال"}"""), In(source) with { Tainted = tainted });
        var dept = Guard.Check(reg, policy, Call(DeptTools.Name, """{"dept":"البحث","ask":"سؤال"}"""), In(source) with { Tainted = tainted });
        Assert.Equal((expected, reason), (research.Verdict, research.Reason));
        Assert.Equal((research.Verdict, research.Reason), (dept.Verdict, dept.Reason));
    }

    [Fact]
    public void DeptExam_HisLineAsks_HersRefused()
    {
        var reg = new ToolRegistry([DeptTools.Exam]);
        var policy = Sahar.Core.Mind.MindParts.Policy();
        var call = Call(DeptTools.ExamName, """{"dept":"البحث"}""");
        Assert.Equal((Verdict.Ask, "b-class"), Row2(Guard.Check(reg, policy, call, In(ActSource.User))));
        Assert.Equal((Verdict.Refuse, "self-tool"), Row2(Guard.Check(reg, policy, call, In(ActSource.Self))));
    }

    private static (Verdict, string?) Row2(GuardResult r) => (r.Verdict, r.Reason);
}
