using System.Text.Json;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Settings;

/// <summary>The settings page ↔ settings.json ↔ her (plan 0.10c Task 3): every message the page sends.</summary>
public sealed class SettingsBridgeTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-bridge-").FullName;
    private string PathOf => Path.Combine(_dir, "settings.json");
    private readonly FakeEngine _engine = new();
    private readonly FakeLocator _locator = new();
    private DateTimeOffset _now = new(2026, 11, 13, 13, 0, 0, TimeSpan.FromHours(3));

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private bool _hermesSetUp = true;
    private SettingsBridge Bridge() => new(PathOf, _engine, _locator, () => _now, _dir) { HermesSetUp = () => _hermesSetUp };

    private async Task<JsonElement> Ask(string json)
    {
        var reply = await Bridge().HandleAsync(json);
        return JsonDocument.Parse(reply).RootElement.Clone();
    }

    private sealed class FakeEngine : IEngineLink
    {
        public bool Running { get; set; } = true;
        public int Reloads, HelloAsks, Clears, Erases;
        public List<string> Shortcuts = [];
        public (bool Ok, string? Reason) ShortcutAnswer = (true, null);
        public CityResult City = new(new GeoPlace("Aleppo", 36.2, 37.16), null);

        public Task<bool> ReloadAsync(bool askHello = false)
        {
            Reloads++;
            if (askHello) HelloAsks++;
            return Task.FromResult(Running);
        }

        public Task<(bool Ok, string? Reason)> TryShortcutAsync(string value)
        {
            Shortcuts.Add(value);
            return Task.FromResult(ShortcutAnswer);
        }

        public Exception? CityThrows;
        public Task<CityResult> FindCityAsync(string text) => CityThrows is { } e ? Task.FromException<CityResult>(e) : Task.FromResult(City);
        public bool ClearOk = true;
        public Task<bool> ClearClipboardAsync() { Clears++; return Task.FromResult(Running && ClearOk); }
        public EraseOutcome Erase = new([], true);
        public Task<EraseOutcome?> EraseAllAsync() { Erases++; return Task.FromResult<EraseOutcome?>(Running ? Erase : null); }
        public List<string> Commands = [];
        public Dictionary<string, string>? CommandReply;
        public Task<IReadOnlyDictionary<string, string>?> CommandAsync(string name, Dictionary<string, string>? args)
        {
            Commands.Add(name);
            return Task.FromResult<IReadOnlyDictionary<string, string>?>(Running ? CommandReply : null);
        }
    }

    private sealed class FakeLocator : ILocator
    {
        public (double Lat, double Lon)? Where = (33.51, 36.29);
        public Task<(double Lat, double Lon)?> LocateAsync() => Task.FromResult(Where);
    }

    [Fact]
    public async Task Get_ReturnsSettingsCapsAndPairs()
    {
        SettingsStore.Save(PathOf, new SaharSettings { Size = SaharSize.Large });
        var r = await Ask("""{"id":1,"type":"get"}""");
        Assert.Equal(1, r.GetProperty("id").GetInt32());
        Assert.Equal("settings", r.GetProperty("type").GetString());
        Assert.Equal("Large", r.GetProperty("value").GetProperty("size").GetString(), ignoreCase: true);
        var caps = r.GetProperty("caps");
        Assert.True(caps.GetProperty("engine").GetBoolean());
        Assert.False(caps.GetProperty("broken").GetBoolean());
        Assert.Equal(["sahar", "menu", "brain", "persona", "heart", "journal", "skills", "online", "tools", "jobs", "hq", "models", "you", "freedom", "today", "approvals", "prayer", "listen", "activities", "general", "privacy", "claude", "about"],
            caps.GetProperty("pages").EnumerateArray().Select(p => p.GetString()!));
        Assert.Equal(6, caps.GetProperty("reciters").GetArrayLength());
        Assert.Equal("ar.alafasy", caps.GetProperty("reciters")[0].GetProperty("id").GetString());
        Assert.Equal(5, caps.GetProperty("methods").GetArrayLength());
        Assert.Equal("muslimWorldLeague", caps.GetProperty("methods")[1].GetProperty("id").GetString());
        Assert.Equal("رابطة العالم الإسلامي", caps.GetProperty("methods")[1].GetProperty("name").GetString());
        Assert.Equal(8, caps.GetProperty("items").GetArrayLength());
        Assert.Equal(Sahar.Core.CoreInfo.Version, caps.GetProperty("version").GetString());
        Assert.Equal("الضهر", caps.GetProperty("prayerNames").GetProperty("dhuhr").GetString());
        Assert.Contains(r.GetProperty("pairs").EnumerateArray(), p => p[0].GetString() == "اكتب" && p[1].GetString() == "اكتبي");
    }

    /// <summary>2هـ-1 Task 7: «شغلي» is always in the sidebar (the security department needs no Hermes); <c>caps.hermes</c> tells the page
    /// whether Hermes is set up, so it shows the job list, the research exam and the Hermes line only then.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Get_NoHermes_ListsJobs_HermesFalse(bool setUp)
    {
        _hermesSetUp = setUp;
        var caps = (await Ask("""{"id":1,"type":"get"}""")).GetProperty("caps");
        var pages = caps.GetProperty("pages").EnumerateArray().Select(p => p.GetString()!).ToList();
        Assert.Equal(23, pages.Count);   // 2ب: «الصندوق»; 2أ: «المقر»
        Assert.Equal(pages.IndexOf("tools") + 1, pages.IndexOf("jobs"));
        Assert.Contains("online", pages);
        Assert.Equal(setUp, caps.GetProperty("hermes").GetBoolean());
    }

    [Fact]
    public async Task AHandlerThatThrows_AnswersFailed_SoThePageNeverWaitsOnNothing()
    {
        _engine.CityThrows = new InvalidOperationException("pipe gone mid-answer");   // audit 2026-12-12: it escaped the async void host
        var r = await Ask("""{"id":7,"type":"city","text":"Aleppo"}""");
        Assert.Equal(7, r.GetProperty("id").GetInt64());
        Assert.False(r.GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task Get_HermesUnreadable_JobsStay_HermesFalse_NeverAThrow()
    {
        var bridge = new SettingsBridge(PathOf, _engine, _locator, () => _now, _dir) { HermesSetUp = () => throw new IOException("box busy") };
        var r = JsonDocument.Parse(await bridge.HandleAsync("""{"id":1,"type":"get"}""")).RootElement;
        Assert.Equal("settings", r.GetProperty("type").GetString());
        Assert.Contains("jobs", r.GetProperty("caps").GetProperty("pages").EnumerateArray().Select(p => p.GetString()));
        Assert.False(r.GetProperty("caps").GetProperty("hermes").GetBoolean());
    }

    [Fact]
    public async Task Get_UnreadableFile_SaysBroken_AndShowsDefaults()
    {
        File.WriteAllText(PathOf, "{ not json");
        var r = await Ask("""{"id":2,"type":"get"}""");
        Assert.True(r.GetProperty("caps").GetProperty("broken").GetBoolean());
        Assert.Equal("Medium", r.GetProperty("value").GetProperty("size").GetString(), ignoreCase: true);
    }

    [Fact]
    public async Task Set_Valid_SavesAndReloadsEngine()
    {
        var r = await Ask("""{"id":3,"type":"set","key":"size","value":"large"}""");
        Assert.Equal(3, r.GetProperty("id").GetInt32());
        Assert.Equal("saved", r.GetProperty("type").GetString());
        Assert.True(r.GetProperty("ok").GetBoolean());
        Assert.Contains("\"size\": \"Large\"", File.ReadAllText(PathOf), StringComparison.OrdinalIgnoreCase);
        Assert.Equal(1, _engine.Reloads);
        Assert.Equal("Large", r.GetProperty("value").GetProperty("size").GetString(), ignoreCase: true);
    }

    [Fact]
    public async Task Set_Invalid_DoesNotSave()
    {
        SettingsStore.Save(PathOf, new SaharSettings());
        var before = File.ReadAllText(PathOf);
        var r = await Ask("""{"id":4,"type":"set","key":"prayerReminderMinutes","value":12}""");
        Assert.False(r.GetProperty("ok").GetBoolean());
        Assert.Equal("bad-value", r.GetProperty("error").GetString());
        Assert.Equal(before, File.ReadAllText(PathOf));
        Assert.Equal(0, _engine.Reloads);
    }

    [Fact]
    public async Task Set_OnAnUnreadableFile_IsRefused_AndTheFileKept()
    {
        File.WriteAllText(PathOf, "{ not json");
        var r = await Ask("""{"id":5,"type":"set","key":"size","value":"large"}""");
        Assert.False(r.GetProperty("ok").GetBoolean());
        Assert.Equal("unreadable", r.GetProperty("error").GetString());
        Assert.Equal("{ not json", File.ReadAllText(PathOf));
    }

    [Fact]
    public async Task Set_KeepsWhatTheEngineSavedMeanwhile()
    {
        SettingsStore.Save(PathOf, new SaharSettings());
        SettingsStore.Update(PathOf, s => s with { Activity = ActivityLevel.Lively });   // the engine, from the tray
        await Ask("""{"id":6,"type":"set","key":"size","value":"small"}""");
        var s = SettingsStore.Load(PathOf);
        Assert.Equal((ActivityLevel.Lively, SaharSize.Small), (s.Activity, s.Size));
    }

    [Fact]
    public async Task City_Prayer_StoresCoordinates()
    {
        var r = await Ask("""{"id":7,"type":"city","text":"حلب","for":"prayer"}""");
        Assert.True(r.GetProperty("ok").GetBoolean());
        Assert.Equal("Aleppo", r.GetProperty("name").GetString());
        var s = SettingsStore.Load(PathOf);
        Assert.Equal(("Aleppo", 36.2, 37.16), (s.PrayerCity, s.PrayerLatitude, s.PrayerLongitude));
        Assert.Equal(1, _engine.Reloads);
    }

    [Fact]
    public async Task City_Weather_StoresCoordinates_AndTurnsItOn()
    {
        var r = await Ask("""{"id":8,"type":"city","text":"حلب","for":"weather"}""");
        Assert.True(r.GetProperty("ok").GetBoolean());
        var s = SettingsStore.Load(PathOf);
        Assert.Equal(("Aleppo", 36.2, 37.16, true), (s.WeatherCity, s.WeatherLatitude, s.WeatherLongitude, s.WeatherEnabled));
    }

    [Fact]
    public async Task City_NotFound_SaysTheGeocodersWords()
    {
        _engine.City = new CityResult(null, "ما لقيت هالمدينة");
        var r = await Ask("""{"id":9,"type":"city","text":"xyz","for":"prayer"}""");
        Assert.False(r.GetProperty("ok").GetBoolean());
        Assert.Equal("ما لقيت هالمدينة", r.GetProperty("reason").GetString());
        Assert.False(File.Exists(PathOf));
    }

    [Fact]
    public async Task City_WithoutEngine_SaysSo()
    {
        _engine.Running = false;
        var r = await Ask("""{"id":10,"type":"city","text":"حلب","for":"prayer"}""");
        Assert.False(r.GetProperty("ok").GetBoolean());
        Assert.Equal(SettingsBridge.NoEngineCity, r.GetProperty("reason").GetString());
        Assert.Equal("شغّلني أول لدوّر عالمدينة.", SettingsBridge.NoEngineCity);
    }

    [Fact]
    public async Task Bridge_WithoutEngine_SetStillSaves()
    {
        _engine.Running = false;
        var r = await Ask("""{"id":11,"type":"set","key":"innerStars","value":false}""");
        Assert.True(r.GetProperty("ok").GetBoolean());
        Assert.False(SettingsStore.Load(PathOf).InnerStars);
    }

    [Fact]
    public async Task Locate_StoresWindowsLocation()
    {
        var r = await Ask("""{"id":12,"type":"locate"}""");
        Assert.True(r.GetProperty("ok").GetBoolean());
        var s = SettingsStore.Load(PathOf);
        Assert.Equal((SettingsBridge.WindowsLocation, 33.51, 36.29), (s.PrayerCity, s.PrayerLatitude, s.PrayerLongitude));
        _locator.Where = null;
        Assert.False((await Ask("""{"id":13,"type":"locate"}""")).GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task PrayerToday_FiveCellsAndNext()
    {
        SettingsStore.Save(PathOf, new SaharSettings { PrayerLatitude = 36.2, PrayerLongitude = 37.16, PrayerCity = "Aleppo" });
        var r = await Ask("""{"id":14,"type":"prayer-today"}""");
        Assert.True(r.GetProperty("ok").GetBoolean());
        var times = r.GetProperty("times").EnumerateArray().ToList();
        Assert.Equal(["fajr", "dhuhr", "asr", "maghrib", "isha"], times.Select(t => t.GetProperty("prayer").GetString()!));
        Assert.All(times, t => Assert.Matches(@"^\d\d:\d\d$", t.GetProperty("at").GetString()!));
        var next = r.GetProperty("next");
        Assert.Equal("asr", next.GetProperty("prayer").GetString());   // 13:00 in Aleppo, mid-November: Asr is next
        Assert.InRange(next.GetProperty("seconds").GetInt32(), 1, 4 * 3600);
    }

    /// <summary>1ج #42: the night the clock changes, a prayer after the change shows at its own hour.</summary>
    [Fact]
    public async Task PrayerToday_AcrossAClockChange()
    {
        SettingsStore.Save(PathOf, new SaharSettings { PrayerLatitude = 52.52, PrayerLongitude = 13.4, PrayerCity = "Berlin" });
        _now = new(2026, 10, 25, 1, 0, 0, TimeSpan.FromHours(2));   // at 03:00 it becomes 02:00
        var bridge = new SettingsBridge(PathOf, _engine, _locator, () => _now, _dir) { Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Berlin") };
        var r = JsonDocument.Parse(await bridge.HandleAsync("""{"id":14,"type":"prayer-today"}""")).RootElement;
        var dhuhr = r.GetProperty("times").EnumerateArray().Single(t => t.GetProperty("prayer").GetString() == "dhuhr");
        Assert.StartsWith("11:", dhuhr.GetProperty("at").GetString());
    }

    [Fact]
    public async Task PrayerToday_WithoutACity_IsNotOk() =>
        Assert.False((await Ask("""{"id":15,"type":"prayer-today"}""")).GetProperty("ok").GetBoolean());

    [Fact]
    public async Task Shortcut_RefusedByCore_NotSent()
    {
        var r = await Ask("""{"id":16,"type":"shortcut","value":"Ctrl+C"}""");
        Assert.False(r.GetProperty("ok").GetBoolean());
        Assert.Equal(Sahar.Core.Menu.Shortcuts.AppsCommon, r.GetProperty("reason").GetString());
        Assert.Empty(_engine.Shortcuts);
        Assert.False(File.Exists(PathOf));
    }

    [Fact]
    public async Task Shortcut_TakenByEngine_NotSaved()
    {
        _engine.ShortcutAnswer = (false, Sahar.Core.Menu.Shortcuts.Taken);
        var r = await Ask("""{"id":17,"type":"shortcut","value":"Ctrl+Alt+K"}""");
        Assert.False(r.GetProperty("ok").GetBoolean());
        Assert.Equal(Sahar.Core.Menu.Shortcuts.Taken, r.GetProperty("reason").GetString());
        Assert.Equal(["Ctrl+Alt+K"], _engine.Shortcuts);
        Assert.Equal("Ctrl+Alt+S", SettingsStore.Load(PathOf).MenuShortcut);
    }

    [Fact]
    public async Task Shortcut_Free_IsSaved()
    {
        var r = await Ask("""{"id":18,"type":"shortcut","value":"ctrl+alt+k"}""");
        Assert.True(r.GetProperty("ok").GetBoolean());
        Assert.Equal("Ctrl+Alt+K", SettingsStore.Load(PathOf).MenuShortcut);
        Assert.Equal("Ctrl+Alt+K", r.GetProperty("value").GetProperty("menuShortcut").GetString());
    }

    private static string B64(string t) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(t));

    [Fact]
    public async Task Diag_SheMakesTheZip_AndThePageGetsItsNameOnly()
    {
        _engine.CommandReply = new() { ["ok"] = "true", ["name64"] = B64("sahar-log-2026-11-20-1405.zip"), ["desktop"] = "true", ["path64"] = B64(@"C:\Users\x\Desktop\sahar-log-2026-11-20-1405.zip") };
        var r = await Ask("""{"id":40,"type":"diag"}""");
        Assert.Equal("diag", r.GetProperty("type").GetString());
        Assert.True(r.GetProperty("ok").GetBoolean());
        Assert.Equal("sahar-log-2026-11-20-1405.zip", r.GetProperty("name").GetString());
        Assert.True(r.GetProperty("desktop").GetBoolean());
        Assert.False(r.TryGetProperty("path", out _));   // the page never sees a path
        Assert.Equal(["diag-bundle"], _engine.Commands);
    }

    [Fact]
    public async Task Diag_SheCouldNot_IsNotOk()
    {
        _engine.CommandReply = new() { ["ok"] = "false" };
        Assert.False((await Ask("""{"id":41,"type":"diag"}""")).GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task Diag_WithoutHer_TheAppMakesItItself()
    {
        _engine.Running = false;
        int local = 0;
        var bridge = new SettingsBridge(PathOf, _engine, _locator, () => _now, _dir) { DiagLocal = () => { local++; return ("sahar-log-x.zip", false); } };
        var r = JsonDocument.Parse(await bridge.HandleAsync("""{"id":42,"type":"diag"}""")).RootElement;
        Assert.True(r.GetProperty("ok").GetBoolean());
        Assert.Equal("sahar-log-x.zip", r.GetProperty("name").GetString());
        Assert.False(r.GetProperty("desktop").GetBoolean());
        Assert.Equal(1, local);
        Assert.Empty(_engine.Commands);
    }

    [Fact]
    public async Task Diag_WithoutHerOrALocalMaker_IsNotOk()
    {
        _engine.Running = false;
        Assert.False((await Ask("""{"id":43,"type":"diag"}""")).GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task ClipboardClear_And_Erase_CallTheEngine()
    {
        Assert.True((await Ask("""{"id":19,"type":"clipboard-clear"}""")).GetProperty("ok").GetBoolean());
        Assert.Equal(1, _engine.Clears);
        var r = await Ask("""{"id":20,"type":"erase"}""");
        Assert.Equal("erase", r.GetProperty("type").GetString());
        Assert.True(r.GetProperty("ok").GetBoolean());
        Assert.Equal(1, _engine.Erases);
    }

    [Fact]
    public async Task Reset_KeepsTheBadFile_StartsFresh_AndSheAsksTheNameAgain()
    {
        File.WriteAllText(PathOf, "{ not json");
        var r = await Ask("""{"id":21,"type":"reset"}""");
        Assert.True(r.GetProperty("ok").GetBoolean());
        Assert.Equal("{ not json", File.ReadAllText(PathOf + ".bad"));
        Assert.True(SettingsStore.Readable(PathOf));
        Assert.False(SettingsStore.Load(PathOf).HelloDone);
        Assert.Equal(1, _engine.HelloAsks);
        Assert.False(r.GetProperty("value").GetProperty("helloDone").GetBoolean());
    }

    [Theory]
    [InlineData("""{"id":22,"type":"radio"}""")]
    [InlineData("""{"id":22}""")]
    public async Task Unknown_Type_IsAnError(string json)
    {
        var r = await Ask(json);
        Assert.Equal(22, r.GetProperty("id").GetInt32());
        Assert.False(r.GetProperty("ok").GetBoolean());
        Assert.Equal("bad-type", r.GetProperty("error").GetString());
    }

    [Fact]
    public async Task NotJson_IsAnError_NeverAThrow()
    {
        var r = await Ask("not json");
        Assert.False(r.GetProperty("ok").GetBoolean());
        Assert.Equal("bad-request", r.GetProperty("error").GetString());
    }

    // ---- 0.13 «النشاطات» ----

    private SettingsBridge ActBridge() => new(PathOf, _engine, _locator, () => _now, _dir)
    {
        EnginePath = @"C:\Apps\Sahar\Sahar.Engine.exe",
        ClaudeSettingsPath = Path.Combine(_dir, ".claude", "settings.json"),
    };

    private async Task<JsonElement> ActAsk(string json) => JsonDocument.Parse(await ActBridge().HandleAsync(json)).RootElement.Clone();

    [Fact]
    public void Pages_ActivitiesAfterListening() =>
        Assert.Equal(["sahar", "menu", "brain", "persona", "heart", "journal", "skills", "online", "tools", "jobs", "hq", "models", "you", "freedom", "today", "approvals", "prayer", "listen", "activities", "general", "privacy", "claude", "about"], SettingsBridge.Pages);   // 0.14: her brain's four after the menu; 0.16: «شخصية سحر» after «عقلي»

    [Fact]
    public async Task Claude_LinkStatusUnlink()
    {
        var status = await ActAsk("""{"id":1,"type":"claude-status"}""");
        Assert.False(status.GetProperty("linked").GetBoolean());
        var linked = await ActAsk("""{"id":2,"type":"claude-link"}""");
        Assert.True(linked.GetProperty("ok").GetBoolean());
        Assert.True(linked.GetProperty("linked").GetBoolean());
        Assert.True(ClaudeLinkFileLinked());
        var unlinked = await ActAsk("""{"id":3,"type":"claude-unlink"}""");
        Assert.True(unlinked.GetProperty("ok").GetBoolean());
        Assert.False(unlinked.GetProperty("linked").GetBoolean());
        Assert.False(ClaudeLinkFileLinked());
    }

    private bool ClaudeLinkFileLinked() =>
        Sahar.Core.Activities.ClaudeLinkFile.Linked(Path.Combine(_dir, ".claude", "settings.json"), @"C:\Apps\Sahar\Sahar.Engine.exe");

    [Fact]
    public async Task Claude_Link_UnreadableFile_Refused()
    {
        Directory.CreateDirectory(Path.Combine(_dir, ".claude"));
        File.WriteAllText(Path.Combine(_dir, ".claude", "settings.json"), "{oops");
        var r = await ActAsk("""{"id":1,"type":"claude-link"}""");
        Assert.False(r.GetProperty("ok").GetBoolean());
        Assert.Equal("invalid", r.GetProperty("error").GetString());
        Assert.Equal("{oops", File.ReadAllText(Path.Combine(_dir, ".claude", "settings.json")));
    }

    [Fact]
    public async Task Claude_NoEnginePath_Refused()
    {
        var r = JsonDocument.Parse(await Bridge().HandleAsync("""{"id":1,"type":"claude-link"}""")).RootElement;
        Assert.False(r.GetProperty("ok").GetBoolean());
    }

    [Fact]
    public async Task WeatherPrayer_ClearsTheWeathersOwnCity()
    {
        SettingsStore.Save(PathOf, new SaharSettings { WeatherCity = "حلب", WeatherLatitude = 36.2, WeatherLongitude = 37.1, WeatherEnabled = true });
        var r = await ActAsk("""{"id":1,"type":"weather-prayer"}""");
        Assert.True(r.GetProperty("ok").GetBoolean());
        var s = SettingsStore.Load(PathOf);
        Assert.Null(s.WeatherCity);
        Assert.Null(s.WeatherLatitude);
        Assert.True(s.WeatherEnabled);
        Assert.True(_engine.Reloads > 0);
    }

    // ---- Review fix pass (2026-11-13) ----

    [Fact]
    public async Task Reset_OnAHealthyFile_ChangesNothing()
    {
        SettingsStore.Save(PathOf, new SaharSettings { UserName = "Sami", HelloDone = true });
        var before = File.ReadAllText(PathOf);
        var r = await Ask("""{"id":30,"type":"reset"}""");
        Assert.True(r.GetProperty("ok").GetBoolean());
        Assert.Equal(before, File.ReadAllText(PathOf));
        Assert.False(File.Exists(PathOf + ".bad"));
        Assert.Equal(0, _engine.HelloAsks);
        Assert.Equal("Sami", r.GetProperty("value").GetProperty("userName").GetString());
    }

    [Fact]
    public async Task Erase_WithoutEngine_ErasesItself()
    {
        _engine.Running = false;
        SettingsStore.Save(PathOf, new SaharSettings { UserName = "Sami" });
        File.WriteAllText(Path.Combine(_dir, "notes.json"), "[]");
        var r = await Ask("""{"id":31,"type":"erase"}""");
        Assert.True(r.GetProperty("ok").GetBoolean());
        Assert.Equal(0, r.GetProperty("left").GetArrayLength());
        Assert.False(File.Exists(PathOf));
        Assert.False(File.Exists(Path.Combine(_dir, "notes.json")));
        Assert.Equal(0, _engine.Erases);
    }

    [Fact]
    public async Task Erase_WithoutEngine_ErasesTheLocalFolderToo()
    {
        _engine.Running = false;
        var local = Directory.CreateDirectory(Path.Combine(_dir, "..", Path.GetFileName(_dir) + "-local")).FullName;
        try
        {
            File.WriteAllText(Path.Combine(local, "shelf.json"), "[]");
            Directory.CreateDirectory(Path.Combine(local, "usage"));
            var bridge = new SettingsBridge(PathOf, _engine, _locator, () => _now, _dir) { LocalFolder = local };
            Assert.Contains("\"left\":[]", await bridge.HandleAsync("""{"id":31,"type":"erase"}"""));
            Assert.Empty(Directory.EnumerateFileSystemEntries(local));
        }
        finally { Directory.Delete(local, recursive: true); }
    }

    /// <summary>She is there but did not quit in time (null): both folders are erased here, and what is open in the second one is named.</summary>
    [Fact]
    public async Task Erase_SheDidNotQuit_NamesWhatIsOpenInTheLocalFolder()
    {
        if (!OperatingSystem.IsWindows()) return;   // only Windows keeps an open file from being deleted
        _engine.Erase = null!;
        var local = Directory.CreateDirectory(Path.Combine(_dir, "..", Path.GetFileName(_dir) + "-local")).FullName;
        try
        {
            Directory.CreateDirectory(Path.Combine(local, "diag", "ear"));
            using (File.Create(Path.Combine(local, "diag", "ear", "1.wav")))
            {
                var bridge = new SettingsBridge(PathOf, _engine, _locator, () => _now, _dir) { LocalFolder = local };
                var said = await bridge.HandleAsync("""{"id":33,"type":"erase"}""");
                Assert.Contains("\"left\":[\"diag\"]", said);
                Assert.Contains("\"restarted\":false", said);
            }
        }
        finally { Directory.Delete(local, recursive: true); }
    }

    [Fact]
    public async Task ClipboardClear_NotDone_SaysWhetherSheIsThere()
    {
        _engine.ClearOk = false;
        var r = await Ask("""{"id":19,"type":"clipboard-clear"}""");
        Assert.Equal((false, "in-use"), (r.GetProperty("ok").GetBoolean(), r.GetProperty("error").GetString()));
        _engine.Running = false;
        Assert.False((await Ask("""{"id":20,"type":"clipboard-clear"}""")).TryGetProperty("error", out _));
    }

    [Fact]
    public async Task Erase_SaysWhatIsLeft_AndWhetherSheCameBack()
    {
        _engine.Erase = new EraseOutcome(["notes.json"], Restarted: false);
        var r = await Ask("""{"id":32,"type":"erase"}""");
        Assert.True(r.GetProperty("ok").GetBoolean());
        Assert.Equal(["notes.json"], r.GetProperty("left").EnumerateArray().Select(x => x.GetString()!));
        Assert.False(r.GetProperty("restarted").GetBoolean());
    }

    [Fact]
    public async Task Get_ALockedFile_IsNotCalledBroken()
    {
        SettingsStore.Save(PathOf, new SaharSettings());
        var bridge = new SettingsBridge(PathOf, _engine, _locator, () => _now, _dir) { Read = _ => throw new IOException("in use") };
        var r = JsonDocument.Parse(await bridge.HandleAsync("""{"id":33,"type":"get"}""")).RootElement;
        Assert.False(r.GetProperty("caps").GetProperty("broken").GetBoolean());
        Assert.True(r.GetProperty("caps").GetProperty("busy").GetBoolean());
    }

    // ---- 0.16 «شخصية سحر» ----

    private string PersonaPath => Path.Combine(_dir, Sahar.Core.Mind.Persona.PersonaFile.FileName);

    [Fact]
    public async Task Persona_GetSaveRestore()
    {
        var get = await Ask("""{"id":1,"type":"persona-get"}""");
        Assert.True(get.GetProperty("ok").GetBoolean());
        Assert.Equal(Sahar.Core.Mind.Persona.PersonaFile.Default, get.GetProperty("text").GetString());
        Assert.Equal(Sahar.Core.Mind.Persona.PersonaFile.Default, get.GetProperty("default").GetString());
        Assert.False(get.GetProperty("edited").GetBoolean());
        Assert.Equal(Sahar.Core.Mind.Persona.PersonaFile.MaxChars, get.GetProperty("max").GetInt32());

        var save = await Ask("""{"id":2,"type":"persona-save","text":"إنتِ سَحَر، بتحبي القهوة."}""");
        Assert.True(save.GetProperty("ok").GetBoolean());
        Assert.True(save.GetProperty("edited").GetBoolean());
        Assert.Equal("إنتِ سَحَر، بتحبي القهوة.", save.GetProperty("text").GetString());
        Assert.Equal("إنتِ سَحَر، بتحبي القهوة.\n", File.ReadAllText(PersonaPath));   // beside settings.json, plain UTF-8

        var back = await Ask("""{"id":3,"type":"persona-restore"}""");
        Assert.True(back.GetProperty("ok").GetBoolean());
        Assert.False(back.GetProperty("edited").GetBoolean());
        Assert.Equal(Sahar.Core.Mind.Persona.PersonaFile.Default, back.GetProperty("text").GetString());
        Assert.False(File.Exists(PersonaPath));
    }

    [Fact]
    public async Task Persona_SaveRefusesEmptyAndTooLong_AndBadRequests()
    {
        var empty = await Ask("""{"id":1,"type":"persona-save","text":"   "}""");
        Assert.False(empty.GetProperty("ok").GetBoolean());
        Assert.Equal("empty", empty.GetProperty("error").GetString());
        var huge = await Ask($$"""{"id":2,"type":"persona-save","text":"{{new string('x', Sahar.Core.Mind.Persona.PersonaFile.MaxChars + 1)}}"}""");
        Assert.Equal("too-long", huge.GetProperty("error").GetString());
        var none = await Ask("""{"id":3,"type":"persona-save"}""");
        Assert.Equal("bad-request", none.GetProperty("error").GetString());
        Assert.False(File.Exists(PersonaPath));
    }
}
