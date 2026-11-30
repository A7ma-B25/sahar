using System.Globalization;

namespace Sahar.Core.Life;

/// <summary>A day and month (his birthday: the year is never needed, so never asked).</summary>
public readonly record struct DayOfYear(int Month, int Day)
{
    /// <summary>"MM-DD" (settings), or null for anything that is not a real day (29 February is a real day).</summary>
    public static DayOfYear? Parse(string? s)
    {
        if (s is not { Length: 5 } || s[2] != '-' ||
            !int.TryParse(s.AsSpan(0, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var m) ||
            !int.TryParse(s.AsSpan(3, 2), NumberStyles.None, CultureInfo.InvariantCulture, out var d)) return null;
        return m is >= 1 and <= 12 && d >= 1 && d <= DateTime.DaysInMonth(2024, m) ? new DayOfYear(m, d) : null;
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Month:00}-{Day:00}");

    /// <summary>Is <paramref name="date"/> this day? (29 February falls on 28 February in a common year.)</summary>
    public bool Is(DateOnly date) =>
        date.Month == Month && (date.Day == Day || (Month == 2 && Day == 29 && !DateTime.IsLeapYear(date.Year) && date.Day == 28));
}

/// <summary>
/// 0.25 the owner's sheet E4 #91–98: the days that are his and hers. Ramadan and the two Eids by the Umm al-Qura
/// calendar (.NET's <see cref="UmAlQuraCalendar"/>: Saudi Arabia's official one; a moon sighting may differ by a day);
/// iftar at Maghrib and suhoor about 45 minutes before Fajr, from her own prayer times; New Year on 1 January; his
/// birthday (day and month, from «عنك»); a year (or more) since her first day with him. Pure.
/// </summary>
public static class Occasions
{
    private static readonly UmAlQuraCalendar Hijri = new();

    /// <summary>Suhoor: from 45 minutes before Fajr until Fajr.</summary>
    public static readonly TimeSpan SuhoorBeforeFajr = TimeSpan.FromMinutes(45);
    /// <summary>Iftar: from Maghrib for 40 minutes.</summary>
    public static readonly TimeSpan IftarFor = TimeSpan.FromMinutes(40);

    /// <summary>(Hijri month, day) of a Gregorian date; null outside the Umm al-Qura calendar's range (1900–2077).</summary>
    public static (int Month, int Day)? HijriOf(DateOnly d)
    {
        var dt = d.ToDateTime(TimeOnly.MinValue);
        if (dt < Hijri.MinSupportedDateTime || dt > Hijri.MaxSupportedDateTime) return null;
        return (Hijri.GetMonth(dt), Hijri.GetDayOfMonth(dt));
    }

    public static bool IsRamadan(DateOnly d) => HijriOf(d) is (9, _);

    /// <summary>Eid al-Fitr (1–3 Shawwal) or Eid al-Adha (10–13 Dhu al-Hijja).</summary>
    public static bool IsEid(DateOnly d) => HijriOf(d) is (10, >= 1 and <= 3) or (12, >= 10 and <= 13);

    public static bool IsNewYear(DateOnly d) => d is { Month: 1, Day: 1 };

    /// <summary>Whole years together on this day (0 on other days and in the first year).</summary>
    public static int YearsTogether(DateOnly today, DateOnly? since)
    {
        if (since is not { } s || today <= s) return 0;
        int years = today.Year - s.Year;
        return new DayOfYear(s.Month, s.Day).Is(today) && years >= 1 ? years : 0;
    }

    /// <summary>Iftar time: Maghrib on a Ramadan day, for <see cref="IftarFor"/>.</summary>
    public static bool IsIftar(DateTimeOffset now, DateTimeOffset? maghrib) =>
        maghrib is { } m && IsRamadan(DateOnly.FromDateTime(m.Date)) && now >= m && now < m + IftarFor;

    /// <summary>Suhoor time: the last 45 minutes before Fajr of a Ramadan day.</summary>
    public static bool IsSuhoor(DateTimeOffset now, DateTimeOffset? fajr) =>
        fajr is { } f && IsRamadan(DateOnly.FromDateTime(f.Date)) && now >= f - SuhoorBeforeFajr && now < f;
}
