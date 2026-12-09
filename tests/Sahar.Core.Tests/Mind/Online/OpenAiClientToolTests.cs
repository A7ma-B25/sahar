using System.Text.Json;
using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Tests.Mind.Online;

/// <summary>2ج Task 1 (spec §5.1): her tools on the wire, OpenAI's <c>tools</c> / <c>tool_calls</c>.</summary>
public sealed class OpenAiClientToolTests
{
    private static ToolSpec Spec(string name) => ToolCatalog.Core.Single(t => t.Name == name);
    private static JsonElement Body(FakeProvider f, int i = 0) => JsonDocument.Parse(f.Seen[i].Body).RootElement;

    [Fact]
    public async Task Body_WithTools_WritesFunctions()
    {
        var f = new FakeProvider(FakeProvider.Ok("x"));
        var req = new LlmRequest([new ChatMessage("user", "ذكّريني")], null, Sampling.Online, Tools: [Spec("timer.start"), Spec("reminder.set")]);
        await new OpenAiClient(f, ProviderProfiles.Groq(), "k").CompleteAsync(req, null, default);
        var tools = Body(f).GetProperty("tools");
        Assert.Equal(2, tools.GetArrayLength());
        var fn = tools[0].GetProperty("function");
        Assert.Equal("function", tools[0].GetProperty("type").GetString());
        Assert.Equal("timer__start", fn.GetProperty("name").GetString());   // providers take [A-Za-z0-9_-] only
        Assert.Equal(Spec("timer.start").DescriptionAr, fn.GetProperty("description").GetString());
        var minutes = fn.GetProperty("parameters").GetProperty("properties").GetProperty("minutes");
        Assert.Equal("integer", minutes.GetProperty("type").GetString());
        Assert.Equal(600, minutes.GetProperty("maximum").GetInt32());
        var rem = tools[1].GetProperty("function").GetProperty("parameters");
        Assert.Equal(["text"], rem.GetProperty("required").EnumerateArray().Select(e => e.GetString()!).ToArray());
        Assert.Equal(80, rem.GetProperty("properties").GetProperty("text").GetProperty("maxLength").GetInt32());
        Assert.Equal("string", rem.GetProperty("properties").GetProperty("at").GetProperty("type").GetString());
    }

    [Fact]
    public async Task ToolCallDeltas_AreJoined()
    {
        const string sse =
            "data: {\"choices\":[{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"c1\",\"type\":\"function\",\"function\":{\"name\":\"timer.start\",\"arguments\":\"{\\\"min\"}}]}}]}\n\n" +
            "data: {\"choices\":[{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"function\":{\"arguments\":\"utes\\\":5}\"}}]}}]}\n\n" +
            "data: {\"choices\":[{\"index\":0,\"delta\":{},\"finish_reason\":\"tool_calls\"}]}\n\n" +
            "data: [DONE]\n\n";
        var f = new FakeProvider(FakeProvider.Raw(sse));
        var chunks = new List<string>();
        var r = await new OpenAiClient(f, ProviderProfiles.Groq(), "k").CompleteAsync(
            new LlmRequest([new ChatMessage("user", "x")], Tools: [Spec("timer.start")]), chunks.Add, default);
        Assert.Equal("", r.Text);
        Assert.Empty(chunks);
        var c = Assert.Single(r.ToolCalls);
        Assert.Equal(new LlmToolCall("c1", "timer.start", "{\"minutes\":5}"), c);
    }

    [Fact]
    public async Task TwoToolCalls_KeepTheirOrder()
    {
        const string sse =
            "data: {\"choices\":[{\"index\":0,\"delta\":{\"tool_calls\":[{\"index\":0,\"id\":\"a\",\"function\":{\"name\":\"timer.start\",\"arguments\":\"{}\"}},{\"index\":1,\"id\":\"b\",\"function\":{\"name\":\"timer.cancel\",\"arguments\":\"\"}}]}}]}\n\n" +
            "data: [DONE]\n\n";
        var f = new FakeProvider(FakeProvider.Raw(sse));
        var r = await new OpenAiClient(f, ProviderProfiles.Groq(), "k").CompleteAsync(new LlmRequest([new ChatMessage("user", "x")]), null, default);
        Assert.Equal(["a", "b"], r.ToolCalls.Select(t => t.Id).ToArray());
        Assert.Equal("{}", r.ToolCalls[1].ArgsJson);   // empty arguments read as an empty object
    }

    [Fact]
    public async Task ToolMessages_AreWritten()
    {
        var f = new FakeProvider(FakeProvider.Ok("تمام"));
        var msgs = new List<ChatMessage>
        {
            new("user", "x"),
            new("assistant", "") { ToolCalls = [new LlmToolCall("c1", "timer.start", "{\"minutes\":5}")] },
            new("tool", "<tool_output>ok</tool_output>") { ToolCallId = "c1" },
        };
        await new OpenAiClient(f, ProviderProfiles.Groq(), "k").CompleteAsync(new LlmRequest(msgs), null, default);
        var m = Body(f).GetProperty("messages");
        var call = m[1].GetProperty("tool_calls")[0];
        Assert.Equal("c1", call.GetProperty("id").GetString());
        Assert.Equal("function", call.GetProperty("type").GetString());
        Assert.Equal("timer.start", call.GetProperty("function").GetProperty("name").GetString());
        Assert.Equal("{\"minutes\":5}", call.GetProperty("function").GetProperty("arguments").GetString());
        Assert.Equal("tool", m[2].GetProperty("role").GetString());
        Assert.Equal("c1", m[2].GetProperty("tool_call_id").GetString());
        Assert.False(m[0].TryGetProperty("tool_calls", out _));
        Assert.False(m[0].TryGetProperty("tool_call_id", out _));
    }

    [Fact]
    public async Task NoTools_BodyUnchanged()
    {
        var a = new FakeProvider(FakeProvider.Ok("x"));
        var b = new FakeProvider(FakeProvider.Ok("x"));
        var msgs = new[] { new ChatMessage("system", "s"), new ChatMessage("user", "مرحبا") };
        await new OpenAiClient(a, ProviderProfiles.Groq(), "k").CompleteAsync(new LlmRequest(msgs, null, Sampling.Online), null, default);
        await new OpenAiClient(b, ProviderProfiles.Groq(), "k").CompleteAsync(new LlmRequest(msgs, null, Sampling.Online, Tools: []), null, default);
        Assert.False(Body(a).TryGetProperty("tools", out _));
        Assert.Equal(a.Seen[0].Body, b.Seen[0].Body);   // an empty list sends no tools either
    }

    [Fact]
    public void WireNames_AreProviderSafe_AndUnique()
    {
        var all = ToolCatalog.All.Select(t => t.Name).Append("mcp.files.read_file").Append("dept.ask").ToList();
        var wire = all.Select(ToolSchema.Wire).ToList();
        Assert.All(wire, w => Assert.Matches("^[A-Za-z0-9_-]{1,64}$", w));
        Assert.Equal(wire.Count, wire.Distinct().Count());
        Assert.Equal("mcp__files__read_file", ToolSchema.Wire("mcp.files.read_file"));
    }
}
