using System.Net;
using System.Security.Cryptography;
using System.Text;
using Sahar.Core.Jobs.Hermes;
using Sahar.Core.Tests.Mind.Online;

namespace Sahar.Core.Tests.Jobs.Hermes;

/// <summary>0.27 Task 14: the Hermes Runs client against a scripted fake handler (spec §3). No network.</summary>
public sealed class HermesClientTests
{
    private static readonly Uri Base = new("http://127.0.0.1:8642");
    private static HermesClient Client(FakeProvider f) => new(new HttpClient(f), Base, "sahar-research", "KEY");
    private static FakeProvider.Answer Json(string body, int status = 200, IReadOnlyDictionary<string, string>? h = null) => new((HttpStatusCode)status, body, h);

    [Fact]
    public async Task Health_Down()
    {
        var f = new FakeProvider(FakeProvider.Fail(HttpRequestError.ConnectionError));
        Assert.Equal("down", await Client(f).HealthAsync(default));
    }

    [Fact]
    public async Task Health_Timeout_Down()
    {
        var f = new FakeProvider(new FakeProvider.Answer(HttpStatusCode.OK, "{}", Delay: TimeSpan.FromSeconds(30)));
        using var http = new HttpClient(f) { Timeout = TimeSpan.FromMilliseconds(50) };
        Assert.Equal("down", await new HermesClient(http, Base, "sahar-research", "KEY").HealthAsync(default));
    }

    [Fact]
    public async Task Health_Ok_GatewayRoot_Bearer()
    {
        var f = new FakeProvider(Json("{\"status\":\"ok\"}"));
        Assert.Equal("ok", await Client(f).HealthAsync(default));
        Assert.Equal("http://127.0.0.1:8642/health", f.Seen[0].Url);
        Assert.Equal("Bearer KEY", f.Seen[0].Req.Headers.Authorization!.ToString());
    }

    [Fact]
    public async Task Health_Non2xx_Down()
    {
        Assert.Equal("down", await Client(new FakeProvider(Json("{}", 503))).HealthAsync(default));
    }

    [Theory]
    [InlineData(401, "key-bad")]
    [InlineData(403, "key-bad")]
    [InlineData(404, "missing-profile")]
    public async Task Tools_StatusMapsToCode(int status, string code)
    {
        var f = new FakeProvider(Json("{\"error\":\"SECRET-BODY\"}", status));
        var e = await Assert.ThrowsAsync<HermesException>(() => Client(f).ToolsAsync(default));
        Assert.Equal(code, e.Code);
        Assert.StartsWith("http://127.0.0.1:8642/p/sahar-research/v1/toolsets", f.Seen[0].Url);
    }

    [Fact]
    public async Task Runs_CapabilitiesFallsBackToRoot_On404()
    {
        var f = new FakeProvider(Json("{}", 404), Json("{\"features\":{\"runs\":true}}"));
        Assert.True(await Client(f).RunsSupportedAsync(default));
        Assert.Equal("http://127.0.0.1:8642/p/sahar-research/v1/capabilities", f.Seen[0].Url);
        Assert.Equal("http://127.0.0.1:8642/v1/capabilities", f.Seen[1].Url);
    }

    [Fact]
    public async Task Runs_CapabilitiesProfileScopedFirst_NoFallbackOn200()
    {
        var f = new FakeProvider(Json("{\"features\":{\"runs\":true}}"));
        Assert.True(await Client(f).RunsSupportedAsync(default));
        Assert.Single(f.Seen);
    }

    [Fact]
    public async Task Start_SendsIdempotencyKey()
    {
        var f = new FakeProvider(Json("{\"run_id\":\"run_1\",\"status\":\"started\"}", 202));
        var id = await Client(f).StartAsync("سؤال", "تعليمات", "s-1", "idem-123", default);
        Assert.Equal("run_1", id);
        Assert.Equal("http://127.0.0.1:8642/p/sahar-research/v1/runs", f.Seen[0].Url);
        Assert.Equal("idem-123", f.Seen[0].Req.Headers.GetValues("Idempotency-Key").Single());
        using var b = System.Text.Json.JsonDocument.Parse(f.Seen[0].Body);
        Assert.Equal("سؤال", b.RootElement.GetProperty("input").GetString());
        Assert.Equal("تعليمات", b.RootElement.GetProperty("instructions").GetString());
        Assert.Equal("s-1", b.RootElement.GetProperty("session_id").GetString());
    }

    [Fact]
    public async Task Start_Replay_SameRunId()
    {
        var replay = new Dictionary<string, string> { ["Idempotency-Replayed"] = "true" };
        var f = new FakeProvider(Json("{\"run_id\":\"run_1\"}", 202), Json("{\"run_id\":\"run_1\"}", 202, replay));
        var c = Client(f);
        Assert.Equal("run_1", await c.StartAsync("q", "i", null, "k", default));
        Assert.Equal("run_1", await c.StartAsync("q", "i", null, "k", default));
        Assert.Equal("k", f.Seen[1].Req.Headers.GetValues("Idempotency-Key").Single());
        Assert.False(System.Text.Json.JsonDocument.Parse(f.Seen[0].Body).RootElement.TryGetProperty("session_id", out _));
    }

    [Fact]
    public async Task Start_Conflict_Throws()
    {
        var f = new FakeProvider(Json("{\"error\":\"idempotency_key_conflict\"}", 409));
        await Assert.ThrowsAsync<HermesConflict>(() => Client(f).StartAsync("q", "i", null, "k", default));
    }

    [Fact]
    public async Task Events_SkipsKeepalive_DigestsArgs()
    {
        const string args = "{\"query\":\"سر المهمة\"}";
        var sse = ": keepalive\n\n" +
                  "data: {\"type\":\"tool.started\",\"tool\":\"web_search\",\"args\":" + args + "}\n\n" +
                  ": keepalive\n\n" +
                  "data: {\"type\":\"tool.completed\",\"name\":\"web_search\"}\n\n" +
                  "data: {\"type\":\"message.delta\",\"delta\":\"x\"}\n\n" +
                  "data: {\"type\":\"run.completed\"}\n\n";
        var f = new FakeProvider(Json(sse));
        var evs = new List<HermesEvent>();
        await foreach (var e in Client(f).EventsAsync("run_1", default)) evs.Add(e);
        Assert.Equal(["tool.started", "tool.completed", "message.delta", "run.completed"], evs.Select(e => e.Type));
        Assert.Equal("web_search", evs[0].Tool);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(args))), evs[0].ArgsDigest);
        Assert.Equal("web_search", evs[1].Tool);
        Assert.Null(evs[1].ArgsDigest);
        Assert.EndsWith("/runs/run_1/events", f.Seen[0].Url);
    }

    [Fact]
    public async Task Deny_SendsExactIdentity()
    {
        var f = new FakeProvider(Json("{}"));
        await Client(f).DenyAsync("run_1", new HermesControl("p-9", 3), default);
        Assert.EndsWith("/runs/run_1/approval", f.Seen[0].Url);
        Assert.Equal("{\"request_id\":\"p-9\",\"execution_generation\":3,\"choice\":\"deny\"}", f.Seen[0].Body);
    }

    [Fact]
    public async Task Stop_PostsToStop()
    {
        var f = new FakeProvider(Json("{}"));
        await Client(f).StopAsync("run_1", default);
        Assert.Equal(HttpMethod.Post, f.Seen[0].Req.Method);
        Assert.EndsWith("/runs/run_1/stop", f.Seen[0].Url);
    }

    [Fact]
    public async Task Status_ParsesRun_AndPendingControls()
    {
        var f = new FakeProvider(Json("{\"object\":\"hermes.run\",\"run_id\":\"run_1\",\"status\":\"running\",\"session_id\":\"s\",\"output\":null,\"pending_controls\":[{\"prompt_id\":\"p1\",\"execution_generation\":2}]}"));
        var r = await Client(f).StatusAsync("run_1", default);
        Assert.Equal("running", r.Status);
        Assert.Equal("s", r.SessionId);
        Assert.Null(r.Output);
        Assert.Equal(new HermesControl("p1", 2), Assert.Single(r.Pending));
    }

    [Fact]
    public async Task Status_429_ThrowsQuota()
    {
        var f = new FakeProvider(Json("{\"error\":\"SECRET-BODY\"}", 429));
        var e = await Assert.ThrowsAsync<HermesQuota>(() => Client(f).StatusAsync("run_1", default));
        Assert.DoesNotContain("SECRET", e.Message);
    }

    [Theory]
    [InlineData("HTTP 429 too many")]
    [InlineData("Rate limit exceeded")]
    public async Task Status_FailedWithRateError_ThrowsQuota(string error)
    {
        var f = new FakeProvider(Json("{\"status\":\"failed\",\"error\":\"" + error + "\"}"));
        await Assert.ThrowsAsync<HermesQuota>(() => Client(f).StatusAsync("run_1", default));
    }

    [Fact]
    public async Task Tools_FlattensToolsets()
    {
        var f = new FakeProvider(Json("{\"toolsets\":[{\"name\":\"web\",\"tools\":[\"web_search\",\"web_extract\"]},{\"name\":\"x\",\"tools\":[\"web_search\",\"terminal\"]}]}"));
        Assert.Equal(["web_search", "web_extract", "terminal"], await Client(f).ToolsAsync(default));
    }

    [Theory]
    [InlineData("{\"features\":{\"runs\":true}}", true)]
    [InlineData("{\"features\":[\"chat\",\"runs\"]}", true)]
    [InlineData("{\"features\":{\"runs\":false}}", false)]
    [InlineData("{\"features\":{\"chat\":true}}", false)]
    public async Task RunsSupported(string body, bool expected)
    {
        var f = new FakeProvider(Json(body));
        Assert.Equal(expected, await Client(f).RunsSupportedAsync(default));
    }

    [Theory]
    [InlineData("HTTP 429 too many")]
    [InlineData("Rate limit exceeded")]
    [InlineData("rate_limit")]
    [InlineData("Too Many Requests")]
    [InlineData("daily quota used")]
    public async Task Status_QuotaWording_ThrowsQuota(string error)
    {
        var f = new FakeProvider(Json("{\"status\":\"failed\",\"error\":\"" + error + "\"}"));
        await Assert.ThrowsAsync<HermesQuota>(() => Client(f).StatusAsync("run_1", default));
    }

    [Fact]
    public async Task Status_AccurateAnswerError_IsNotQuota()
    {
        var f = new FakeProvider(Json("{\"status\":\"failed\",\"error\":\"failed to generate an accurate answer\"}"));
        var r = await Client(f).StatusAsync("run_1", default);
        Assert.Equal("failed", r.Status);
    }

    [Fact]
    public async Task Run_ToString_HasNoHermesText()
    {
        var f = new FakeProvider(Json("{\"status\":\"failed\",\"output\":\"OUT-SECRET\",\"error\":\"ERR-SECRET\"}"));
        var s = (await Client(f).StatusAsync("run_1", default)).ToString();
        Assert.Contains("failed", s);
        Assert.DoesNotContain("SECRET", s);
    }

    [Fact]
    public void Event_ToString_TypeAndToolOnly()
    {
        var s = new HermesEvent("tool.started", "web_search", "abcdef").ToString();
        Assert.Contains("web_search", s);
        Assert.DoesNotContain("abcdef", s);
    }

    [Fact]
    public async Task Status_ControlWithoutGeneration_Skipped()
    {
        var f = new FakeProvider(Json("{\"status\":\"running\",\"pending_controls\":[{\"prompt_id\":\"a\"},{\"prompt_id\":\"b\",\"execution_generation\":1}]}"));
        Assert.Equal(new HermesControl("b", 1), Assert.Single((await Client(f).StatusAsync("r", default)).Pending));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("{}")]
    public async Task Start_BadBody_BadOutput(string body)
    {
        var f = new FakeProvider(Json(body, 202));
        var e = await Assert.ThrowsAsync<HermesException>(() => Client(f).StartAsync("q", "i", null, "k", default));
        Assert.Equal("bad-output", e.Code);
    }

    [Fact]
    public async Task Events_TypeFromEventLine()
    {
        var f = new FakeProvider(Json("event: tool.started\ndata: {\"tool\":\"web_search\",\"arguments\":{\"q\":1}}\n\nevent: run.completed\ndata: {}\n\n"));
        var evs = new List<HermesEvent>();
        await foreach (var e in Client(f).EventsAsync("r", default)) evs.Add(e);
        Assert.Equal(["tool.started", "run.completed"], evs.Select(e => e.Type));
        Assert.Equal("web_search", evs[0].Tool);
        Assert.NotNull(evs[0].ArgsDigest);
    }

    [Fact]
    public async Task Events_EndsAfterRunInterrupted()
    {
        var f = new FakeProvider(Json("data: {\"type\":\"run.interrupted\"}\n\ndata: {\"type\":\"message.delta\"}\n\n"));
        var evs = new List<HermesEvent>();
        await foreach (var e in Client(f).EventsAsync("r", default)) evs.Add(e);
        Assert.Equal("run.interrupted", Assert.Single(evs).Type);
    }
}
