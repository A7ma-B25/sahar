using System.Globalization;
using System.Text;
using System.Text.Json;
using Sahar.Core.Activities;
using P = Sahar.Core.Prayer.Prayer;

namespace Sahar.Core.Life;

/// <summary>What is going on with him, for her life faces (sheet E3/E4). Prayer times are today's (null: no prayer city).</summary>
/// <param name="Active">He used the computer within the last minute (a moment never greets an empty room).</param>
/// <param name="Weather">The last forecast (null: her weather is off).</param>
/// <param name="RainSeenAt">When a forecast last said it was raining now (for the rainbow).</param>
/// <param name="Working">His continuous work right now (her routine's count).</param>
/// <param name="Birthday">His birthday from «عنك» (null: not given).</param>
/// <param name="Since">Her first day with him.</param>
/// <param name="ReminderToday">One of his own reminders is due later today («يوم مهم»).</param>
/// <param name="FirstHello">Her very first start (she is about to ask his name).</param>
public sealed record LifeNow(DateTimeOffset Now, bool Active, IReadOnlyDictionary<P, DateTimeOffset>? Prayer, Forecast? Weather,
    DateTimeOffset? RainSeenAt, LifeMedia Media, TimeSpan Working, DayOfYear? Birthday, DateOnly? Since, bool ReminderToday, bool FirstHello);

/// <summary>What plays in front of him. <paramref name="SongEnded"/>: music just stopped after playing a while (the
/// engine's edge, at most once in 10 minutes). <paramref name="Reading"/>: her eyes saw reading or study lately.</summary>
public sealed record LifeMedia(bool Video, bool Game, bool Podcast, bool Reading, bool SongEnded)
{
    public static LifeMedia None { get; } = new(false, false, false, false, false);
}

/// <summary>Sheet E3 #71: is what plays a podcast? By its words (title, artist, album) or a podcast app — read in
/// memory only, never logged or kept.</summary>
public static class PodcastHint
{
    private static readonly string[] Words = ["podcast", "بودكاست", "بودكاستر", "episode", "حلقة", "الحلقة", "ep."];
    private static readonly string[] Apps = ["podcast", "pocketcasts", "castbox", "podbean", "overcast"];

    public static bool Is(string? title, string? artist, string? album, string? app)
    {
        foreach (var t in new[] { title, artist, album })
            if (t is { Length: > 0 })
                foreach (var w in Words)
                    if (t.Contains(w, StringComparison.OrdinalIgnoreCase)) return true;
        if (app is { Length: > 0 })
            foreach (var a in Apps)
                if (app.Contains(a, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}

/// <summary>A face to show: for <see cref="Seconds"/> (0 = while it stays true), with a heart event (null = none).</summary>
public sealed record LifeFace(string Key, float Seconds, string? Heart = null)
{
    public bool Sticky => Seconds <= 0;
}

/// <summary>
/// 0.25 «حياتها»: when her life faces show (the owner's sheets E3 #51–59, 61–75 and E4 #91–99). Occasions, the time of
/// day and the weather are moments — each at most once a day (<see cref="FaceDiary"/>), and only while he is at the
/// computer; what plays in front of him (a video, a game, a podcast, reading) is her face while it lasts. Events (the
/// brain's faces) always come first; this is only what she shows when nothing else does. Pure.
/// </summary>
public static class LifeFaces
{
    public const float OccasionSeconds = 12f, MomentSeconds = 8f, SongEndedSeconds = 4f, HelloSeconds = 10f;
    public const string HeartEvent = "occasion";

    /// <summary>Every key this can return (each one of her expressions).</summary>
    public static readonly string[] Keys =
    [
        "first-hello", "birthday", "eid", "one-year", "new-year", "ramadan", "big-day", "suhoor", "iftar",
        "midnight", "friday", "week-start", "morning", "noon", "asr", "maghrib", "weekend", "work-hour",
        "storm", "snow", "windy", "freezing", "heat", "rainbow", "sunny", "cloudy",
        "song-ended", "watching", "gaming", "podcast", "reading",
    ];

    /// <summary>Sheet #72/#73 (a sad song, an upbeat one): no signal tells a song's mood — in the catalogue and the show only.</summary>
    public static readonly string[] ShowOnly = ["sad-song", "upbeat-song"];

    public static LifeFace? Pick(LifeNow n, FaceDiary diary)
    {
        var today = DateOnly.FromDateTime(n.Now.Date);
        bool Fresh(string key) => !diary.Shown(key, today);

        if (n.FirstHello && !diary.Ever("first-hello")) return new("first-hello", HelloSeconds, HeartEvent);

        if (n.Active)
        {
            // The days that are his and hers (E4 #91–98): once a day each, the first time he is here.
            if (n.Birthday is { } b && b.Is(today) && Fresh("birthday")) return new("birthday", OccasionSeconds, HeartEvent);
            if (Occasions.IsEid(today) && Fresh("eid")) return new("eid", OccasionSeconds, HeartEvent);
            if (Occasions.YearsTogether(today, n.Since) > 0 && Fresh("one-year")) return new("one-year", OccasionSeconds, HeartEvent);
            if (Occasions.IsNewYear(today) && Fresh("new-year")) return new("new-year", OccasionSeconds, HeartEvent);
            var prayer = n.Prayer;
            DateTimeOffset? At(P p) => prayer is not null && prayer.TryGetValue(p, out var t) ? t : null;
            if (Occasions.IsSuhoor(n.Now, At(P.Fajr)) && Fresh("suhoor")) return new("suhoor", OccasionSeconds, HeartEvent);
            if (Occasions.IsIftar(n.Now, At(P.Maghrib)) && Fresh("iftar")) return new("iftar", OccasionSeconds, HeartEvent);
            if (Occasions.IsRamadan(today) && n.Now.Hour >= 5 && Fresh("ramadan")) return new("ramadan", OccasionSeconds, HeartEvent);
            if (n.ReminderToday && Fresh("big-day")) return new("big-day", OccasionSeconds);

            // The time of day (E3 #51–58), with her prayer times when she has them.
            if (TimeOfDay(n, At) is { } time && Fresh(time)) return new(time, MomentSeconds);
            // An hour of work in a row (E3 #59): proud of him, once a day (the two-hour break is #60, her routine's).
            if (n.Working >= TimeSpan.FromHours(1) && n.Working < Routine.BreakAfter && Fresh("work-hour")) return new("work-hour", MomentSeconds);
            // The weather (E3 #61–68), once a day per kind.
            if (n.Weather is { } f && WeatherFace(f, n.RainSeenAt, n.Now) is { } w && Fresh(w)) return new(w, MomentSeconds);
        }

        // What plays in front of him (E3 #69–75): the song ending is a moment, the rest last while they play.
        if (n.Media.SongEnded) return new("song-ended", SongEndedSeconds);
        if (n.Media.Video) return new("watching", 0);
        if (n.Media.Game) return new("gaming", 0);
        if (n.Media.Podcast) return new("podcast", 0);
        if (n.Media.Reading) return new("reading", 0);
        return null;
    }

    /// <summary>E3 #51–58: midnight (00:00–00:30), the morning (05:00–11:00: Friday's, the week's start on Sunday, or
    /// «صباح الخير»), noon, asr and maghrib (their prayer time and the half hour after it, or 12:00, 15:30 and 18:00
    /// without a prayer city), and the weekend's eve (Thursday from 16:00).</summary>
    public static string? TimeOfDay(LifeNow n, Func<P, DateTimeOffset?> at)
    {
        var now = n.Now;
        var day = now.Date;
        bool Within(DateTimeOffset? start, TimeSpan fallback) =>
            (start ?? new DateTimeOffset(day + fallback, now.Offset)) is var s && now >= s && now < s + TimeSpan.FromMinutes(30);
        if (now.Hour == 0 && now.Minute < 30) return "midnight";
        if (now.Hour is >= 5 and < 11)
            return now.DayOfWeek switch { DayOfWeek.Friday => "friday", DayOfWeek.Sunday => "week-start", _ => "morning" };
        if (Within(at(P.Dhuhr), new TimeSpan(12, 0, 0))) return "noon";
        if (Within(at(P.Asr), new TimeSpan(15, 30, 0))) return "asr";
        if (Within(at(P.Maghrib), new TimeSpan(18, 0, 0))) return "maghrib";
        if (now.DayOfWeek == DayOfWeek.Thursday && now.Hour >= 16) return "weekend";
        return null;
    }

    /// <summary>E3 #61–68 from the forecast (WMO codes): a storm (95–99), snow (71–77, 85–86), strong wind (gusts ≥ 40 km/h
    /// this hour), freezing (≤ 3 °C now), heat (≥ 35 °C now, or a 38 °C day after noon), a rainbow (clear now, rain within
    /// the last 2 h, in daylight), sunny (clear, 07–18), cloudy (2–3, fog).</summary>
    public static string? WeatherFace(Forecast f, DateTimeOffset? rainSeenAt, DateTimeOffset now)
    {
        int code = f.CodeNow;
        double gust = f.Hours.Count > 0 ? f.Hours[0].Gusts : 0;
        bool day = now.Hour is >= 7 and < 18;
        if (code is >= 95 and <= 99) return "storm";
        if (code is >= 71 and <= 77 or 85 or 86) return "snow";
        if (gust >= WindGustKmh) return "windy";
        if (f.TempNow <= FreezingC) return "freezing";
        if (f.TempNow >= HotC || (f.TodayMax >= WeatherAlerts.HeatC && now.Hour >= 12)) return "heat";
        if (code <= 2 && day && rainSeenAt is { } r && now - r >= TimeSpan.Zero && now - r <= TimeSpan.FromHours(2)) return "rainbow";
        if (code <= 1 && day) return "sunny";
        if (code is 2 or 3 or 45 or 48) return "cloudy";
        return null;
    }

    public const double WindGustKmh = 40, FreezingC = 3, HotC = 35;

    /// <summary>A rain code now (drizzle, rain, showers) — remembered by the engine for the rainbow.</summary>
    public static bool Raining(int code) => code is >= 51 and <= 67 or >= 80 and <= 82;
}

/// <summary>
/// Which life faces she showed today (each at most once a day), the ones shown once ever (her first hello), and her
/// first day with him. Kept in <c>faces.json</c>: keys and dates only.
/// </summary>
public sealed class FaceDiary
{
    private DateOnly _day;
    private readonly HashSet<string> _today = new(StringComparer.Ordinal);
    private readonly HashSet<string> _ever = new(StringComparer.Ordinal);

    public DateOnly? Since { get; set; }

    public bool Shown(string key, DateOnly day) => day == _day && _today.Contains(key);
    public bool Ever(string key) => _ever.Contains(key);

    public void Mark(string key, DateOnly day)
    {
        if (day != _day) { _day = day; _today.Clear(); }
        _today.Add(key);
        if (key == "first-hello") _ever.Add(key);
    }

    public string ToJson()
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteNumber("version", 1);
            w.WriteString("day", _day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            w.WriteStartArray("today");
            foreach (var k in _today.Order(StringComparer.Ordinal)) w.WriteStringValue(k);
            w.WriteEndArray();
            w.WriteStartArray("ever");
            foreach (var k in _ever.Order(StringComparer.Ordinal)) w.WriteStringValue(k);
            w.WriteEndArray();
            if (Since is { } s) w.WriteString("since", s.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    /// <summary>A diary from faces.json; a missing or bad file is an empty diary (only known keys are kept).</summary>
    public static FaceDiary FromJson(string? json)
    {
        var d = new FaceDiary();
        if (string.IsNullOrWhiteSpace(json)) return d;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            if (root.ValueKind != JsonValueKind.Object) return d;
            static DateOnly? Date(JsonElement r, string name) =>
                r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String &&
                DateOnly.TryParseExact(v.GetString(), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var x) ? x : null;
            void Read(string name, HashSet<string> into)
            {
                if (!root.TryGetProperty(name, out var arr) || arr.ValueKind != JsonValueKind.Array) return;
                foreach (var e in arr.EnumerateArray())
                    if (e.ValueKind == JsonValueKind.String && e.GetString() is { } k && Array.IndexOf(LifeFaces.Keys, k) >= 0) into.Add(k);
            }
            if (Date(root, "day") is { } day) { d._day = day; Read("today", d._today); }
            Read("ever", d._ever);
            d.Since = Date(root, "since");
        }
        catch (JsonException) { }
        return d;
    }
}
