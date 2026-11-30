using System.Text;
using System.Text.Json;
using Sahar.Core.Heart;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Heart;

/// <summary>0.22 «قلبها»: the settings page's mind-heart requests — from her when she runs, from heart.json when not.</summary>
public sealed class HeartBridgeTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sahar-heartbridge-" + Guid.NewGuid().ToString("N"));
    private static readonly DateTimeOffset Now = new(2026, 11, 30, 10, 0, 0, TimeSpan.FromHours(3));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private sealed class Engine(Func<string, Dictionary<string, string>?, IReadOnlyDictionary<string, string>?> answer) : IEngineLink
    {
        public readonly List<(string Name, Dictionary<string, string>? Args)> Calls = [];
        public bool Running => true;
        public Task<bool> ReloadAsync(bool askHello = false) => Task.FromResult(true);
        public Task<(bool Ok, string? Reason)> TryShortcutAsync(string value) => Task.FromResult((true, (string?)null));
        public Task<CityResult> FindCityAsync(string text) => Task.FromResult(new CityResult(null, null));
        public Task<bool> ClearClipboardAsync() => Task.FromResult(true);
        public Task<EraseOutcome?> EraseAllAsync() => Task.FromResult<EraseOutcome?>(null);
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

    private string Settings => Path.Combine(_dir, "settings.json");
    private string HeartFile => Path.Combine(_dir, HeartStore.FileName);

    private async Task<JsonElement> Ask(IEngineLink engine, string json)
    {
        Directory.CreateDirectory(_dir);
        var bridge = new SettingsBridge(Settings, engine, new NoLocator(), () => Now, _dir);
        return JsonDocument.Parse(await bridge.HandleAsync(json)).RootElement.Clone();
    }

    [Fact]
    public async Task Heart_FromHer_WhenRunning()
    {
        var h = new HeartEngine(Appraisal.Default, Now);
        h.Post("celebrate", Now);
        var b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(HeartReport.Json(h)));
        var engine = new Engine((n, _) => n == "mind-heart" ? new Dictionary<string, string> { ["json64"] = b64 } : null);
        var r = await Ask(engine, """{"id":1,"type":"mind-heart"}""");
        Assert.True(r.GetProperty("ok").GetBoolean());
        Assert.True(r.GetProperty("engine").GetBoolean());
        Assert.Equal("joy", r.GetProperty("heart").GetProperty("dominant").GetString());
        Assert.Equal("celebrate", r.GetProperty("heart").GetProperty("reasons")[0].GetProperty("event").GetString());
    }

    [Fact]
    public async Task Heart_FromHerFile_WhenOff_AndCalmAndSensitivityWriteIt()
    {
        Directory.CreateDirectory(_dir);
        var h = new HeartEngine(Appraisal.Default, Now);
        for (int i = 0; i < 4; i++) h.Post("shaken", Now);
        HeartStore.Save(HeartFile, h, Now);
        var off = new Engine((_, _) => null);
        var r = await Ask(off, """{"id":2,"type":"mind-heart"}""");
        Assert.False(r.GetProperty("engine").GetBoolean());
        Assert.Equal("shaken", r.GetProperty("heart").GetProperty("reasons")[0].GetProperty("event").GetString());

        Assert.True((await Ask(off, """{"id":3,"type":"mind-heart-sensitivity","family":"heat","value":0}""")).GetProperty("ok").GetBoolean());
        Assert.Equal(0, HeartStore.Load(HeartFile, Now).Sensitivity(FeelingFamily.Heat));
        Assert.True((await Ask(off, """{"id":4,"type":"mind-heart-calm"}""")).GetProperty("ok").GetBoolean());
        var calm = HeartStore.Load(HeartFile, Now);
        Assert.Equal(0f, calm.State[Feeling.Frustration]);
        Assert.Equal("calm", calm.Reasons[^1].Event);
    }

    [Theory]
    [InlineData("""{"id":5,"type":"mind-heart-sensitivity","family":"heat","value":3}""")]
    [InlineData("""{"id":5,"type":"mind-heart-sensitivity","family":"love","value":1}""")]
    [InlineData("""{"id":5,"type":"mind-heart-sensitivity","family":"warm","value":"1"}""")]
    [InlineData("""{"id":5,"type":"mind-heart-sensitivity"}""")]
    public async Task Sensitivity_BadRequests_AreRefused_NothingSent(string json)
    {
        var engine = new Engine((_, _) => new Dictionary<string, string> { ["ok"] = "true" });
        var r = await Ask(engine, json);
        Assert.False(r.GetProperty("ok").GetBoolean());
        Assert.Empty(engine.Calls);
    }

    [Fact]
    public async Task Sensitivity_GoesToHer_WhenRunning()
    {
        var engine = new Engine((_, _) => new Dictionary<string, string> { ["ok"] = "true" });
        var r = await Ask(engine, """{"id":6,"type":"mind-heart-sensitivity","family":"hurt","value":2}""");
        Assert.True(r.GetProperty("ok").GetBoolean());
        var call = Assert.Single(engine.Calls);
        Assert.Equal("mind-heart-sensitivity", call.Name);
        Assert.Equal("hurt", call.Args!["family"]);
        Assert.Equal("2", call.Args["value"]);
        Assert.False(File.Exists(HeartFile));   // her running engine owns the file
    }

    [Fact]
    public void HeartPage_IsShown_AfterPersona_AndClaudeMayOpenIt()
    {
        var pages = SettingsBridge.Pages.ToList();
        Assert.Equal(pages.IndexOf("persona") + 1, pages.IndexOf("heart"));
        Assert.True(Sahar.Core.Link.LinkPages.IsAllowed("heart"));   // numbers and event names only: nothing of his
    }
}
