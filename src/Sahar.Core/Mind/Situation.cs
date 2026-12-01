namespace Sahar.Core.Mind;

/// <summary>
/// What she knows of the moment (spec §3.9), sent with every turn. Built by the engine (stream C: <c>Situation.From</c>
/// rules). NEVER: window titles, clipboard, screen, file names, URLs, notification text, other people's names.
/// <see cref="App"/> only with «علّق على شغلك» on and the app not blocked; <see cref="MusicTitle"/> only with the
/// music learning source on. 0.22 (heart §6): <see cref="Feelings"/> (was the fixed «calm» mood) is her heart in one
/// line — the strongest two feelings, the mood, the highest need; <see cref="Topic"/> what her heart proposes for an
/// initiative line (ask | welcome | share | check-in), else null. 0.24 (Mark I-b): <see cref="Seen"/> — what her eyes saw him
/// doing, in coarse words («شايفته عم يبرمج من 45 دقيقة»), only on her own initiative turns (which stay local) and only with
/// «عيوني» on: never a note, a title or anything read off the screen, and never in a turn that may go online.
/// 0.26.1 (#3): <see cref="DiaryNotesToday"/> — HOW MANY notes she wrote in her diary today, the number only (the diary is
/// private: never a note's text, title or family), so she does not deny writing; it goes to both brains.
/// </summary>
public sealed record Situation(
    string LocalTime, string Weekday,
    string? NextPrayer = null, int? PrayerInMinutes = null,
    int? TimerMinutesLeft = null, bool Hushed = false,
    string? App = null, int? AppMinutes = null,
    bool MusicPlaying = false, string? MusicTitle = null,
    int ClaudeWorking = 0, int ClaudeWaiting = 0,
    string? Weather = null, string Battery = "ok", string Feelings = "هادية", int HerLinesToday = 0, string? Topic = null,
    string? Seen = null, int DiaryNotesToday = 0);
