namespace Sahar.Core.Mind.Eyes;

/// <summary>The moment the engine asks «may she look now?» (its senses, his settings). <see cref="FrontApp"/> is the
/// front program's name (no title); <see cref="Ready"/>: her eyes can see (the projector is there, her brain fits it).</summary>
public sealed record EyeMoment(DateTimeOffset Now)
{
    public bool On { get; init; }
    public bool Ready { get; init; } = true;
    public DateTimeOffset? PausedUntil { get; init; }
    public int EveryMinutes { get; init; } = 2;
    public bool BatterySaver { get; init; }
    public bool OnBattery { get; init; }
    public bool Fullscreen { get; init; }
    public bool Video { get; init; }
    public bool Away { get; init; }
    public bool Locked { get; init; }
    /// <summary>Her brain is in the middle of something for him (a chat turn, a deep look).</summary>
    public bool Busy { get; init; }
    public string? FrontApp { get; init; }
    public DateTimeOffset FrontSince { get; init; }
}

/// <summary>Look now (and why: first | interval | app), or not (the reason code; never a title).</summary>
public readonly record struct EyeStep(bool Look, string Reason);

/// <summary>
/// 0.24 Mark I-b «نظرة كل 1–2 دقيقة، ولما يتغيّر البرنامج الأمامي» (spec §10.3), with the cost kept low: never while she is
/// off, paused, locked, he is away, on battery saver, in fullscreen (games, films), while a video plays or while her brain
/// is busy for him; a new front app is looked at once it stayed 8 s, never sooner than 45 s after the last look; on
/// battery (without the saver) she looks half as often and not on every app change. Pure; the clock comes from outside.
/// </summary>
public sealed class EyeSchedule
{
    public static readonly TimeSpan Settle = TimeSpan.FromSeconds(8);
    public static readonly TimeSpan MinGap = TimeSpan.FromSeconds(45);

    public DateTimeOffset? LastLook { get; private set; }
    public string? LastApp { get; private set; }

    /// <summary>His choice, kept to 1 or 2 minutes.</summary>
    public static int Every(int minutes) => minutes <= 1 ? 1 : 2;

    public EyeStep Decide(EyeMoment m)
    {
        if (!m.On) return No("off");
        if (!m.Ready) return No("no-eyes");
        if (m.PausedUntil is { } until && until > m.Now) return No("paused");
        if (m.Locked) return No("locked");
        if (m.Away) return No("away");
        if (m.BatterySaver) return No("battery-saver");
        if (m.Fullscreen) return No("fullscreen");
        if (m.Video) return No("video");
        if (m.Busy) return No("busy");
        if (m.FrontApp is not { Length: > 0 } app) return No("no-window");
        bool settled = m.Now - m.FrontSince >= Settle;
        if (LastLook is not { } last) return settled ? new(true, "first") : No("settling");
        var every = TimeSpan.FromMinutes(Every(m.EveryMinutes) * (m.OnBattery ? 2 : 1));
        if (!m.OnBattery && !string.Equals(app, LastApp, StringComparison.OrdinalIgnoreCase))
        {
            if (!settled) return No("settling");
            if (m.Now - last < MinGap) return No("gap");
            return new(true, "app");
        }
        return m.Now - last >= every ? new(true, "interval") : No("wait");
    }

    /// <summary>A look was sent for <paramref name="app"/>.</summary>
    public void Looked(DateTimeOffset now, string? app) => (LastLook, LastApp) = (now, app);

    /// <summary>The rules said no for <paramref name="app"/>: it counts as seen (not checked again every tick).</summary>
    public void Refused(DateTimeOffset now, string? app) => (LastLook, LastApp) = (now, app);

    private static EyeStep No(string reason) => new(false, reason);
}
