using System.Text;
using System.Text.Json;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Settings;

/// <summary>0.24 «عيوني»: the settings page's mind-eyes (her eyes' facts, numbers and codes) and mind-eyes-pause.</summary>
public sealed class EyesBridgeTests
{
    private sealed class Engine(Func<string, Dictionary<string, string>?, IReadOnlyDictionary<string, string>?> answer) : IEngineLink
    {
        public readonly List<(string, Dictionary<string, string>?)> Calls = [];
        public bool Running => true;
        public Task<bool> ReloadAsync(bool askHello = false) => Task.FromResult(true);
        public Task<(bool Ok, string? Reason)> TryShortcutAsync(string value) => Task.FromResult((true, (string?)null));
        public Task<CityResult> FindCityAsync(string text) => Task.FromResult(new CityResult(null, null));
        public Task<bool> ClearClipboardAsync() => Task.FromResult(true);
        public Task<EraseOutcome?> EraseAllAsync() => Task.FromResult<EraseOutcome?>(new EraseOutcome([], true));
        public Task<IReadOnlyDictionary<string, string>?> CommandAsync(string name, Dictionary<string, string>? args)
        {
            Calls.Add((name, args));
            return Task.FromResult(answer(name, args));
        }
    }

    private sealed class NoLocator : ILocator
    {
        public Task<(double Lat, double Lon)?> LocateAsync() => Task.FromResult<(double, double)?>(null);
    }

    private static async Task<JsonElement> Ask(IEngineLink engine, string json)
    {
        var bridge = new SettingsBridge(Path.Combine(Path.GetTempPath(), "sahar-none-" + Guid.NewGuid().ToString("n") + ".json"), engine,
            new NoLocator(), () => DateTimeOffset.UnixEpoch, Path.GetTempPath());
        return JsonDocument.Parse(await bridge.HandleAsync(json)).RootElement.Clone();
    }

    private const string Status = """{"on":true,"ready":true,"fits":true,"bytes":990372672,"done":990372672,"state":"done","glances":3,"same":1,"deep":0,"online":0,"lastMs":1200,"lastKind":"code","onlineReady":false}""";

    [Fact]
    public async Task Status_CarriesHerEyesFacts_AndThePause()
    {
        var engine = new Engine((n, _) => n == "eyes-status"
            ? new Dictionary<string, string> { ["json64"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(Status)), ["paused"] = "true", ["pausedUntil"] = "1764500000000" } : null);
        var r = await Ask(engine, """{"id":1,"type":"mind-eyes"}""");
        Assert.True(r.GetProperty("ok").GetBoolean());
        Assert.True(r.GetProperty("engine").GetBoolean());
        Assert.True(r.GetProperty("paused").GetBoolean());
        Assert.Equal(1764500000000, r.GetProperty("pausedUntil").GetInt64());
        Assert.Equal(3, r.GetProperty("eyes").GetProperty("glances").GetInt32());
    }

    [Fact]
    public async Task Status_WithoutHer_SaysSo()
    {
        var r = await Ask(new Engine((_, _) => null), """{"id":1,"type":"mind-eyes"}""");
        Assert.False(r.GetProperty("engine").GetBoolean());
        Assert.Equal(JsonValueKind.Null, r.GetProperty("eyes").ValueKind);
    }

    [Theory]
    [InlineData(60, true)]
    [InlineData(1440, true)]
    [InlineData(0, true)]
    [InlineData(5, false)]
    public async Task Pause_AnHour_UntilTomorrow_OrBack(int minutes, bool ok)
    {
        var engine = new Engine((n, _) => n == "eyes-pause" ? new Dictionary<string, string> { ["paused"] = minutes > 0 ? "true" : "false" } : null);
        var r = await Ask(engine, $$"""{"id":1,"type":"mind-eyes-pause","minutes":{{minutes}}}""");
        Assert.Equal(ok, r.GetProperty("ok").GetBoolean());
        if (ok) Assert.Equal(("eyes-pause", minutes.ToString()), (engine.Calls[0].Item1, engine.Calls[0].Item2!["minutes"]));
        else Assert.Empty(engine.Calls);
    }
}
