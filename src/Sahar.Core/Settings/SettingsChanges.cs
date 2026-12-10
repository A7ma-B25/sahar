namespace Sahar.Core.Settings;

/// <summary>
/// What changed between two settings, by group (plan 0.10c Task 2): the engine's settings reload applies only these
/// and logs their names (never values). Groups, in order: size, activity, address (name, gender), menu (items, header,
/// opening, place, light/dark), stars, life (comments, mood, play), prayer, weather, shortcut, quran, activities (0.13), mind (0.14), capture (0.15).
/// </summary>
public static class SettingsChanges
{
    public static IReadOnlyList<string> Between(SaharSettings a, SaharSettings b)
    {
        var list = new List<string>();
        if (a.Size != b.Size) list.Add("size");
        if (a.Activity != b.Activity) list.Add("activity");
        if (a.UserName != b.UserName || a.UserGender != b.UserGender || a.HelloDone != b.HelloDone) list.Add("address");
        if (!SameItems(a.MenuItems, b.MenuItems) || a.MenuHeader != b.MenuHeader || a.MenuOpen != b.MenuOpen
            || a.MenuPlace != b.MenuPlace || a.Appearance != b.Appearance) list.Add("menu");
        if (a.InnerStars != b.InnerStars) list.Add("stars");
        if (a.AwarenessEnabled != b.AwarenessEnabled || a.AutoMood != b.AutoMood || a.PlaysAlone != b.PlaysAlone) list.Add("life");
        if (a.PrayerCity != b.PrayerCity || a.PrayerLatitude != b.PrayerLatitude || a.PrayerLongitude != b.PrayerLongitude
            || a.PrayerMethod != b.PrayerMethod || a.PrayerHanafiAsr != b.PrayerHanafiAsr || a.PrayerReminderOn != b.PrayerReminderOn
            || a.PrayerReminderMinutes != b.PrayerReminderMinutes) list.Add("prayer");
        if (a.WeatherEnabled != b.WeatherEnabled || a.WeatherCity != b.WeatherCity || a.WeatherLatitude != b.WeatherLatitude
            || a.WeatherLongitude != b.WeatherLongitude) list.Add("weather");
        if (a.MenuShortcut != b.MenuShortcut) list.Add("shortcut");
        if (a.QuranReciter != b.QuranReciter) list.Add("quran");
        if (a.ActMusic != b.ActMusic || a.ActWeather != b.ActWeather || a.ActClaude != b.ActClaude || a.ActShelf != b.ActShelf
            || a.ActSystem != b.ActSystem || a.ActMicCam != b.ActMicCam || a.ActCopy != b.ActCopy || a.ActAway != b.ActAway
            || a.ActScreenTime != b.ActScreenTime || a.LyricsEnabled != b.LyricsEnabled || a.LyricsConsented != b.LyricsConsented
            || a.MusicPausedKeep != b.MusicPausedKeep || a.ShelfScreenshots != b.ShelfScreenshots) list.Add("activities");
        if (a.MindEnabled != b.MindEnabled || a.MindUnloadMinutes != b.MindUnloadMinutes || a.MindInitiative != b.MindInitiative
            || a.MindSelfActions != b.MindSelfActions || a.MindTrustTime != b.MindTrustTime || a.MindTrustMusic != b.MindTrustMusic
            || a.MindTrustPlay != b.MindTrustPlay || a.MindTrustNotes != b.MindTrustNotes || a.MindVoice != b.MindVoice || a.MindBackend != b.MindBackend
            || a.MindUseGpu != b.MindUseGpu || a.MindLearnChats != b.MindLearnChats || a.MindLearnImports != b.MindLearnImports
            || a.MindLearnExamples != b.MindLearnExamples || a.MindLearnMusic != b.MindLearnMusic
            || a.MindEpisodeDays != b.MindEpisodeDays || a.MindLocalOnly != b.MindLocalOnly || a.MindWebUnderLocalOnly != b.MindWebUnderLocalOnly || a.MindOnlineConsent != b.MindOnlineConsent
            || !SameItems(a.MindOnlineChain, b.MindOnlineChain) || a.MindGroqModel != b.MindGroqModel || a.MindOpenRouterModel != b.MindOpenRouterModel
            || a.MindCustomUrl != b.MindCustomUrl || a.MindCustomModel != b.MindCustomModel || a.MindChatBrain != b.MindChatBrain
            || !SameItems(a.MindOnlineKeys, b.MindOnlineKeys)) list.Add("mind");
        if (a.AllowCapture != b.AllowCapture) list.Add("capture");
        if (a.LinkLevel != b.LinkLevel || a.LinkTryUntil != b.LinkTryUntil) list.Add("link");   // 0.21 «باب Claude»
        if (a.VoiceWake != b.VoiceWake || a.VoiceHotkey != b.VoiceHotkey || a.VoiceMic != b.VoiceMic || a.VoiceFollow != b.VoiceFollow) list.Add("voice");   // 0.23 «صوتها»
        if (a.EyesOn != b.EyesOn || a.EyesEveryMinutes != b.EyesEveryMinutes || a.EyesPausedUntil != b.EyesPausedUntil
            || !SameItems(a.EyesBlockedApps, b.EyesBlockedApps) || a.EyesOnlineModel != b.EyesOnlineModel) list.Add("eyes");   // 0.24 «عيوني»
        if (a.HermesEnabled != b.HermesEnabled || a.HermesDailyBudget != b.HermesDailyBudget || a.ResearchLocalFirst != b.ResearchLocalFirst || a.ReachEnabled != b.ReachEnabled
            || a.MeetingOn != b.MeetingOn || a.MeetingDay != b.MeetingDay
            || a.MindLocalOnly != b.MindLocalOnly || a.MindWebUnderLocalOnly != b.MindWebUnderLocalOnly) list.Add("hermes");   // 0.27 «هيرمز»; 0.32: «محلي فقط» stops or frees the research
        return list;
    }

    private static bool SameItems(IReadOnlyList<string>? x, IReadOnlyList<string>? y) =>
        x is null ? y is null : y is not null && x.SequenceEqual(y);
}
