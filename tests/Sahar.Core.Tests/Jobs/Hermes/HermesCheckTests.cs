using System.Net;
using Sahar.Core.Jobs;
using Sahar.Core.Jobs.Hermes;
using Sahar.Core.Tests.Mind.Online;

namespace Sahar.Core.Tests.Jobs.Hermes;

/// <summary>Final fix wave I2: the fixed check on demand («افحص هلق», and after a key is saved) — health, capabilities, toolsets
/// for one profile — against Hermes' documented shapes. One code comes back, never Hermes' text.</summary>
public sealed class HermesCheckTests
{
    private const string Health = """{"status": "ok"}""";
    private const string Caps = """
        {  "object": "hermes.api_server.capabilities",  "platform": "hermes-agent",  "model": "hermes-agent",  "auth": {"type": "bearer", "required": true},  "features": {    "chat_completions": true,    "responses_api": true,    "run_submission": true,    "run_status": true,    "run_events_sse": true,    "run_stop": true,    "reasoning_streaming": true  }}
        """;
    private const string Web = """{"name": "web", "label": "Web", "description": "...", "enabled": true, "configured": true, "tools": ["web_search", "web_extract"]}""";
    private const string TerminalOff = """{"name": "terminal", "label": "Terminal", "description": "...", "enabled": false, "configured": true, "tools": ["terminal"]}""";
    private const string TerminalOn = """{"name": "terminal", "label": "Terminal", "description": "...", "enabled": true, "configured": true, "tools": ["terminal"]}""";

    private static FakeProvider.Answer J(string body, int status = 200) => new((HttpStatusCode)status, body);
    private static Task<string> Check(params FakeProvider.Answer[] answers) =>
        HermesCheck.RunAsync(new HermesClient(new HttpClient(new FakeProvider(answers)), new Uri("http://127.0.0.1:8642"), "sahar-research", "KEY"), default);

    [Fact] public async Task AllGood_Ok() => Assert.Equal("ok", await Check(J(Health), J(Caps), J("[" + Web + "," + TerminalOff + "]")));
    [Fact] public async Task Down() => Assert.Equal("down", await Check(new FakeProvider.Answer(HttpStatusCode.ServiceUnavailable, "{}")));
    [Fact] public async Task WrongKey_KeyBad() => Assert.Equal("key-bad", await Check(J(Health), J("""{"error":"SECRET"}""", 401)));
    [Fact] public async Task NoProfile_MissingProfile() => Assert.Equal("missing-profile", await Check(J(Health), J("{}", 404)));
    [Fact] public async Task NoRunFeatures_NoRuns() => Assert.Equal("no-runs", await Check(J(Health), J("""{"features":{"chat_completions":true}}""")));
    [Fact] public async Task ExtraTool_ToolsExtra() => Assert.Equal("tools-extra", await Check(J(Health), J(Caps), J("[" + Web + "," + TerminalOn + "]")));
    [Fact] public async Task NoTool_ToolsEmpty() => Assert.Equal("tools-empty", await Check(J(Health), J(Caps), J("[" + TerminalOff + "]")));
    [Fact] public async Task Other_IsACodeNeverText() => Assert.Equal("http-500", await Check(J(Health), J(Caps), J("""{"error":"SECRET"}""", 500)));

    [Fact]
    public void Checks_OnePerProfile()
    {
        var c = new HermesChecks();
        Assert.Null(c.Get(JobBrain.Online));
        c.Set(JobBrain.Online, "ok");
        c.Set(JobBrain.Local, "down");
        c.Set(JobBrain.Online, "key-bad");
        Assert.Equal(("key-bad", "down"), (c.Get(JobBrain.Online), c.Get(JobBrain.Local)));
    }
}
