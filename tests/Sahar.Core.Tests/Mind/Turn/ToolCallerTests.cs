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
        public IReadOnlyList<ToolSpec> Announced { get; } = [new("mcp.f.read", "x", [], ActionClass.B, Source: ToolSource.Mcp, ServerId: "s1")];
        public Task<MindToolResult> RunAsync(ToolCall call, Action<string> progress, CancellationToken ct)
        {
            Runs++;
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
        return (runner.Caller(io, "t1", MindParts.ToolRegistry(tools), link: false, chatLearn: true, default), io, store, mind);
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
}
