namespace Sahar.Core.Mind.Life;

/// <summary>What the engine sees each minute when it asks whether her inner life may run (0.26, spec §4.1–§4.2).
/// <paramref name="Now"/> is local wall-clock time; days are its local date.</summary>
public sealed record LifeMoment(
    DateTimeOffset Now, bool OnBattery, int BatteryPercent, bool Fullscreen, bool Video, bool CallActive, bool Locked,
    bool MindBusy, DateOnly? LastJournalDay, int NotesToday, string? LastNoteFamily);

/// <summary>Which diary job is due now.</summary>
public enum LifeJob { None, Journal, CatchUp }

/// <summary>
/// Pure rules for her inner life (0.26): it runs only on the charger or above 50% battery, and never while he is in a
/// fullscreen app, a video, a call, a locked session, or a chat turn. The diary is due once a day after 21:00; a missed
/// night is caught up only for yesterday, before 21:00 today — never a backlog.
/// </summary>
public static class LifeSchedule
{
    public const int JournalHour = 21;
    public const int MinBatteryPercent = 50;
    public const int NotesPerDay = 3;
    public const float NoteAt = 0.7f;

    public static DateOnly Today(DateTimeOffset now) => DateOnly.FromDateTime(now.DateTime);

    public static bool MayRun(LifeMoment m) =>
        (!m.OnBattery || m.BatteryPercent > MinBatteryPercent)
        && !m.Fullscreen && !m.Video && !m.CallActive && !m.Locked && !m.MindBusy;

    public static LifeJob Due(LifeMoment m)
    {
        var today = Today(m.Now);
        if (m.Now.Hour >= JournalHour) return m.LastJournalDay == today ? LifeJob.None : LifeJob.Journal;
        // Before 21:00: only yesterday, and only when it is missing (a first-ever day has nothing to catch up).
        return m.LastJournalDay is { } last && last < today.AddDays(-1) ? LifeJob.CatchUp : LifeJob.None;
    }

    /// <summary>The day a job writes: today for the evening entry, yesterday for a catch-up.</summary>
    public static DateOnly DayFor(LifeJob job, DateTimeOffset now) =>
        job == LifeJob.CatchUp ? Today(now).AddDays(-1) : Today(now);

    /// <summary>A short note on a strong moment: at most 3 a day, at or above 0.7, never the same family twice in a row.</summary>
    public static bool NoteWorthy(LifeMoment m, string family, float value) =>
        value >= NoteAt && m.NotesToday < NotesPerDay && family != m.LastNoteFamily;
}
