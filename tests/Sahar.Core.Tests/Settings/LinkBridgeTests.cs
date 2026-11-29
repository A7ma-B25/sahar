using System.Text.Json;
using Sahar.Core.Link;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Settings;

/// <summary>0.21 «باب Claude» page: the level is its own message (try gets 2 hours), and the status carries the JSON for
/// Claude's settings with the real path beside the engine.</summary>
public sealed class LinkBridgeTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-lb-").FullName;
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);
    private bool _connected;
    private int _reloads;
    private bool _reloadFails;
    private readonly List<string> _pages = [];

    public void Dispose() => Directory.Delete(_dir, true);

    private SettingsBridge Bridge(string? engine = null) =>
        new(Path.Combine(_dir, "settings.json"), new Engine(this), new NoLocator(), () => Now, _dir) { EnginePath = engine };

    private async Task<JsonElement> Ask(string json, string? engine = null) => JsonDocument.Parse(await Bridge(engine).HandleAsync(json)).RootElement.Clone();

    [Fact]
    public async Task Level_Try_GetsTwoHours_AndReloads()
    {
        var r = await Ask("""{"id":1,"type":"link-level","level":"try"}""");
        Assert.True(r.GetProperty("ok").GetBoolean());
        var s = SettingsStore.Load(Path.Combine(_dir, "settings.json"));
        Assert.Equal((LinkLevel.Try, (DateTimeOffset?)Now.AddHours(2)), (s.LinkLevel, s.LinkTryUntil));
        Assert.Equal("Try", r.GetProperty("value").GetProperty("linkLevel").GetString());
        Assert.Equal(1, _reloads);
        await Ask("""{"id":2,"type":"link-level","level":"off"}""");
        s = SettingsStore.Load(Path.Combine(_dir, "settings.json"));
        Assert.Equal((LinkLevel.Off, (DateTimeOffset?)null), (s.LinkLevel, s.LinkTryUntil));
    }

    [Fact]
    public async Task Level_NotTakenByHer_PageIsTold()   // 0.21 review I8
    {
        _reloadFails = true;
        var r = await Ask("""{"id":1,"type":"link-level","level":"off"}""");
        Assert.True(r.GetProperty("ok").GetBoolean());   // saved on disk (her gate reads it too)
        Assert.False(r.GetProperty("applied").GetBoolean());
        _reloadFails = false;
        Assert.True((await Ask("""{"id":2,"type":"link-level","level":"see"}""")).GetProperty("applied").GetBoolean());
    }

    [Fact]
    public async Task PageShown_DashFirst_ThenThePage_NoStalePage()   // 0.21 review I5
    {
        var b = Bridge();
        await b.HandleAsync("""{"id":1,"type":"page-shown","page":"claude"}""");
        Assert.Equal("claude", b.Shown);
        await b.HandleAsync("""{"id":2,"type":"page-shown","page":"-"}""");
        Assert.Null(b.Shown);
        Assert.Equal(["claude"], _pages);   // «-» never waits on her
        var bad = JsonDocument.Parse(await b.HandleAsync("""{"id":3,"type":"page-shown","page":"../you"}""")).RootElement;
        Assert.False(bad.GetProperty("ok").GetBoolean());
        Assert.Null(b.Shown);   // a refused report never leaves the last allowed page
    }

    [Fact]
    public async Task Level_Junk_Refused()
    {
        var r = await Ask("""{"id":1,"type":"link-level","level":"Try2"}""");
        Assert.False(r.GetProperty("ok").GetBoolean());
        Assert.Equal(0, _reloads);
        var set = await Ask("""{"id":2,"type":"set","key":"linkLevel","value":"Try"}""");   // never through the generic edit
        Assert.False(set.GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task Status_CarriesConnectedAndTheConfigWithTheRealPath()
    {
        var engine = Path.Combine(_dir, "Sahar.Engine.exe");
        File.WriteAllText(Path.Combine(_dir, "Sahar.Link.exe"), "x");
        _connected = true;
        var r = await Ask("""{"id":1,"type":"link-status"}""", engine);
        Assert.True(r.GetProperty("connected").GetBoolean());
        using var cfg = JsonDocument.Parse(r.GetProperty("config").GetString()!);
        Assert.Equal(Path.Combine(_dir, "Sahar.Link.exe"), cfg.RootElement.GetProperty("mcpServers").GetProperty("sahar").GetProperty("command").GetString());
        File.Delete(Path.Combine(_dir, "Sahar.Link.exe"));
        var none = await Ask("""{"id":2,"type":"link-status"}""", engine);
        Assert.False(none.TryGetProperty("config", out _));   // no Sahar.Link.exe beside her: no copy button
    }

    // ---- 0.21.1: the Claude extension (Sahar.mcpb beside her) ----

    private readonly List<(string Verb, string Path)> _shell = [];

    private SettingsBridge Shell(string engine) => new(Path.Combine(_dir, "settings.json"), new Engine(this), new NoLocator(), () => Now, _dir)
    {
        EnginePath = engine,
        OpenFile = p => { _shell.Add(("open", p)); return true; },
        ShowFile = p => { _shell.Add(("show", p)); return true; },
    };

    [Fact]
    public async Task Mcpb_Status_SaysWhetherTheExtensionIsBesideHer()
    {
        var engine = Path.Combine(_dir, "Sahar.Engine.exe");
        Assert.False((await Ask("""{"id":1,"type":"link-status"}""", engine)).GetProperty("mcpb").GetBoolean());
        File.WriteAllText(Path.Combine(_dir, "Sahar.mcpb"), "x");
        Assert.True((await Ask("""{"id":2,"type":"link-status"}""", engine)).GetProperty("mcpb").GetBoolean());
    }

    [Fact]
    public async Task Mcpb_OpenAndShow_TheInstalledFileOnly_NeverWritesClaudesFiles()
    {
        var engine = Path.Combine(_dir, "Sahar.Engine.exe");
        var mcpb = Path.Combine(_dir, "Sahar.mcpb");
        File.WriteAllText(mcpb, "x");
        var b = Shell(engine);
        var before = Directory.GetFiles(_dir).Order().ToList();
        var open = JsonDocument.Parse(await b.HandleAsync("""{"id":1,"type":"link-mcpb","action":"open","path":"C:\\evil.exe"}""")).RootElement;
        Assert.True(open.GetProperty("ok").GetBoolean());
        var show = JsonDocument.Parse(await b.HandleAsync("""{"id":2,"type":"link-mcpb","action":"show"}""")).RootElement;
        Assert.True(show.GetProperty("ok").GetBoolean());
        Assert.Equal([("open", mcpb), ("show", mcpb)], _shell);   // the page names no path: only hers is opened
        var junk = JsonDocument.Parse(await b.HandleAsync("""{"id":3,"type":"link-mcpb","action":"run"}""")).RootElement;
        Assert.False(junk.GetProperty("ok").GetBoolean());
        Assert.Equal(before, Directory.GetFiles(_dir).Order().ToList());   // nothing written (Claude's config least of all)
    }

    [Fact]
    public async Task Mcpb_Missing_IsRefused_NothingOpened()
    {
        var b = Shell(Path.Combine(_dir, "Sahar.Engine.exe"));
        var r = JsonDocument.Parse(await b.HandleAsync("""{"id":1,"type":"link-mcpb","action":"open"}""")).RootElement;
        Assert.False(r.GetProperty("ok").GetBoolean());
        Assert.Empty(_shell);
    }

    private sealed class Engine(LinkBridgeTests t) : IEngineLink
    {
        public bool Running => true;
        public Task<bool> ReloadAsync(bool askHello = false) { t._reloads++; return Task.FromResult(!t._reloadFails); }
        public Task<(bool Ok, string? Reason)> TryShortcutAsync(string value) => Task.FromResult((true, (string?)null));
        public Task<CityResult> FindCityAsync(string text) => Task.FromResult(new CityResult(null, null));
        public Task<bool> ClearClipboardAsync() => Task.FromResult(true);
        public Task<EraseOutcome?> EraseAllAsync() => Task.FromResult<EraseOutcome?>(new EraseOutcome([], true));
        public Task<IReadOnlyDictionary<string, string>?> CommandAsync(string name, Dictionary<string, string>? args)
        {
            if (name == "settings-page") t._pages.Add(args!["page"]);
            return Task.FromResult<IReadOnlyDictionary<string, string>?>(name == "link-status"
                ? new Dictionary<string, string> { ["connected"] = t._connected ? "true" : "false" } : null);
        }
    }

    private sealed class NoLocator : ILocator
    {
        public Task<(double Lat, double Lon)?> LocateAsync() => Task.FromResult<(double, double)?>(null);
    }
}
