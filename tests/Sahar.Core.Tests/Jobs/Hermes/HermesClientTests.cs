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

    /// <summary>Final fix wave: a named profile's key is rejected on the gateway's unprefixed routes (the docs), so there is no
    /// root fallback any more — a 404 on the profile's capabilities is that profile missing.</summary>
    [Fact]
    public async Task Runs_Capabilities404_IsMissingProfile_NoRootFallback()
    {
        var f = new FakeProvider(Json("{}", 404), Json("{\"features\":{\"runs\":true}}"));
        var e = await Assert.ThrowsAsync<HermesException>(() => Client(f).RunsSupportedAsync(default));
        Assert.Equal("missing-profile", e.Code);
        Assert.Equal("http://127.0.0.1:8642/p/sahar-research/v1/capabilities", Assert.Single(f.Seen).Url);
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

    [Fact]
    public async Task PendingWithoutPromptId_CountedUnreadable()
    {
        var f = new FakeProvider(Json("{\"status\":\"waiting_for_approval\",\"pending_controls\":[{\"execution_generation\":2}]}"));
        var run = await Client(f).StatusAsync("r", default);
        Assert.Empty(run.Pending);
        Assert.Equal(1, run.Unreadable);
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

    // ---- final fix wave (C1, C2, I1, M2): Hermes' documented shapes, verbatim from the API-server docs ----

    /// <summary>GET /v1/capabilities exactly as the docs show it: no «runs» key; the four run features are what count (C1).</summary>
    private const string DocsCapabilities = """
        {  "object": "hermes.api_server.capabilities",  "platform": "hermes-agent",  "model": "hermes-agent",  "auth": {"type": "bearer", "required": true},  "features": {    "chat_completions": true,    "responses_api": true,    "run_submission": true,    "run_status": true,    "run_events_sse": true,    "run_stop": true,    "reasoning_streaming": true  }}
        """;

    [Fact]
    public async Task RunsSupported_DocsCapabilities_True()
    {
        Assert.True(await Client(new FakeProvider(Json(DocsCapabilities))).RunsSupportedAsync(default));
    }

    [Theory]
    [InlineData("run_submission")]
    [InlineData("run_status")]
    [InlineData("run_events_sse")]
    [InlineData("run_stop")]
    public async Task RunsSupported_OneRunFeatureFalse_False(string feature)
    {
        var body = DocsCapabilities.Replace($"\"{feature}\": true", $"\"{feature}\": false", StringComparison.Ordinal);
        Assert.False(await Client(new FakeProvider(Json(body))).RunsSupportedAsync(default));
    }

    [Fact]
    public async Task RunsSupported_OneRunFeatureMissing_False()
    {
        var body = DocsCapabilities.Replace("\"run_stop\": true,", "", StringComparison.Ordinal);
        Assert.False(await Client(new FakeProvider(Json(body))).RunsSupportedAsync(default));
    }

    /// <summary>GET /v1/toolsets as the docs show it: a top-level array of {name, label, description, enabled, configured, tools}.
    /// A disabled set (here «terminal») is not the profile's: skipped before the invariant (I1).</summary>
    [Fact]
    public async Task Tools_DocsArray_SkipsDisabledSets()
    {
        const string body = """
            [{"name": "web", "label": "Web", "description": "Search and read the web", "enabled": true, "configured": true, "tools": ["web_search", "web_extract"]},
             {"name": "terminal", "label": "Terminal", "description": "Run commands", "enabled": false, "configured": true, "tools": ["terminal"]}]
            """;
        Assert.Equal(["web_search", "web_extract"], await Client(new FakeProvider(Json(body))).ToolsAsync(default));
    }

    [Fact]
    public async Task Tools_DocsArray_EnabledExtraSet_Counted()
    {
        const string body = """
            [{"name": "web", "label": "Web", "description": "", "enabled": true, "configured": true, "tools": ["web_search", "web_extract"]},
             {"name": "terminal", "label": "Terminal", "description": "", "enabled": true, "configured": true, "tools": ["terminal"]}]
            """;
        Assert.Equal(["web_search", "web_extract", "terminal"], await Client(new FakeProvider(Json(body))).ToolsAsync(default));
    }

    /// <summary>Real Hermes v0.23.5 (seen on his laptop): GET /v1/toolsets is an OpenAI-style list object, the sets under «data».
    /// Only «web» is enabled; the disabled ones (some with an empty tools list) are skipped before the invariant.</summary>
    [Fact]
    public async Task Tools_RealDataWrapper_SkipsDisabledSets()
    {
        const string body = """
            {"object":"list","platform":"api_server","data":[
             {"name":"web","label":"Web","description":"web_search, web_extract","enabled":true,"configured":true,"tools":["web_extract","web_search"]},
             {"name":"browser","label":"Browser","description":"browser_navigate","enabled":false,"configured":true,"tools":["browser_navigate","browser_click"]},
             {"name":"terminal","label":"Terminal","description":"terminal, process","enabled":false,"configured":true,"tools":["terminal","process"]},
             {"name":"memory","label":"Memory","description":"memory","enabled":false,"configured":true,"tools":["memory"]},
             {"name":"cronjob","label":"Cron","description":"","enabled":false,"configured":true,"tools":[]}]}
            """;
        var tools = await Client(new FakeProvider(Json(body))).ToolsAsync(default);
        Assert.Equal(["web_extract", "web_search"], tools);
        Assert.Null(Sahar.Core.Jobs.ToolsetInvariant.Problem(tools));
    }

    [Fact]
    public async Task Tools_WrapperShape_StillRead_AndDisabledSkipped()
    {
        const string body = """{"toolsets":[{"name":"web","enabled":true,"tools":["web_search"]},{"name":"x","enabled":false,"tools":["terminal"]}]}""";
        Assert.Equal(["web_search"], await Client(new FakeProvider(Json(body))).ToolsAsync(default));
    }

    /// <summary>C2: tool.started carries «tool» and «preview» (the docs); the preview is digested like args, never kept.</summary>
    [Fact]
    public async Task Events_DocsPreview_Digested()
    {
        var f = new FakeProvider(Json("event: tool.started\ndata: {\"type\":\"tool.started\",\"tool\":\"web_search\",\"preview\":\"سر المهمة\"}\n\n" +
                                      "event: tool.started\ndata: {\"type\":\"tool.started\",\"tool\":\"web_search\",\"preview\":\"something else\"}\n\n"));
        var evs = new List<HermesEvent>();
        await foreach (var e in Client(f).EventsAsync("r", default)) evs.Add(e);
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("\"سر المهمة\""))), evs[0].ArgsDigest);
        Assert.NotEqual(evs[0].ArgsDigest, evs[1].ArgsDigest);
        Assert.DoesNotContain("سر", evs[0].ToString());
    }

    /// <summary>C2 end to end: 5 starts with different previews never trip the loop breaker; 5 identical ones do.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, true)]
    public async Task Events_Previews_ThroughTheLoopBreaker(bool identical, bool trips)
    {
        var sse = string.Concat(Enumerable.Range(0, 5).Select(i =>
            "event: tool.started\ndata: {\"type\":\"tool.started\",\"tool\":\"web_search\",\"preview\":\"query " + (identical ? 0 : i) + "\"}\n\n"));
        var loop = new Sahar.Core.Jobs.LoopBreaker();
        var tripped = false;
        await foreach (var e in Client(new FakeProvider(Json(sse))).EventsAsync("r", default))
            tripped |= e.ArgsDigest is { } d && loop.Add(e.Tool ?? "", d);
        Assert.Equal(trips, tripped);
    }

    [Fact]
    public async Task Events_NoArgumentField_NoDigest()
    {
        var f = new FakeProvider(Json("event: tool.started\ndata: {\"type\":\"tool.started\",\"tool\":\"web_search\"}\n\n"));
        var evs = new List<HermesEvent>();
        await foreach (var e in Client(f).EventsAsync("r", default)) evs.Add(e);
        Assert.Null(Assert.Single(evs).ArgsDigest);
    }

    /// <summary>M2: a numeric field that is not a number (or not an int) is skipped — never an InvalidOperationException.</summary>
    [Theory]
    [InlineData("\"2\"")]
    [InlineData("null")]
    [InlineData("true")]
    [InlineData("{}")]
    [InlineData("2.5")]
    public async Task Status_GenerationNotANumber_SkippedNoThrow(string generation)
    {
        var f = new FakeProvider(Json("{\"status\":\"waiting_for_approval\",\"pending_controls\":[{\"prompt_id\":\"a\",\"execution_generation\":" + generation + "}]}"));
        var r = await Client(f).StatusAsync("r", default);
        Assert.Equal("waiting_for_approval", r.Status);
        Assert.Empty(r.Pending);
    }

    [Fact]
    public async Task Status_DocsCompletedRun_Parsed()
    {
        var f = new FakeProvider(Json("""
            {  "object": "hermes.run",  "run_id": "run_abc123",  "status": "completed",  "session_id": "space-session",  "model": "hermes-agent",  "output": "Done.",  "usage": {"input_tokens": 50, "output_tokens": 200, "total_tokens": 250, "cache_read_tokens": 40, "cache_write_tokens": 0},  "runtime": {"provider": "openai", "model": "gpt-5", "route_source": "global"}}
            """));
        var r = await Client(f).StatusAsync("run_abc123", default);
        Assert.Equal(("completed", "Done.", "space-session"), (r.Status, r.Output, r.SessionId));
        Assert.Empty(r.Pending);
    }

    // ---- final fix wave I5: «unknown» is non-terminal and blocks its session until resolve-unknown ----

    [Fact]
    public async Task Status_Unknown_CarriesAdmissionAndGeneration()
    {
        var f = new FakeProvider(Json("{\"object\":\"hermes.run\",\"run_id\":\"run_abc123\",\"status\":\"unknown\",\"session_id\":\"s\",\"admission_id\":\"adm_abc123\",\"execution_generation\":7}"));
        var r = await Client(f).StatusAsync("run_abc123", default);
        Assert.Equal(("unknown", "adm_abc123", 7), (r.Status, r.AdmissionId, r.Generation));
        Assert.DoesNotContain("adm_", r.ToString());
    }

    [Fact]
    public async Task Status_Unknown_GenerationNotAnInteger_Null()
    {
        var f = new FakeProvider(Json("{\"status\":\"unknown\",\"admission_id\":\"adm_1\",\"execution_generation\":\"7\"}"));
        var r = await Client(f).StatusAsync("r", default);
        Assert.Null(r.Generation);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task ResolvesUnknown_FromTheFeatures(bool advertised, bool expected)
    {
        var body = advertised ? DocsCapabilities.Replace("\"run_stop\": true,", "\"run_stop\": true,    \"run_unknown_resolution\": true,", StringComparison.Ordinal) : DocsCapabilities;
        Assert.Equal(expected, await Client(new FakeProvider(Json(body))).ResolvesUnknownAsync(default));
    }

    [Fact]
    public async Task ResolveUnknown_PostsExactlyTheTwoFields()
    {
        var f = new FakeProvider(Json("{\"outcome\":\"interrupted\",\"run_id\":\"run_abc123\"}"));
        await Client(f).ResolveUnknownAsync("run_abc123", "adm_abc123", 7, default);
        Assert.Equal(HttpMethod.Post, f.Seen[0].Req.Method);
        Assert.Equal("http://127.0.0.1:8642/p/sahar-research/v1/runs/run_abc123/resolve-unknown", f.Seen[0].Url);
        Assert.Equal("{\"admission_id\":\"adm_abc123\",\"execution_generation\":7}", f.Seen[0].Body);
    }

    [Fact]
    public async Task ResolveUnknown_Stale409_ThrowsACode()
    {
        var f = new FakeProvider(Json("{\"error\":{\"code\":\"stale_generation\",\"message\":\"SECRET\"}}", 409));
        var e = await Assert.ThrowsAsync<HermesException>(() => Client(f).ResolveUnknownAsync("r", "a", 1, default));
        Assert.Equal("http-409", e.Code);
    }
}
