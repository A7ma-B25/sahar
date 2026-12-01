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

    [Theory]
    [InlineData(401)]
    [InlineData(403)]
    public async Task Health_KeyBad(int status)
    {
        var f = new FakeProvider(Json("{}", status));
        Assert.Equal("key-bad", await Client(f).HealthAsync(default));
    }

    [Fact]
    public async Task Health_MissingProfile()
    {
        var f = new FakeProvider(Json("{}", 404));
        Assert.Equal("missing-profile", await Client(f).HealthAsync(default));
    }

    [Fact]
    public async Task Health_Ok_BearerAndProfilePath()
    {
        var f = new FakeProvider(Json("{\"status\":\"ok\"}"));
        Assert.Equal("ok", await Client(f).HealthAsync(default));
        Assert.Equal("http://127.0.0.1:8642/p/sahar-research/v1/health", f.Seen[0].Url);
        Assert.Equal("Bearer KEY", f.Seen[0].Req.Headers.Authorization!.ToString());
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
        Assert.DoesNotContain("سر", evs[0].ArgsDigest);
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
}
