using System.Text;
using System.Text.Json;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Settings;

/// <summary>«المقر», the live island: the page's <c>hq</c> request — her engine's answer with a number, «same» while nothing changed, and all
/// at rest while she is off.</summary>
public sealed class HqBridgeTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-hq-bridge-").FullName;
    private readonly Engine _engine = new();
    private readonly List<string> _logs = [];
    private readonly SettingsBridge _bridge;

    public HqBridgeTests() =>
        _bridge = new SettingsBridge(Path.Combine(_dir, "settings.json"), _engine, new NoLocator(), () => DateTimeOffset.UnixEpoch, _dir) { Log = _logs.Add };

    public void Dispose() => Directory.Delete(_dir, true);

    private async Task<JsonElement> Ask(string? since = null) =>
        JsonDocument.Parse(await _bridge.HandleAsync($$"""{"id":1,"type":"hq"{{(since is null ? "" : ",\"since\":" + since)}}}""")).RootElement.Clone();

    private static long Rev(JsonElement r) => r.GetProperty("rev").GetInt64();

    private static string[] Keys(JsonElement e) => [.. e.EnumerateObject().Select(p => p.Name)];

    [Fact]
    public async Task TheAnswer_IsHers_WithItsNumber()
    {
        var r = await Ask();
        Assert.Equal(["id", "type", "ok", "rev", "mind", "dept", "staff", "run", "approvals"], Keys(r));
        Assert.True(r.GetProperty("ok").GetBoolean());
        Assert.Equal("سؤالي", r.GetProperty("run").GetProperty("q").GetString());
        Assert.Equal(2, r.GetProperty("approvals").GetInt32());
        var (name, args) = Assert.Single(_engine.Calls);   // her engine's memory is asked, nothing else: nothing wakes her Mind
        Assert.Equal("hq", name);
        Assert.Null(args);
        Assert.Empty(_logs);
    }

    [Fact]
    public async Task Since_NothingChanged_IsSameAlone_AndAChangeIsWhole()
    {
        var first = Rev(await Ask());
        var same = await Ask($"{first}");
        Assert.Equal(["id", "type", "ok", "rev", "same"], Keys(same));
        Assert.True(same.GetProperty("same").GetBoolean());
        Assert.Equal(first, Rev(same));

        _engine.Body = _engine.Body.Replace("working", "composing", StringComparison.Ordinal);
        var next = await Ask($"{first}");
        Assert.Equal("composing", next.GetProperty("run").GetProperty("state").GetString());
        Assert.True(Rev(next) > first);
        Assert.True((await Ask($"{Rev(next)}")).GetProperty("same").GetBoolean());
    }

    /// <summary>A page just opened has nothing yet: whatever it says it had, it gets the whole answer.</summary>
    [Theory]
    [InlineData(null)] [InlineData("0")] [InlineData("-1")] [InlineData("null")] [InlineData("\"1\"")] [InlineData("1.5")] [InlineData("99")] [InlineData("{}")]
    public async Task Since_NotTheLastNumber_IsTheWholeAnswer(string? since)
    {
        await Ask();
        var r = await Ask(since);
        Assert.False(r.TryGetProperty("same", out _));
        Assert.Equal(7, r.GetProperty("staff").GetArrayLength());
    }

    [Fact]
    public async Task SheIsOff_AllSevenRest_ThenSheIsBack()
    {
        var on = Rev(await Ask());
        _engine.Running = false;
        var off = await Ask($"{on}");
        Assert.True(off.GetProperty("ok").GetBoolean());
        Assert.False(off.GetProperty("mind").GetBoolean());
        Assert.Equal(["rest"], off.GetProperty("staff").EnumerateArray().Select(s => s.GetProperty("state").GetString()).Distinct());
        Assert.Equal(7, off.GetProperty("staff").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, off.GetProperty("run").ValueKind);
        Assert.Equal(0, off.GetProperty("approvals").GetInt32());
        Assert.True((await Ask($"{Rev(off)}")).GetProperty("same").GetBoolean());
        _engine.Running = true;
        Assert.True((await Ask($"{Rev(off)}")).GetProperty("mind").GetBoolean());
    }

    /// <summary>She is there but did not answer this once: the page keeps what it shows (never «everybody rests» for a moment).</summary>
    [Fact]
    public async Task SheDidNotAnswerInTime_IsAnError_NotRest()
    {
        var rev = Rev(await Ask());
        _engine.Answers = false;
        var r = await Ask($"{rev}");
        Assert.False(r.GetProperty("ok").GetBoolean());
        Assert.Equal(["id", "type", "ok", "error"], Keys(r));
        _engine.Answers = true;
        Assert.True((await Ask($"{rev}")).GetProperty("same").GetBoolean());
    }

    /// <summary>The page shows his question: private before it exists, so adding it to the pages can never open it to Claude's door.</summary>
    [Fact]
    public void ThePage_IsPrivateToClaudesDoor() => Assert.Contains("hq", Sahar.Core.Link.LinkPages.Private);

    private sealed class Engine : IEngineLink
    {
        public bool Running { get; set; } = true;
        public bool Answers = true;
        public string Body = """{"mind":true,"dept":"البحث","staff":[""" + string.Join(',', Enumerable.Range(1, 7).Select(i => $$"""{"id":{{i}},"state":"wait"}"""))
            + """],"run":{"id":"r1","q":"سؤالي","state":"working","report":false},"approvals":2}""";
        public readonly List<(string Name, Dictionary<string, string>? Args)> Calls = [];
        public Task<bool> ReloadAsync(bool askHello = false) => Task.FromResult(true);
        public Task<(bool Ok, string? Reason)> TryShortcutAsync(string value) => Task.FromResult((true, (string?)null));
        public Task<CityResult> FindCityAsync(string text) => Task.FromResult(new CityResult(null, null));
        public Task<bool> ClearClipboardAsync() => Task.FromResult(true);
        public Task<EraseOutcome?> EraseAllAsync() => Task.FromResult<EraseOutcome?>(new EraseOutcome([], true));
        public Task<IReadOnlyDictionary<string, string>?> CommandAsync(string name, Dictionary<string, string>? args)
        {
            if (!Running || !Answers) return Task.FromResult<IReadOnlyDictionary<string, string>?>(null);
            Calls.Add((name, args));
            return Task.FromResult<IReadOnlyDictionary<string, string>?>(new Dictionary<string, string> { ["json64"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(Body)) });
        }
    }

    private sealed class NoLocator : ILocator
    {
        public Task<(double Lat, double Lon)?> LocateAsync() => Task.FromResult<(double Lat, double Lon)?>(null);
    }
}
