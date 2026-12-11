using Sahar.Core.Activities;
using Sahar.Core.Prayer;
using Sahar.Core.Update;

namespace Sahar.Core.Settings;

public enum UiLanguage { Auto, Arabic, English }

/// <summary>Body width in DIPs (spec §4).</summary>
public enum SaharSize { Small = 48, Medium = 80, Large = 120 }

public enum ActivityLevel { Calm, Medium, Lively }

public enum SoundLevel { Silent, Light, Full }

public enum SeasonalIcon { Auto, On, Off }

/// <summary>What the menu card's header shows under her line (spec §5): the most urgent fact, the next prayer, or nothing.</summary>
public enum MenuHeader { Urgent, Prayer, None }

/// <summary>What opens the menu card besides the shortcut (spec §0.6): a double-click, a right-click, or both.</summary>
public enum MenuOpen { Double, Right, Both }

/// <summary>Where the card opens: beside her, or in the middle of her screen.</summary>
public enum MenuPlace { Beside, Center }

/// <summary>Light or dark: as Windows apps are, or always one of them.</summary>
public enum Appearance { System, Light, Dark }

/// <summary>Everything the user can set. Stored in %AppData%\Sahar\settings.json.
/// Setters, not init: the JSON source generator sets only the keys a file has, so an older file keeps the newer
/// settings' defaults (with init it wrote 0 and empty for them: the 0.6.0 one-minute prayer reminder).</summary>
public sealed record SaharSettings
{
    public int Version { get; set; } = 1;
    public UiLanguage Language { get; set; } = UiLanguage.Auto;
    public SaharSize Size { get; set; } = SaharSize.Medium;
    public ActivityLevel Activity { get; set; } = ActivityLevel.Medium;
    public SoundLevel Sound { get; set; } = SoundLevel.Light;
    public float Volume { get; set; } = 0.6f;
    public TimeOnly? QuietFrom { get; set; }
    public TimeOnly? QuietTo { get; set; }
    /// <summary>She comments on what you are doing (the settings page's «علّق على شغلك»).</summary>
    public bool AwarenessEnabled { get; set; } = true;
    /// <summary>Her mood changes by itself with the time and what happens (her late-night mood); 0.12.</summary>
    public bool AutoMood { get; set; } = true;
    /// <summary>She plays by herself when idle (moon, windows, the butterfly); 0.12.</summary>
    public bool PlaysAlone { get; set; } = true;
    public IReadOnlyList<string> BlockedApps { get; set; } = [];
    public bool WeatherEnabled { get; set; }
    /// <summary>The city you typed for the weather, and where Open-Meteo put it.</summary>
    public string? WeatherCity { get; set; }
    public double? WeatherLatitude { get; set; }
    public double? WeatherLongitude { get; set; }
    /// <summary>The city typed for prayer times (🕌), where it is, and how times are calculated (spec §7.1).</summary>
    public string? PrayerCity { get; set; }
    public double? PrayerLatitude { get; set; }
    public double? PrayerLongitude { get; set; }
    public PrayerMethod PrayerMethod { get; set; } = PrayerMethod.UmmAlQura;
    public bool PrayerHanafiAsr { get; set; }
    /// <summary>A reminder before each prayer (0.12: it can be switched off).</summary>
    public bool PrayerReminderOn { get; set; } = true;
    public int PrayerReminderMinutes { get; set; } = 10;
    /// <summary>📖 The reciter chosen and the surah played last (shown first).</summary>
    public string QuranReciter { get; set; } = "ar.alafasy";
    public int? QuranLastSurah { get; set; }
    /// <summary>0.16 (owner ruling 5): where he stopped — surah, reciter, seconds — for «كمّل من وين وقفت».</summary>
    public Sahar.Core.Quran.QuranResume? QuranResume { get; set; }
    /// <summary>Who she talks to (asked on the first start): her words agree with it, and she uses your name.</summary>
    public string? UserName { get; set; }
    public Gender UserGender { get; set; } = Gender.Unknown;
    /// <summary>0.25 «عنك»: his birthday as "MM-DD" (optional, never the year) — her «عيد ميلادك» face (sheet E4 #91).</summary>
    public string? UserBirthday { get; set; }
    public bool HelloDone { get; set; }
    /// <summary>Automatic update checks (2 min after start, then every 12 h); the tray item works either way.</summary>
    public bool UpdateCheckEnabled { get; set; } = true;
    /// <summary>Which release she reads for updates (the "test-build" pre-release for now).</summary>
    public UpdateChannel UpdateChannel { get; set; } = UpdateChannel.TestBuild;
    /// <summary>She asked about an update: not again before this time (a day later; "later" or a closed bubble).</summary>
    public DateTimeOffset? UpdateAskAfter { get; set; }
    public SeasonalIcon Seasonal { get; set; } = SeasonalIcon.Auto;
    /// <summary>The little night sky with stars inside her (0.10a); on unless you turn it off.</summary>
    public bool InnerStars { get; set; } = true;
    /// <summary>The card's items that are on (ids of <c>MenuCatalog.ItemIds</c>); null = every available item (0.11).</summary>
    public IReadOnlyList<string>? MenuItems { get; set; }
    public MenuHeader MenuHeader { get; set; } = MenuHeader.Urgent;
    public MenuOpen MenuOpen { get; set; } = MenuOpen.Right;
    public MenuPlace MenuPlace { get; set; } = MenuPlace.Beside;
    /// <summary>The global shortcut that opens the card with the caret in the chat (spec §5).</summary>
    public string MenuShortcut { get; set; } = "Ctrl+Alt+S";
    public Appearance Appearance { get; set; } = Appearance.System;
    /// <summary>0.13 «النشاطات»: what she carries (all on but screen time).</summary>
    public bool ActMusic { get; set; } = true;
    public bool ActWeather { get; set; } = true;
    public bool ActClaude { get; set; } = true;
    public bool ActShelf { get; set; } = true;
    public bool ActSystem { get; set; } = true;
    public bool ActMicCam { get; set; } = true;
    public bool ActCopy { get; set; } = true;
    public bool ActAway { get; set; } = true;
    public bool ActScreenTime { get; set; }
    /// <summary>Lyrics from lrclib.net: off until you turn them on, and only after you said yes once (spec 0.13 §2).</summary>
    public bool LyricsEnabled { get; set; }
    public bool LyricsConsented { get; set; }
    public PausedKeep MusicPausedKeep { get; set; } = PausedKeep.TenMinutes;
    /// <summary>New screenshots land on her shelf too.</summary>
    public bool ShelfScreenshots { get; set; } = true;
    /// <summary>0.14 «عقلي»: on once a model is downloaded and verified (spec §12).</summary>
    public bool MindEnabled { get; set; }
    /// <summary>Unload the model after this many idle minutes (1 / 5 / 15 / 30).</summary>
    public int MindUnloadMinutes { get; set; } = 5;
    /// <summary>How often she speaks on her own (owner: often).</summary>
    public Sahar.Core.Mind.Initiative.InitiativeLevel MindInitiative { get; set; } = Sahar.Core.Mind.Initiative.InitiativeLevel.Often;
    /// <summary>«اعملي شغلاتي الصغيرة لحالي»: class-A self actions.</summary>
    public bool MindSelfActions { get; set; } = true;
    /// <summary>0.31 «استقلاليتي»: each kind of her own acts (<see cref="Sahar.Core.Mind.Autonomy.Trust"/>).</summary>
    public Sahar.Core.Mind.Autonomy.TrustLevel MindTrustTime { get; set; }
    public Sahar.Core.Mind.Autonomy.TrustLevel MindTrustMusic { get; set; }
    public Sahar.Core.Mind.Autonomy.TrustLevel MindTrustPlay { get; set; }
    public Sahar.Core.Mind.Autonomy.TrustLevel MindTrustNotes { get; set; }
    public Sahar.Core.Mind.Memory.MindVoice MindVoice { get; set; } = Sahar.Core.Mind.Memory.MindVoice.Complementary;
    public Sahar.Core.Mind.Runtime.Backend MindBackend { get; set; } = Sahar.Core.Mind.Runtime.Backend.Auto;
    public bool MindUseGpu { get; set; } = true;
    /// <summary>The four learning sources, each opt-in (owner: all four, each needs his yes).</summary>
    public bool MindLearnChats { get; set; }
    public bool MindLearnImports { get; set; }
    public bool MindLearnExamples { get; set; }
    public bool MindLearnMusic { get; set; }
    /// <summary>Raw chat episodes kept this many days (7 / 30 / 90), then summarised.</summary>
    public int MindEpisodeDays { get; set; } = 30;
    /// <summary>0.26 «وقت تفكيري باليوم»: her inner life's brain minutes a day (0–60, step 5; 0 = off).</summary>
    public int MindLifeMinutes { get; set; } = 20;
    /// <summary>0.15 «اسمح بتصويرها»: her windows show in screen recordings and screenshots (off: Windows leaves them out).</summary>
    public bool AllowCapture { get; set; }
    /// <summary>0.17 «محلي فقط»: no online brain, no key test, no quota read; 0.32: no Hermes, Telegram, watched page or study link either. Web
    /// pages may still be opened with <see cref="MindWebUnderLocalOnly"/>.</summary>
    public bool MindLocalOnly { get; set; }
    /// <summary>0.32 «اسمحيلي افتح صفحات الويب» under «محلي فقط»: her own local research may open public pages. Off again every
    /// time «محلي فقط» changes (<see cref="SettingsPatch"/>).</summary>
    public bool MindWebUnderLocalOnly { get; set; }
    /// <summary>0.17: he read what goes online (and that free models may keep it) and said «موافق», once.</summary>
    public bool MindOnlineConsent { get; set; }
    /// <summary>0.17: the online providers in the order they are tried; her local brain is always last.</summary>
    public IReadOnlyList<string> MindOnlineChain { get; set; } = DefaultChain;
    /// <summary>One shared instance: two default settings stay equal (records compare lists by reference).</summary>
    // 2ج spec §5.6: Nemotron 3.5 Super on OpenRouter is the main brain, Qwen3.8 on Groq behind it.
    public static readonly IReadOnlyList<string> DefaultChain = ["openrouter", "groq", "custom"];
    public string? MindGroqModel { get; set; }
    public string? MindOpenRouterModel { get; set; }
    /// <summary>0.17 «مخصّص»: any OpenAI-compatible endpoint (https, or his own loopback server) and its model id.</summary>
    public string? MindCustomUrl { get; set; }
    public string? MindCustomModel { get; set; }
    /// <summary>0.17: the chat window's brain chip (online | local).</summary>
    public string MindChatBrain { get; set; } = "online";
    /// <summary>0.17: which providers have a key sealed in her box (flags only, written by the engine from the Mind's
    /// status; never the keys themselves).</summary>
    public IReadOnlyList<string> MindOnlineKeys { get; set; } = [];
    /// <summary>0.21 «باب Claude»: off (no pipe) | see | try. Changed only by the settings app (its own bridge message,
    /// never a settings.set key) and by her own 2-hour fall-back from try to see.</summary>
    public Sahar.Core.Link.LinkLevel LinkLevel { get; set; }
    /// <summary>0.21: when «يشوف ويجرّب» ends (2 hours after he chose it); null for off/see.</summary>
    public DateTimeOffset? LinkTryUntil { get; set; }
    /// <summary>0.23 «صوتها»: the wake word «سحر» (the mic stays open locally; off until he turns it on: it downloads her
    /// ear's 190 MB model first).</summary>
    public bool VoiceWake { get; set; }
    /// <summary>0.29 «حكي متواصل»: after she answers aloud she listens six seconds more without her name. Off until he turns it
    /// on: what is said in those seconds goes where his words after «سحر» go.</summary>
    public bool VoiceFollow { get; set; }
    /// <summary>0.23: the optional listening hotkey (empty = none).</summary>
    public string VoiceHotkey { get; set; } = "Ctrl+Space";
    /// <summary>0.23: the microphone by its Windows name (null = Windows' default).</summary>
    public string? VoiceMic { get; set; }
    /// <summary>0.24 «عيوني» (Mark I-b): a local glance at his front window every 1–2 minutes and when the front app
    /// changes (off until he turns it on: it downloads her eyes' projector first, ≈ 990 MB).</summary>
    public bool EyesOn { get; set; }
    /// <summary>0.24: how often she glances (1 or 2 minutes).</summary>
    public int EyesEveryMinutes { get; set; } = 2;
    /// <summary>0.24: «وقّفي عيونك» until then (null = not paused). Set by the engine (the page's pause buttons).</summary>
    public DateTimeOffset? EyesPausedUntil { get; set; }
    /// <summary>0.24: programs she never looks at, by name (lower case, no ".exe"), besides the fixed rules.</summary>
    public IReadOnlyList<string> EyesBlockedApps { get; set; } = [];
    /// <summary>0.24: the OpenRouter model with vision used only when he asks «شو عالشاشة؟ أونلاين» (null = none set).</summary>
    public string? EyesOnlineModel { get; set; }
    /// <summary>0.27 «هيرمز: شغّال / موقّف» (spec §10, lesson 15-14): the kill switch. Off: no research run starts and a running
    /// one is stopped within 2 s. Written only by the «هيرمز» page's own op — never her brain, the chat or the door.</summary>
    public bool HermesEnabled { get; set; } = true;
    /// <summary>0.27 «حصة هيرمز باليوم» (spec §7): the Hermes requests a UTC day may use (5–50).</summary>
    public int HermesDailyBudget { get; set; } = 25;
    /// <summary>2د «مين أول بالبحث»: false = online first (today's order); true = her big local brain first, online after it.</summary>
    public bool ResearchLocalFirst { get; set; }
    /// <summary>0.30 «بتوصلني من برا»: he may write to her from Telegram and she may write to him there (through Hermes). Off until
    /// he turns it on; written only by the «هيرمز» page's own op.</summary>
    public bool ReachEnabled { get; set; }
    /// <summary>2د «اجتماع القادة»: the weekly meeting of her department leaders, when he is away and she is on the charger.</summary>
    public bool MeetingOn { get; set; } = true;
    /// <summary>2د: the meeting's day, <see cref="DayOfWeek"/> numbering (0 = Sunday … 6 = Saturday); 5 = Friday.</summary>
    public int MeetingDay { get; set; } = 5;
    /// <summary>Hermes' own switch comes first: with it off nothing reaches her or leaves her. 0.32: «محلي فقط» closes it too.</summary>
    public bool ReachOn() => ReachEnabled && HermesEnabled && MindEnabled && !MindLocalOnly;
}
