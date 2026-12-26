using System.Text.Json;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Turn;
using static Sahar.Core.Tests.Mind.Turn.TurnRunnerTests;

namespace Sahar.Core.Tests.Mind.Turn;

/// <summary>2ج Task 2: one tool caller for both brains (moved out of <see cref="TurnRunner"/>, no behavior change).</summary>
public sealed class ToolCallerTests
{
    private sealed class FakeMindTools : IMindTools
    {
        public int Runs;
        public ToolCall? Last;
        public IReadOnlyList<ToolSpec> Announced { get; } = [new("mcp.f.read", "x", [], ActionClass.B, Source: ToolSource.Mcp, ServerId: "s1")];
        public Task<MindToolResult> RunAsync(ToolCall call, Action<string> progress, CancellationToken ct)
        {
            Runs++;
            Last = call;
            return Task.FromResult(new MindToolResult(true, "text", "قريت.", Text: "WORDS"));
        }
    }

    private static readonly JsonElement NoArgs = JsonDocument.Parse("{}").RootElement;

    private static (ToolCaller Caller, FakeIO IO, FakeStore Store, FakeMindTools Tools) Make(IReadOnlyList<ToolSpec> tools)
    {
        var io = new FakeIO();
        var store = new FakeStore();
        var mind = new FakeMindTools();
        var runner = new TurnRunner(new FakeLlm(), new FakePrompts(), store) { MindTools = mind };
        return (runner.Caller(io, "t1", MindParts.ToolRegistry(tools), link: false, chatLearn: true, default, online: false, ownTurn: true, chat: true), io, store, mind);
    }

    [Fact]
    public async Task EngineTool_SendsCallAndReturnsResult()
    {
        var timer = ToolCatalog.Core.Single(t => t.Name == "timer.start");
        var (caller, io, _, _) = Make([timer]);
        var o = await caller.Start(new ToolCall("timer.start", JsonDocument.Parse("{\"minutes\":5}").RootElement, "why"))!;
        var call = Assert.Single(io.Of("call"));
        Assert.Equal(("t1", 1, "timer.start", "{\"minutes\":5}", "why"), (call.Id, call.Call, call.Tool, call.Data, call.Why));
        Assert.True(o.Ok);
        Assert.Equal("تمام", o.Summary);
    }

    [Fact]
    public async Task CallNumbers_Grow()
    {
        var cancel = ToolCatalog.Core.Single(t => t.Name == "timer.cancel");
        var (caller, io, _, _) = Make([cancel]);
        await caller.Start(new ToolCall("timer.cancel", NoArgs))!;
        await caller.Start(new ToolCall("timer.cancel", NoArgs))!;
        Assert.Equal([1, 2], io.Of("call").Select(c => c.Call!.Value).ToArray());
    }

    [Fact]
    public async Task Refused_ReturnsRefusedAndNeverRunsMindTool()
    {
        var mcp = new ToolSpec("mcp.f.read", "x", [], ActionClass.B, Source: ToolSource.Mcp, ServerId: "s1");
        var (caller, io, _, mind) = Make([mcp]);
        io.Engine = c => new MindMsg { T = "answer", Id = c.Id, Call = c.Call, Yes = false };
        var o = await caller.Start(new ToolCall("mcp.f.read", NoArgs))!;
        Assert.False(o.Ok);
        Assert.Equal(ToolTemplates.AskedNo, o.Summary);
        Assert.Equal(0, mind.Runs);
        Assert.Empty(io.Of("tool-out"));
    }

    /// <summary>25/12: his yes to «ابعت سؤالك لباحث أونلاين؟» reaches the run; a yes that was not that one does not.</summary>
    [Theory]
    [InlineData("online", true)]
    [InlineData(null, false)]
    [InlineData("local", false)]
    public async Task OnlineLeave_ComesWithTheEnginesAnswerOnly(string? brain, bool leave)
    {
        var (caller, io, _, mind) = Make([ResearchTool.Spec with { AsksOnline = true }]);
        io.Engine = c => new MindMsg { T = "answer", Id = c.Id, Call = c.Call, Yes = true, Brain = brain };
        await caller.Start(new ToolCall(ResearchTool.Name, JsonDocument.Parse("{\"question\":\"x\"}").RootElement))!;
        Assert.Equal(leave, mind.Last!.OnlineOk);
    }

    [Fact]
    public async Task MindTool_OnYes_RunsHere_AndSendsToolOut()
    {
        var mcp = new ToolSpec("mcp.f.read", "x", [], ActionClass.B, Source: ToolSource.Mcp, ServerId: "s1");
        var (caller, io, _, mind) = Make([mcp]);
        io.Engine = c => new MindMsg { T = "answer", Id = c.Id, Call = c.Call, Yes = true };
        var o = await caller.Start(new ToolCall("mcp.f.read", NoArgs))!;
        Assert.Equal(1, mind.Runs);
        Assert.True(o.Ok);
        Assert.Equal("WORDS", o.Output);
        Assert.Single(io.Of("tool-out"));
    }

    [Fact]
    public async Task MindLocal_RunsWithoutEngine()
    {
        var remember = ToolCatalog.Core.Single(t => t.Name == "memory.remember");
        var (caller, io, store, _) = Make([remember]);
        var o = await caller.Start(new ToolCall("memory.remember", JsonDocument.Parse("{\"text\":\"بحب القهوة\",\"kind\":\"preference\"}").RootElement))!;
        Assert.True(o.Ok);
        Assert.Empty(io.Of("call"));
        Assert.Single(store.Proposed);
        Assert.Single(io.Of("propose"));
    }

    [Fact]
    public void UnknownOrInvalid_IsNull_NothingSent()
    {
        var timer = ToolCatalog.Core.Single(t => t.Name == "timer.start");
        var (caller, io, _, _) = Make([timer]);
        Assert.Null(caller.Start(new ToolCall("nope.tool", NoArgs)));
        Assert.Null(caller.Start(new ToolCall("timer.start", JsonDocument.Parse("{\"minutes\":9999}").RootElement)));
        Assert.Empty(io.Sent);
    }

    /// <summary>2د Task 8 fix I1: after dept.ask / dept.exam her line is the fixed one (how long, or that the exam started), never
    /// the model's own «خلص» from before anything ran (the 0.27 bug class).</summary>
    private sealed class DeptMindTools(string line) : IMindTools
    {
        public IReadOnlyList<ToolSpec> Announced { get; } = [DeptTools.For([Sahar.Core.Teams.StaffRegistry.Research])!, DeptTools.Exam, CoreTool.Spec];
        public Task<MindToolResult> RunAsync(ToolCall call, Action<string> progress, CancellationToken ct) =>
            Task.FromResult(new MindToolResult(true, "none", line));
    }

    [Theory]
    [InlineData(DeptTools.Name, "{\"dept\":\"البحث\",\"ask\":\"شو أحسن مايك؟\"}")]
    [InlineData(DeptTools.ExamName, "{\"dept\":\"البحث\"}")]
    [InlineData(CoreTool.Name, "{\"job\":\"قارني بين تلات كورسات\"}")]   // «القلب»: nothing is written before his yes on the card
    public async Task DeptTools_HerFixedLineIsTheFinal(string tool, string args)
    {
        var line = tool == DeptTools.Name ? ToolTemplates.DeptStarted(ToolTemplates.Span(40)) : ToolTemplates.ExamStarted;
        var llm = new FakeLlm();
        llm.Reply(Decision(actions: "[{\"tool\":\"" + tool + "\",\"args\":" + args + "}]", say: "خلص، كتبتلك التقرير"));
        var io = new FakeIO { Engine = c => new MindMsg { T = "answer", Id = c.Id, Call = c.Call, Yes = true } };
        var mind = new DeptMindTools(line);
        await new TurnRunner(llm, new FakePrompts(), new FakeStore()) { MindTools = mind }.RunAsync(
            new MindMsg { T = "turn", Id = "t1", Source = "chat", Text = "بدي تقرير", Situation = new Situation("15:10", "fri") },
            new MindMsg
            {
                T = "hello", Version = "1", Lang = "ar", Address = new MindAddress(Sahar.Core.Settings.Gender.Male, null), Tools = ToolCatalog.All,
                Caps = new MindCaps(true, true, Sahar.Core.Mind.Memory.MindVoice.Complementary),
            }, io, default);
        Assert.Single(io.Of("call"), c => c.Tool == tool);
        Assert.Equal(line, io.Final.Text);
    }
}
