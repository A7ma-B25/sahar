using System.Globalization;
using System.Text;
using System.Text.Json;
using Sahar.Core.Menu;
using Sahar.Core.Prayer;
using P = Sahar.Core.Mind.Persona;

namespace Sahar.Core.Settings;

/// <summary>A place the engine's geocoder found.</summary>
public sealed record GeoPlace(string Name, double Lat, double Lon);

/// <summary>The geocoder's answer: a place, or the reason in her words (plan 0.10c Task 3: the reason travels too).</summary>
public sealed record CityResult(GeoPlace? Place, string? Reason);

/// <summary>What erasing did: the names still there (in use; they go at her next start), and whether she came back.</summary>
public sealed record EraseOutcome(IReadOnlyList<string> Left, bool Restarted);

/// <summary>The engine, seen from the settings app (the "sahar" pipe). Every call fails quietly when she is not running.</summary>
public interface IEngineLink
{
    bool Running { get; }
    /// <summary>settings-reload; <paramref name="askHello"/>: she asks your name again (after «نبلّش من جديد»).</summary>
    Task<bool> ReloadAsync(bool askHello = false);
    Task<(bool Ok, string? Reason)> TryShortcutAsync(string value);
    Task<CityResult> FindCityAsync(string text);
    Task<bool> ClearClipboardAsync();
    /// <summary>She erases her data and quits, and is started again; null when she could not be asked, or did not quit in time.</summary>
    Task<EraseOutcome?> EraseAllAsync();
    /// <summary>0.14 SEAM: any other engine pipe command (the Mind pages' mind-* commands); its reply as key=value
    /// data, or null when she is not running.</summary>
    Task<IReadOnlyDictionary<string, string>?> CommandAsync(string name, Dictionary<string, string>? args) =>
        Task.FromResult<IReadOnlyDictionary<string, string>?>(null);
}

/// <summary>Windows location (an OS service, not a page request).</summary>
public interface ILocator
{
    Task<(double Lat, double Lon)?> LocateAsync();
}

/// <summary>
/// The settings page's messages (plan 0.10c Task 3): JSON in, JSON out, every reply echoes the request's id. Reads and
/// writes settings.json only through <see cref="SettingsStore"/> (field by field: <see cref="SettingsStore.Update"/>),
/// validates every edit with <see cref="SettingsPatch"/>, and tells the engine. Never throws.
/// </summary>
public sealed class SettingsBridge(string settingsPath, IEngineLink engine, ILocator locator, Func<DateTimeOffset> now, string dataFolder)
{
    private Dictionary<string, MindBridges.Handler>? _mind;
    /// <summary>How the file is read for its health (tests hold it "in use").</summary>
    public Func<string, string>? Read { get; init; }
    /// <summary>1ج: his time zone, so a prayer after tonight's clock change shows at its own hour; null = the offset of <c>now</c>.</summary>
    public TimeZoneInfo? Zone { get; init; }
    /// <summary>1أ: the second folder of his data (screen time, the shelf, lyrics), erased with the first when she is off.</summary>
    public string? LocalFolder { get; init; }

    public const string NoEngineCity = "شغّلني أول لدوّر عالمدينة.";
    public const string WindowsLocation = "موقع الويندوز";
    public const string Unreadable = "unreadable";

    /// <summary>Every page that can show (plan Ruling 1: الأصوات and Claude Code stay hidden until they work). «شغلي» always shows
    /// (2هـ-1: the security department and the meeting need no Hermes); its research parts follow <c>caps.hermes</c>.</summary>
    public static IReadOnlyList<string> Pages { get; } = ["sahar", "menu", "brain", "persona", "heart", "journal", "skills", "online", "tools", "jobs", "hq", "models", "you", "freedom", "today", "approvals", "prayer", "listen", "activities", "general", "privacy", "claude", "about"];

    /// <summary>Final fix wave S1: whether Hermes is set up — a profile key in her mind's box, read from its file names alone (the
    /// rule that gates research.start, <see cref="Sahar.Core.Jobs.Hermes.HermesProfiles.KeyPresence"/>). A seam for the tests.</summary>
    public Func<bool> HermesSetUp { get; init; } = Sahar.Core.Jobs.Hermes.HermesProfiles.SetUpOnDisk;

    private bool HermesReady()
    {
        try { return HermesSetUp(); }
        catch (Exception) { return false; }   // unreadable: hidden (the sidebar as before); the next «get» asks again
    }

    /// <summary>0.13: the engine's exe (Claude Code's hooks run it) and Claude Code's settings file.</summary>
    public string? EnginePath { get; init; }

    /// <summary>0.41: settings.log, for the Mind pages' lines while her engine is off (kinds and counts only).</summary>
    public Action<string>? Log { get; init; }
    public string ClaudeSettingsPath { get; init; } = Activities.ClaudeLinkFile.DefaultPath;

    /// <summary>0.15 T7: the settings app makes «ابعت سجلّي»'s zip itself when she is not running (the zip's file name and
    /// whether it is on the Desktop, or null).</summary>
    public Func<(string Name, bool OnDesktop)?>? DiagLocal { get; init; }

    /// <summary>0.21.1: the shell's open verb on a file (Claude Desktop shows its extension install dialog for a .mcpb).</summary>
    public Func<string, bool>? OpenFile { get; init; }
    /// <summary>0.21.1: Explorer with the file selected (to drag it onto Claude → Settings → Extensions).</summary>
    public Func<string, bool>? ShowFile { get; init; }

    private static readonly Prayer.Prayer[] Five =
        [Prayer.Prayer.Fajr, Prayer.Prayer.Dhuhr, Prayer.Prayer.Asr, Prayer.Prayer.Maghrib, Prayer.Prayer.Isha];

    public async Task<string> HandleAsync(string requestJson)
    {
        JsonElement req;
        try { using var doc = JsonDocument.Parse(requestJson); req = doc.RootElement.Clone(); }
        catch (JsonException) { return Reply(null, "error", w => Fail(w, "bad-request")); }
        if (req.ValueKind != JsonValueKind.Object) return Reply(null, "error", w => Fail(w, "bad-request"));
        long? id = req.TryGetProperty("id", out var idEl) && idEl.TryGetInt64(out var n) ? n : null;
        string type = req.TryGetProperty("type", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()! : "";
        try
        {
            return type switch
            {
                "get" => Get(id),
                "set" => Set(id, req),
                "city" => await City(id, req),
                "locate" => await Locate(id),
                "prayer-today" => PrayerToday(id),
                "shortcut" => await Shortcut(id, req),
                "clipboard-clear" => await engine.ClearClipboardAsync() ? Reply(id, "clipboard-clear", w => { }, true)
                    : Reply(id, "clipboard-clear", w => { if (engine.Running) w.WriteString("error", "in-use"); }, false),
                "erase" => await Erase(id),
                "diag" => await Diag(id),
                "reset" => await Reset(id),
                "claude-status" => Claude(id, "claude-status", null),
                "claude-link" => Claude(id, "claude-link", j => Activities.ClaudeLink.Install(j, EnginePath!)),
                "claude-unlink" => Claude(id, "claude-unlink", j => Activities.ClaudeLink.Remove(j)),
                "weather-prayer" => await WeatherPrayer(id),
                "persona-get" => Persona(id, "persona-get", null),
                "persona-save" => PersonaSave(id, req),
                "persona-restore" => Persona(id, "persona-restore", p => p.Restore()),
                "link-level" => await LinkLevel(id, req),
                "link-status" => await LinkStatus(id),
                "link-mcpb" => LinkMcpb(id, req),
                "page-shown" => await PageShown(id, req),
                _ when MindBridges.Routes(type) => await Mind(id, type, req),
                _ => Reply(id, "error", w => Fail(w, "bad-type")),
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return Reply(id, type, w => Fail(w, Unreadable));
        }
        catch (Exception)
        {
            // Audit 2026-12-12: anything else still answers, so the page is never left waiting and the host's async void
            // handler never meets an exception.
            return Reply(id, type, w => Fail(w, "failed"));
        }
    }

    // ---- messages ----

    private string Get(long? id)
    {
        // Only a file that is not settings JSON is "broken"; one held by another program for a moment is not.
        var health = SettingsStore.Health(settingsPath, Read);
        bool broken = health == SettingsHealth.Unreadable;
        SaharSettings s;
        try { s = health == SettingsHealth.Ok ? SettingsStore.Load(settingsPath) : new SaharSettings(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { s = new SaharSettings(); }
        return Reply(id, "settings", w =>
        {
            Value(w, s);
            w.WriteStartObject("caps");
            w.WriteBoolean("engine", engine.Running);
            w.WriteBoolean("broken", broken);
            w.WriteBoolean("busy", health == SettingsHealth.Busy);   // held for a moment: the page keeps what it knew
            w.WriteStartArray("pages");
            foreach (var p in Pages) w.WriteStringValue(p);
            w.WriteEndArray();
            w.WriteBoolean("hermes", HermesReady());   // the page shows the job list, the research exam and the Hermes line only then
            w.WriteStartArray("reciters");
            foreach (var r in Quran.Quran.Reciters)
            {
                w.WriteStartObject();
                w.WriteString("id", r.Id);
                w.WriteString("name", r.Name);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("methods");
            foreach (var m in Enum.GetValues<PrayerMethod>())
            {
                w.WriteStartObject();
                w.WriteString("id", Camel(m.ToString()));
                w.WriteString("name", PrayerNames.Method(m));
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("items");
            foreach (var i in MenuCatalog.ItemIds) w.WriteStringValue(i);
            w.WriteEndArray();
            w.WriteStartObject("prayerNames");
            foreach (var p in Five) w.WriteString(Camel(p.ToString()), PrayerNames.Arabic(p));
            w.WriteEndObject();
            w.WriteString("version", CoreInfo.Version);
            w.WriteEndObject();
            w.WriteStartArray("pairs");
            foreach (var (male, female) in Address.Pairs)
            {
                w.WriteStartArray();
                w.WriteStringValue(male);
                w.WriteStringValue(female);
                w.WriteEndArray();
            }
            w.WriteEndArray();
        });
    }

    private string Set(long? id, JsonElement req)
    {
        string key = req.TryGetProperty("key", out var k) && k.ValueKind == JsonValueKind.String ? k.GetString()! : "";
        if (!req.TryGetProperty("value", out var value)) return Saved(id, key, false, SettingsPatch.BadValue, null);
        if (!SettingsStore.Readable(settingsPath)) return Saved(id, key, false, Unreadable, null);
        // Checked first against the file as it is, so a refused edit never writes; then applied to a fresh read.
        SettingsPatch.Apply(SettingsStore.Load(settingsPath), key, value, out var error);
        if (error is not null) return Saved(id, key, false, error, null);
        if (!SettingsStore.TryUpdate(settingsPath, s => SettingsPatch.Apply(s, key, value, out _), out var saved))
            return Saved(id, key, false, Unreadable, null);
        _ = engine.ReloadAsync();
        return Saved(id, key, true, null, saved);
    }

    private async Task<string> City(long? id, JsonElement req)
    {
        string text = req.TryGetProperty("text", out var tx) && tx.ValueKind == JsonValueKind.String ? tx.GetString()! : "";
        bool weather = req.TryGetProperty("for", out var f) && f.ValueKind == JsonValueKind.String && f.GetString() == "weather";
        if (!engine.Running) return Reply(id, "city", w => w.WriteString("reason", NoEngineCity), false);
        if (string.IsNullOrWhiteSpace(text)) return Reply(id, "city", w => w.WriteString("reason", "اكتب اسم مدينتك."), false);
        var found = await engine.FindCityAsync(text);
        if (found.Place is not { } p) return Reply(id, "city", w => w.WriteString("reason", found.Reason ?? "ما لقيت هالمدينة."), false);
        if (!SettingsStore.TryUpdate(settingsPath, s => weather
                ? s with { WeatherCity = p.Name, WeatherLatitude = p.Lat, WeatherLongitude = p.Lon, WeatherEnabled = true }
                : s with { PrayerCity = p.Name, PrayerLatitude = p.Lat, PrayerLongitude = p.Lon }, out var saved))
            return Reply(id, "city", w => Fail(w, Unreadable));
        _ = engine.ReloadAsync();
        return Reply(id, "city", w =>
        {
            w.WriteString("name", p.Name);
            Value(w, saved!);
        }, true);
    }

    /// <summary>«اربطها / افصلها» (0.13 §2 Install): Claude Code's settings.json, backed up, ours only; the status is
    /// read from the file, never stored.</summary>
    private string Claude(long? id, string type, Func<string?, Activities.LinkResult>? change)
    {
        if (EnginePath is null) return Reply(id, type, w => Fail(w, "no-engine"));
        if (change is not null)
        {
            var r = Activities.ClaudeLinkFile.Apply(ClaudeSettingsPath, change);
            if (!r.Ok) return Reply(id, type, w => Fail(w, r.Error ?? "invalid"));
        }
        bool linked = Activities.ClaudeLinkFile.Linked(ClaudeSettingsPath, EnginePath);
        return Reply(id, type, w => w.WriteBoolean("linked", linked), true);
    }

    // ---- 0.21 «باب Claude» ----

    /// <summary>The door's level, chosen on its page: its own message (never a settings.set key, so neither her tools nor
    /// the link can change it). «يشوف ويجرّب» gets its 2-hour deadline here.</summary>
    private async Task<string> LinkLevel(long? id, JsonElement req)
    {
        var level = Link.LinkLevels.Parse(req.TryGetProperty("level", out var l) && l.ValueKind == JsonValueKind.String ? l.GetString() : null);
        if (level is not { } chosen) return Reply(id, "link-level", w => Fail(w, SettingsPatch.BadValue));
        if (!SettingsStore.TryUpdate(settingsPath, s => Link.LinkLevels.Choose(s, chosen, now()), out var saved))
            return Reply(id, "link-level", w => Fail(w, Unreadable));
        // 0.21 review I8: whether she took it now. When not, the page says so; her gate also reads the level on disk (the
        // stricter wins), so a closed door is closed even before she reloads.
        bool applied = !engine.Running || await engine.ReloadAsync();
        return Reply(id, "link-level", w => { Value(w, saved!); w.WriteBoolean("applied", applied); }, true);
    }

    /// <summary>0.21 review I5: the page drawn now (null while one draws, or before the first).</summary>
    public string? Shown { get; private set; }

    /// <summary>0.21: the page on screen, for the engine (her link photographs the settings window only on pages that are
    /// not personal). An id from the list only.</summary>
    private async Task<string> PageShown(long? id, JsonElement req)
    {
        var page = req.TryGetProperty("page", out var p) && p.ValueKind == JsonValueKind.String ? p.GetString() : null;
        // 0.21 review I5: «-» first (a page is about to draw: nothing may be photographed), then its id once drawn. The
        // window answers the engine's own question from this (never a page it was told about earlier).
        Shown = null;
        if (page == "-") return Reply(id, "page-shown", _ => { }, true);   // at once: the engine asks the window itself
        if (page is null || !Pages.Contains(page)) return Reply(id, "page-shown", w => Fail(w, SettingsPatch.BadValue));
        Shown = page;
        await engine.CommandAsync("settings-page", new() { ["page"] = page });
        return Reply(id, "page-shown", _ => { }, true);
    }

    /// <summary>{connected, config (the JSON for Claude's settings with his real path, or absent when Sahar.Link.exe is not
    /// beside her)}.</summary>
    private async Task<string> LinkStatus(long? id)
    {
        var kv = await engine.CommandAsync("link-status", null);
        var exe = EnginePath is { } e ? Path.Combine(Path.GetDirectoryName(e)!, Link.LinkConfig.ExeName) : null;
        bool there = exe is not null && File.Exists(exe);
        return Reply(id, "link-status", w =>
        {
            w.WriteBoolean("engine", kv is not null);
            w.WriteBoolean("mcpb", McpbPath() is not null);
            w.WriteBoolean("connected", kv?.GetValueOrDefault("connected") == "true");
            if (there) w.WriteString("config", Link.LinkConfig.Json(exe!));
        }, true);
    }

    /// <summary>0.21.1: Sahar.mcpb beside her engine (the setup and the zip put it there), or null.</summary>
    private string? McpbPath() =>
        EnginePath is { } e && Path.Combine(Path.GetDirectoryName(e)!, Link.LinkConfig.McpbName) is var p && File.Exists(p) ? p : null;

    /// <summary>0.21.1 «ضيف سحر لـ Claude»: opens (or shows in Explorer) her own Sahar.mcpb — never a path from the page, and
    /// never a write to Claude's files: Claude Desktop's own dialog installs it.</summary>
    private string LinkMcpb(long? id, JsonElement req)
    {
        var action = req.TryGetProperty("action", out var a) && a.ValueKind == JsonValueKind.String ? a.GetString() : null;
        var run = action switch { "open" => OpenFile, "show" => ShowFile, _ => null };
        if (run is null) return Reply(id, "link-mcpb", w => Fail(w, SettingsPatch.BadValue));
        if (McpbPath() is not { } path) return Reply(id, "link-mcpb", w => Fail(w, "no-mcpb"));
        return Reply(id, "link-mcpb", _ => { }, run(path));
    }

    /// <summary>The weather goes back to the prayer place (owner ruling 4): its own city is forgotten.</summary>
    private async Task<string> WeatherPrayer(long? id)
    {
        if (!SettingsStore.TryUpdate(settingsPath, s => s with { WeatherCity = null, WeatherLatitude = null, WeatherLongitude = null }, out var saved))
            return Reply(id, "weather-prayer", w => Fail(w, Unreadable));
        await engine.ReloadAsync();
        return Reply(id, "weather-prayer", w => Value(w, saved!), true);
    }

    private async Task<string> Locate(long? id)
    {
        var at = await locator.LocateAsync();
        if (at is not { } where) return Reply(id, "located", w => { }, false);
        if (!SettingsStore.TryUpdate(settingsPath, s => s with { PrayerCity = WindowsLocation, PrayerLatitude = where.Lat, PrayerLongitude = where.Lon }, out var saved))
            return Reply(id, "located", w => Fail(w, Unreadable));
        _ = engine.ReloadAsync();
        return Reply(id, "located", w => Value(w, saved!), true);
    }

    private string PrayerToday(long? id)
    {
        var s = SettingsStore.Readable(settingsPath) ? SettingsStore.Load(settingsPath) : new SaharSettings();
        if (s.PrayerLatitude is not { } lat || s.PrayerLongitude is not { } lon) return Reply(id, "prayer", w => { }, false);
        var at = now();
        TimeSpan Offset(DateTimeOffset x) => Zone?.GetUtcOffset(x) ?? at.Offset;
        var schedule = new PrayerSchedule(lat, lon, s.PrayerMethod, s.PrayerHanafiAsr, Offset);
        var day = schedule.Day(DateOnly.FromDateTime(at.Date), at);
        var next = schedule.Next(at);
        return Reply(id, "prayer", w =>
        {
            w.WriteStartArray("times");
            foreach (var p in Five)
            {
                w.WriteStartObject();
                w.WriteString("prayer", Camel(p.ToString()));
                w.WriteString("at", day[p].ToOffset(Offset(day[p])).ToString("HH:mm", CultureInfo.InvariantCulture));
                w.WriteEndObject();
            }
            w.WriteEndArray();
            if (next is { } x)
            {
                w.WriteStartObject("next");
                w.WriteString("prayer", Camel(x.Prayer.ToString()));
                w.WriteNumber("seconds", (int)Math.Ceiling((x.At - at).TotalSeconds));
                w.WriteEndObject();
            }
            w.WriteString("city", s.PrayerCity);
        }, true);
    }

    private async Task<string> Shortcut(long? id, JsonElement req)
    {
        string value = req.TryGetProperty("value", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
        var check = Shortcuts.Check(value);
        if (!check.Ok) return Reply(id, "shortcut", w => w.WriteString("reason", check.Reason), false);
        if (SettingsStore.Peek(settingsPath) is { } now && SettingsPatch.IsHersAlready(now, "menuShortcut", check.Value))
            return Reply(id, "shortcut", w => w.WriteString("reason", Shortcuts.Hers), false);
        string text = check.Value.ToString();
        if (engine.Running)
        {
            var (ok, reason) = await engine.TryShortcutAsync(text);
            if (!ok) return Reply(id, "shortcut", w => w.WriteString("reason", reason ?? Shortcuts.Taken), false);
        }
        if (!SettingsStore.TryUpdate(settingsPath, s => s with { MenuShortcut = text }, out var saved))
            return Reply(id, "shortcut", w => Fail(w, Unreadable));
        _ = engine.ReloadAsync();
        return Reply(id, "shortcut", w => Value(w, saved!), true);
    }

    private async Task<string> Reset(long? id)
    {
        // Asked again first: a file that reads fine now (the other program fixed it, a lock passed) is never reset.
        if (SettingsStore.Health(settingsPath, Read) == SettingsHealth.Ok)
            return Reply(id, "reset", w => Value(w, SettingsStore.Load(settingsPath)), true);
        var fresh = SettingsStore.Reset(settingsPath);
        await engine.ReloadAsync(askHello: true);
        return Reply(id, "reset", w => Value(w, fresh), true);
    }

    /// <summary>0.14: the Mind pages' requests, routed to the handlers each stream registers (<see cref="MindBridges"/>).</summary>
    private async Task<string> Mind(long? id, string type, JsonElement req)
    {
        _mind ??= MindBridges.Table(new MindBridgeContext(settingsPath, engine, now, Log));
        if (!_mind.TryGetValue(type, out var handler)) return Reply(id, "error", w => Fail(w, "bad-type"));
        var r = await handler(req);
        return Reply(id, type, r.Body, r.Ok);
    }

    /// <summary>«امسح كل شي عني»: she erases and is started again; without her, the app erases the folder itself. The
    /// reply names what is still there (in use: it goes at her next start).</summary>
    private async Task<string> Erase(long? id)
    {
        EraseOutcome? outcome = engine.Running ? await engine.EraseAllAsync() : null;
        outcome ??= new EraseOutcome(DataEraser.Erase(dataFolder, [CleanStart.MarkerName], localFolder: LocalFolder).Left, Restarted: false);
        return Reply(id, "erase", w =>
        {
            w.WriteStartArray("left");
            foreach (var name in outcome.Left) w.WriteStringValue(name);
            w.WriteEndArray();
            w.WriteBoolean("restarted", outcome.Restarted);
        }, true);
    }

    /// <summary>«ابعت سجلّي» (0.15 T7): she makes the zip and says where; without her the app makes it. The page gets
    /// the file's name only, never its path.</summary>
    private async Task<string> Diag(long? id)
    {
        (string Name, bool OnDesktop)? made = null;
        if (engine.Running && await engine.CommandAsync("diag-bundle", null) is { } r)
        {
            if (r.GetValueOrDefault("ok") == "true" && r.GetValueOrDefault("name64") is { Length: > 0 } b64)
                made = (Encoding.UTF8.GetString(Convert.FromBase64String(b64)), r.GetValueOrDefault("desktop") != "false");
        }
        else made = DiagLocal?.Invoke();
        return Reply(id, "diag", w =>
        {
            if (made is not { } m) return;
            w.WriteString("name", m.Name);
            w.WriteBoolean("desktop", m.OnDesktop);
        }, made is not null);
    }

    // ---- «شخصية سحر» (0.16 Task 7): her persona file beside settings.json; the Mind reads it each turn ----

    private P.PersonaFile PersonaFile() =>
        new(Path.Combine(Path.GetDirectoryName(Path.GetFullPath(settingsPath))!, P.PersonaFile.FileName));

    private string Persona(long? id, string type, Action<P.PersonaFile>? change)
    {
        var file = PersonaFile();
        change?.Invoke(file);
        return Reply(id, type, w => PersonaBody(w, file), true);
    }

    private string PersonaSave(long? id, JsonElement req)
    {
        if (!req.TryGetProperty("text", out var t) || t.ValueKind != JsonValueKind.String) return Reply(id, "persona-save", w => Fail(w, "bad-request"));
        var file = PersonaFile();
        return file.Save(t.GetString()!) switch
        {
            P.PersonaSave.Ok => Reply(id, "persona-save", w => PersonaBody(w, file), true),
            P.PersonaSave.Empty => Reply(id, "persona-save", w => Fail(w, "empty")),
            P.PersonaSave.TooLong => Reply(id, "persona-save", w => Fail(w, "too-long")),
            _ => Reply(id, "persona-save", w => Fail(w, Unreadable)),
        };
    }

    private static void PersonaBody(Utf8JsonWriter w, P.PersonaFile file)
    {
        w.WriteString("text", file.Load());
        w.WriteString("default", P.PersonaFile.Default);
        w.WriteBoolean("edited", file.Edited);
        w.WriteNumber("max", P.PersonaFile.MaxChars);
    }

    // ---- writing replies ----

    private static string Saved(long? id, string key, bool ok, string? error, SaharSettings? value) => Reply(id, "saved", w =>
    {
        w.WriteString("key", key);
        if (error is not null) w.WriteString("error", error);
        if (value is not null) Value(w, value);
    }, ok);

    private static void Fail(Utf8JsonWriter w, string error)
    {
        w.WriteBoolean("ok", false);
        w.WriteString("error", error);
    }

    private static void Value(Utf8JsonWriter w, SaharSettings s)
    {
        w.WritePropertyName("value");
        w.WriteRawValue(SettingsStore.ToJson(s));
    }

    /// <summary>{"id":…,"type":…,"ok":…, …}. <paramref name="ok"/> null: the body writes "ok" itself.</summary>
    private static string Reply(long? id, string type, Action<Utf8JsonWriter> body, bool? ok = null)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();
            if (id is { } i) w.WriteNumber("id", i);
            else w.WriteNull("id");
            w.WriteString("type", type);
            if (ok is { } o) w.WriteBoolean("ok", o);
            body(w);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static string Camel(string pascal) => pascal.Length == 0 ? pascal : char.ToLowerInvariant(pascal[0]) + pascal[1..];
}
