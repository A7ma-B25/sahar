using System.Text.Json;
using Sahar.Core.Menu;
using Sahar.Core.Prayer;

namespace Sahar.Core.Settings;

/// <summary>
/// One edit from the settings page (plan 0.10c Task 1): a key as in settings.json (camelCase) and a JSON value. Every
/// value is checked; a refused edit returns the settings unchanged with an error: <c>bad-key</c>, <c>bad-value</c>,
/// <c>needs-city</c> (weather on without a city), or the shortcut's own reason in her voice.
/// </summary>
public static class SettingsPatch
{
    public const string BadKey = "bad-key";
    public const string BadValue = "bad-value";
    public const string NeedsCity = "needs-city";

    /// <summary>The prayer reminder's choices on the page (5 / 10 / 15 / 20).</summary>
    public static IReadOnlyList<int> ReminderMinutes { get; } = [5, 10, 15, 20];

    public static IReadOnlyList<string> Keys { get; } =
    [
        "userName", "userGender", "userBirthday", "size", "activity", "awarenessEnabled", "autoMood", "playsAlone", "weatherEnabled",
        "innerStars", "menuItems", "menuHeader", "menuOpen", "menuPlace", "menuShortcut", "appearance", "language",
        "prayerMethod", "prayerHanafiAsr", "prayerReminderOn", "prayerReminderMinutes", "quranReciter",
        "actMusic", "actWeather", "actClaude", "actShelf", "actSystem", "actMicCam", "actCopy", "actAway", "actScreenTime",
        "lyricsEnabled", "lyricsConsented", "musicPausedKeep", "shelfScreenshots",
        "mindEnabled", "mindUnloadMinutes", "mindInitiative", "mindSelfActions", "mindTrustTime", "mindTrustMusic", "mindTrustPlay", "mindTrustNotes", "mindVoice", "mindBackend", "mindUseGpu",
        "mindLearnChats", "mindLearnImports", "mindLearnExamples", "mindLearnMusic", "mindEpisodeDays", "mindLifeMinutes",
        "allowCapture",
        "researchLocalFirst", "mindLocalOnly", "mindOnlineConsent", "mindOnlineChain", "mindGroqModel", "mindOpenRouterModel", "mindCustomUrl", "mindCustomModel", "mindChatBrain",
        "voiceWake", "voiceFollow", "voiceHotkey", "dictateHotkey", "voiceMic",
        "eyesOn", "eyesEveryMinutes", "eyesBlockedApps", "eyesOnlineModel",
        "meetingOn", "meetingDay",
    ];

    /// <summary>«فرّغي عقلي بعد» choices, and how long chat episodes are kept (spec §8, §7.3).</summary>
    public static IReadOnlyList<int> UnloadMinutes { get; } = [1, 5, 15, 30];
    public static IReadOnlyList<int> EpisodeDays { get; } = [7, 30, 90];

    /// <summary>0.26 «وقت تفكيري باليوم»: clamped to 0–60, then down to a step of 5.</summary>
    public static int LifeMinutes(int n) => Math.Clamp(n, 0, 60) / 5 * 5;

    /// <summary>0.25 «عنك»: "MM-DD" (a real day; 02-29 is one), or empty/null to clear it.</summary>
    private static SaharSettings? Birthday(SaharSettings s, JsonElement value, out string? error)
    {
        error = null;
        if (value.ValueKind == JsonValueKind.Null || (value.ValueKind == JsonValueKind.String && value.GetString() is { Length: 0 })) return s with { UserBirthday = null };
        if (value.ValueKind == JsonValueKind.String && Sahar.Core.Life.DayOfYear.Parse(value.GetString()) is { } d) return s with { UserBirthday = d.ToString() };
        return null;   // Apply: «bad value»
    }

    public static SaharSettings Apply(SaharSettings s, string key, JsonElement value, out string? error)
    {
        error = null;
        SaharSettings? next = key switch
        {
            "userName" => value.ValueKind == JsonValueKind.String ? s with { UserName = Address.CleanName(value.GetString()!) } : null,
            "userGender" => Enum<Gender>(value) is { } g ? s with { UserGender = g } : null,
            "userBirthday" => Birthday(s, value, out error),
            "size" => Enum<SaharSize>(value) is { } z ? s with { Size = z } : null,
            "activity" => Enum<ActivityLevel>(value) is { } a ? s with { Activity = a } : null,
            "awarenessEnabled" => Bool(value) is { } b1 ? s with { AwarenessEnabled = b1 } : null,
            "autoMood" => Bool(value) is { } b2 ? s with { AutoMood = b2 } : null,
            "playsAlone" => Bool(value) is { } b3 ? s with { PlaysAlone = b3 } : null,
            "weatherEnabled" => Bool(value) is { } b4 ? Weather(s, b4, out error) : null,
            "innerStars" => Bool(value) is { } b5 ? s with { InnerStars = b5 } : null,
            "menuItems" => Items(value) is { } items ? s with { MenuItems = items } : null,
            "menuHeader" => Enum<MenuHeader>(value) is { } h ? s with { MenuHeader = h } : null,
            "menuOpen" => Enum<MenuOpen>(value) is { } o ? s with { MenuOpen = o } : null,
            "menuPlace" => Enum<MenuPlace>(value) is { } p ? s with { MenuPlace = p } : null,
            "menuShortcut" => value.ValueKind == JsonValueKind.String ? Shortcut(s, value.GetString()!, out error) : null,
            "appearance" => Enum<Appearance>(value) is { } ap ? s with { Appearance = ap } : null,
            "language" => Enum<UiLanguage>(value) is { } l ? s with { Language = l } : null,
            "prayerMethod" => Enum<PrayerMethod>(value) is { } m ? s with { PrayerMethod = m } : null,
            "prayerHanafiAsr" => Bool(value) is { } b6 ? s with { PrayerHanafiAsr = b6 } : null,
            "prayerReminderOn" => Bool(value) is { } b7 ? s with { PrayerReminderOn = b7 } : null,
            "prayerReminderMinutes" => value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out int n) && ReminderMinutes.Contains(n)
                ? s with { PrayerReminderMinutes = n } : null,
            "quranReciter" => value.ValueKind == JsonValueKind.String && Sahar.Core.Quran.Quran.Reciters.Any(r => r.Id == value.GetString())
                ? s with { QuranReciter = value.GetString()! } : null,
            "actMusic" => Bool(value) is { } a1 ? s with { ActMusic = a1 } : null,
            "actWeather" => Bool(value) is { } a2 ? s with { ActWeather = a2 } : null,
            "actClaude" => Bool(value) is { } a3 ? s with { ActClaude = a3 } : null,
            "actShelf" => Bool(value) is { } a4 ? s with { ActShelf = a4 } : null,
            "actSystem" => Bool(value) is { } a5 ? s with { ActSystem = a5 } : null,
            "actMicCam" => Bool(value) is { } a6 ? s with { ActMicCam = a6 } : null,
            "actCopy" => Bool(value) is { } a7 ? s with { ActCopy = a7 } : null,
            "actAway" => Bool(value) is { } a8 ? s with { ActAway = a8 } : null,
            "actScreenTime" => Bool(value) is { } a9 ? s with { ActScreenTime = a9 } : null,
            "lyricsEnabled" => Bool(value) is { } l1 ? s with { LyricsEnabled = l1 } : null,
            "lyricsConsented" => Bool(value) is { } l2 ? s with { LyricsConsented = l2 } : null,
            "musicPausedKeep" => Enum<Sahar.Core.Activities.PausedKeep>(value) is { } pk ? s with { MusicPausedKeep = pk } : null,
            "shelfScreenshots" => Bool(value) is { } sh ? s with { ShelfScreenshots = sh } : null,
            "mindEnabled" => Bool(value) is { } m1 ? s with { MindEnabled = m1 } : null,
            "mindUnloadMinutes" => Int(value) is { } um && UnloadMinutes.Contains(um) ? s with { MindUnloadMinutes = um } : null,
            "mindInitiative" => Enum<Sahar.Core.Mind.Initiative.InitiativeLevel>(value) is { } il ? s with { MindInitiative = il } : null,
            "mindSelfActions" => Bool(value) is { } m2 ? s with { MindSelfActions = m2 } : null,
            "mindTrustTime" => Enum<Sahar.Core.Mind.Autonomy.TrustLevel>(value) is { } t1 ? s with { MindTrustTime = t1 } : null,
            "mindTrustMusic" => Enum<Sahar.Core.Mind.Autonomy.TrustLevel>(value) is { } t2 ? s with { MindTrustMusic = t2 } : null,
            "mindTrustPlay" => Enum<Sahar.Core.Mind.Autonomy.TrustLevel>(value) is { } t3 ? s with { MindTrustPlay = t3 } : null,
            "mindTrustNotes" => Enum<Sahar.Core.Mind.Autonomy.TrustLevel>(value) is { } t4 ? s with { MindTrustNotes = t4 } : null,
            "mindVoice" => Enum<Sahar.Core.Mind.Memory.MindVoice>(value) is { } mv ? s with { MindVoice = mv } : null,
            "mindBackend" => Enum<Sahar.Core.Mind.Runtime.Backend>(value) is { } mb ? s with { MindBackend = mb } : null,
            "mindUseGpu" => Bool(value) is { } m3 ? s with { MindUseGpu = m3 } : null,
            "mindLearnChats" => Bool(value) is { } m4 ? s with { MindLearnChats = m4 } : null,
            "mindLearnImports" => Bool(value) is { } m5 ? s with { MindLearnImports = m5 } : null,
            "mindLearnExamples" => Bool(value) is { } m6 ? s with { MindLearnExamples = m6 } : null,
            "mindLearnMusic" => Bool(value) is { } m7 ? s with { MindLearnMusic = m7 } : null,
            "mindEpisodeDays" => Int(value) is { } ed && EpisodeDays.Contains(ed) ? s with { MindEpisodeDays = ed } : null,
            "mindLifeMinutes" => Int(value) is { } lm ? s with { MindLifeMinutes = LifeMinutes(lm) } : null,
            "allowCapture" => Bool(value) is { } c1 ? s with { AllowCapture = c1 } : null,
            // 0.32: the web switch under it starts off every time it changes
            "mindLocalOnly" => Bool(value) is { } o1 ? s with { MindLocalOnly = o1 } : null,
            "researchLocalFirst" => Bool(value) is { } rl ? s with { ResearchLocalFirst = rl } : null,
            "mindOnlineConsent" => Bool(value) is { } o2 ? s with { MindOnlineConsent = o2 } : null,
            "mindOnlineChain" => Chain(value) is { } chain ? s with { MindOnlineChain = chain } : null,
            "mindGroqModel" => ModelId(value) is { } gm ? s with { MindGroqModel = gm.Length == 0 ? null : gm } : null,
            "mindOpenRouterModel" => ModelId(value) is { } om ? s with { MindOpenRouterModel = om.Length == 0 ? null : om } : null,
            "mindCustomModel" => ModelId(value) is { } cm ? s with { MindCustomModel = cm.Length == 0 ? null : cm } : null,
            "mindCustomUrl" => value.ValueKind == JsonValueKind.String && value.GetString()!.Trim() is var cu
                && (cu.Length == 0 || Sahar.Core.Mind.Online.ProviderProfiles.IsAllowedUrl(cu)) ? s with { MindCustomUrl = cu.Length == 0 ? null : cu } : null,
            "mindChatBrain" => value.ValueKind == JsonValueKind.String && value.GetString() is "online" or "local" ? s with { MindChatBrain = value.GetString()! } : null,
            // 0.23 «صوتها»: the wake word, the listening hotkey (empty = none; another program's is checked when she registers
            // it), the microphone by its Windows name (empty = Windows' default).
            "voiceWake" => Bool(value) is { } vw ? s with { VoiceWake = vw } : null,
            "voiceFollow" => Bool(value) is { } vf ? s with { VoiceFollow = vf } : null,
            "voiceHotkey" => value.ValueKind == JsonValueKind.String ? HerKey(s, "voiceHotkey", value.GetString()!, out error) is { } vk ? s with { VoiceHotkey = vk } : s : null,
            "dictateHotkey" => value.ValueKind == JsonValueKind.String ? HerKey(s, "dictateHotkey", value.GetString()!, out error) is { } dk ? s with { DictateHotkey = dk } : s : null,
            "voiceMic" => value.ValueKind == JsonValueKind.String && value.GetString()!.Trim() is var mic && mic.Length <= 64 && !mic.Any(char.IsControl)
                ? s with { VoiceMic = mic.Length == 0 ? null : mic } : null,
            // 0.24 «عيوني»: on/off, every 1 or 2 minutes, his blocklist (program names), the online vision model id.
            "eyesOn" => Bool(value) is { } eo ? s with { EyesOn = eo } : null,
            "meetingOn" => Bool(value) is { } mo ? s with { MeetingOn = mo } : null,
            "meetingDay" => Int(value) is { } md and >= 0 and <= 6 ? s with { MeetingDay = md } : null,
            "eyesEveryMinutes" => Int(value) is { } em && em is 1 or 2 ? s with { EyesEveryMinutes = em } : null,
            "eyesBlockedApps" => AppNames(value) is { } apps ? s with { EyesBlockedApps = apps } : null,
            "eyesOnlineModel" => ModelId(value) is { } vm ? s with { EyesOnlineModel = vm.Length == 0 ? null : vm } : null,
            _ => Unknown(out error),
        };
        if (next is null)
        {
            error ??= BadValue;
            return s;
        }
        return error is null ? next : s;
    }

    private static SaharSettings? Unknown(out string? error)
    {
        error = BadKey;
        return null;
    }

    private static SaharSettings Weather(SaharSettings s, bool on, out string? error)
    {
        // Owner ruling 4 (0.13): the prayer place is enough (the weather falls back to it).
        error = on && Sahar.Core.Activities.WeatherCity.Resolve(s) is null ? NeedsCity : null;
        return s with { WeatherEnabled = on };
    }

    /// <summary>A shortcut of hers that may be removed («»); null with its reason when it cannot be used.</summary>
    private static string? HerKey(SaharSettings s, string key, string text, out string? error)
    {
        error = null;
        if (text.Trim().Length == 0) return "";
        var check = Shortcuts.Check(text);
        error = !check.Ok ? check.Reason : IsHersAlready(s, key, check.Value) ? Shortcuts.Hers : null;
        return error is null ? check.Value.ToString() : null;
    }

    /// <summary>The dictation shortcut that really works: none when it is another of hers (a file from before it, where he had chosen the same keys).</summary>
    public static string DictateKey(SaharSettings s) =>
        Shortcuts.Check(s.DictateHotkey) is { Ok: true } own && s.DictateHotkey.Trim().Length > 0 && !IsHersAlready(s, "dictateHotkey", own.Value) ? s.DictateHotkey : "";

    /// <summary>Another of her three shortcuts (the menu, listening, dictation) is <paramref name="value"/> already.</summary>
    public static bool IsHersAlready(SaharSettings s, string key, Shortcut value) =>
        new[] { ("menuShortcut", s.MenuShortcut), ("voiceHotkey", s.VoiceHotkey), ("dictateHotkey", s.DictateHotkey) }
            .Any(k => k.Item1 != key && !string.IsNullOrWhiteSpace(k.Item2) && Shortcuts.Check(k.Item2) is { Ok: true } other && other.Value == value);

    private static SaharSettings Shortcut(SaharSettings s, string text, out string? error)
    {
        var check = Shortcuts.Check(text);
        error = !check.Ok ? check.Reason : IsHersAlready(s, "menuShortcut", check.Value) ? Shortcuts.Hers : null;
        return error is null ? s with { MenuShortcut = check.Value.ToString() } : s;
    }

    /// <summary>The online chain: known provider ids, each once, in his order.</summary>
    private static IReadOnlyList<string>? Chain(JsonElement v)
    {
        if (v.ValueKind != JsonValueKind.Array) return null;
        var list = new List<string>();
        foreach (var e in v.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.String || !Sahar.Core.Mind.Online.ProviderProfiles.OnlineIds.Contains(e.GetString()!)) return null;
            if (!list.Contains(e.GetString()!)) list.Add(e.GetString()!);
        }
        return list;
    }

    /// <summary>A model id ("" clears it to the provider's default).</summary>
    private static string? ModelId(JsonElement v) =>
        v.ValueKind == JsonValueKind.String && v.GetString()!.Trim() is var m && (m.Length == 0 || Sahar.Core.Mind.Online.ProviderProfiles.IsModelId(m)) ? m : null;

    private static int? Int(JsonElement v) => v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : null;

    private static bool? Bool(JsonElement v) => v.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        _ => null,
    };

    /// <summary>An enum by its name, any case ("large", "muslimWorldLeague"); never a number.</summary>
    private static T? Enum<T>(JsonElement v) where T : struct, System.Enum
    {
        if (v.ValueKind != JsonValueKind.String) return null;
        var text = v.GetString();
        if (string.IsNullOrEmpty(text) || !char.IsLetter(text[0])) return null;
        return System.Enum.TryParse<T>(text, ignoreCase: true, out var e) && System.Enum.IsDefined(e) ? e : null;
    }

    /// <summary>A list of item ids: unknown ids and duplicates dropped, in the card's order kept as given.</summary>
    /// <summary>0.24: program names for «عيوني»'s blocklist — each trimmed, lower case, without ".exe"; never a path or
    /// a control character; at most 50 of 64 characters; empty ones dropped, repeats once.</summary>
    private static IReadOnlyList<string>? AppNames(JsonElement v)
    {
        if (v.ValueKind != JsonValueKind.Array || v.GetArrayLength() > 50) return null;
        var list = new List<string>();
        foreach (var e in v.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.String) return null;
            var raw = e.GetString()!.Trim();
            if (raw.Length == 0) continue;
            if (raw.Length > 64 || raw.Any(char.IsControl) || raw.IndexOfAny(['\\', '/', ':']) >= 0) return null;
            var name = Sahar.Core.Senses.PrivacyLists.ExeName(raw);
            if (name.Length > 0 && !list.Contains(name)) list.Add(name);
        }
        return list;
    }

    private static IReadOnlyList<string>? Items(JsonElement v)
    {
        if (v.ValueKind != JsonValueKind.Array) return null;
        var list = new List<string>();
        foreach (var e in v.EnumerateArray())
        {
            if (e.ValueKind != JsonValueKind.String) return null;
            var id = e.GetString()!;
            if (MenuCatalog.ItemIds.Contains(id) && !list.Contains(id)) list.Add(id);
        }
        return list;
    }
}
