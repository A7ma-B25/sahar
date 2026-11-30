using Sahar.Core.Activities;
using Sahar.Core.Expressions;
using Sahar.Core.Life;
using P = Sahar.Core.Prayer.Prayer;

namespace Sahar.Core.Tests.Life;

/// <summary>0.25 «حياتها»: when her life faces (the owner's sheets E3 #51–75, E4 #91–99) show.</summary>
public sealed class LifeFacesTests
{
    private static readonly TimeSpan Riyadh = TimeSpan.FromHours(3);
    private static DateTimeOffset At(int y, int mo, int d, int h, int mi = 0) => new(y, mo, d, h, mi, 0, Riyadh);

    private static LifeNow Now(DateTimeOffset now, bool active = true, IReadOnlyDictionary<P, DateTimeOffset>? prayer = null,
        Forecast? weather = null, DateTimeOffset? rain = null, LifeMedia? media = null, TimeSpan working = default,
        DayOfYear? birthday = null, DateOnly? since = null, bool reminder = false, bool first = false) =>
        new(now, active, prayer, weather, rain, media ?? LifeMedia.None, working, birthday, since, reminder, first);

    private static Forecast Weather(int code, double temp, double gust = 10, double max = 25) =>
        new(temp, code, [new HourCast(At(2026, 11, 30, 12), temp, code, 0, gust)], max, temp - 8, null, At(2026, 11, 30, 12));

    // ---- the calendar ----

    [Fact]
    public void Ramadan_And_Eids_AreUmmAlQura()
    {
        Assert.False(Occasions.IsRamadan(new DateOnly(2026, 2, 17)));
        Assert.True(Occasions.IsRamadan(new DateOnly(2026, 2, 18)));    // 1 Ramadan 1447
        Assert.True(Occasions.IsRamadan(new DateOnly(2026, 3, 19)));    // its last day
        Assert.False(Occasions.IsRamadan(new DateOnly(2026, 3, 20)));
        Assert.True(Occasions.IsEid(new DateOnly(2026, 3, 20)));        // 1 Shawwal 1447: Eid al-Fitr
        Assert.True(Occasions.IsEid(new DateOnly(2026, 3, 22)));
        Assert.False(Occasions.IsEid(new DateOnly(2026, 3, 23)));
        Assert.True(Occasions.IsEid(new DateOnly(2026, 5, 27)));        // 10 Dhu al-Hijja 1447: Eid al-Adha
        Assert.True(Occasions.IsEid(new DateOnly(2026, 5, 30)));
        Assert.False(Occasions.IsEid(new DateOnly(2026, 5, 26)));       // Arafah
        Assert.Equal((9, 1), Occasions.HijriOf(new DateOnly(2026, 2, 18)));
        Assert.Null(Occasions.HijriOf(new DateOnly(2090, 1, 1)));       // outside the table: no occasion, no crash
        Assert.False(Occasions.IsRamadan(new DateOnly(2090, 1, 1)));
    }

    [Fact]
    public void Iftar_IsMaghrib_And_Suhoor_Is45MinutesBeforeFajr_OnRamadanDays()
    {
        var maghrib = At(2026, 3, 1, 18, 5);
        Assert.True(Occasions.IsIftar(maghrib, maghrib));
        Assert.True(Occasions.IsIftar(maghrib.AddMinutes(39), maghrib));
        Assert.False(Occasions.IsIftar(maghrib.AddMinutes(-1), maghrib));
        Assert.False(Occasions.IsIftar(maghrib.AddMinutes(40), maghrib));
        Assert.False(Occasions.IsIftar(At(2026, 4, 1, 18, 30), At(2026, 4, 1, 18, 30)));   // not Ramadan
        var fajr = At(2026, 3, 2, 5, 0);
        Assert.False(Occasions.IsSuhoor(fajr.AddMinutes(-46), fajr));
        Assert.True(Occasions.IsSuhoor(fajr.AddMinutes(-45), fajr));
        Assert.True(Occasions.IsSuhoor(fajr.AddMinutes(-1), fajr));
        Assert.False(Occasions.IsSuhoor(fajr, fajr));
        Assert.False(Occasions.IsIftar(maghrib, null));
    }

    [Fact]
    public void Birthday_DayAndMonth_Feb29FallsOn28InCommonYears()
    {
        Assert.Equal(new DayOfYear(4, 7), DayOfYear.Parse("04-07"));
        Assert.Equal("04-07", new DayOfYear(4, 7).ToString());
        Assert.Null(DayOfYear.Parse("13-01"));
        Assert.Null(DayOfYear.Parse("02-30"));
        Assert.Null(DayOfYear.Parse("4-7"));
        Assert.Null(DayOfYear.Parse(""));
        Assert.Null(DayOfYear.Parse(null));
        Assert.NotNull(DayOfYear.Parse("02-29"));
        Assert.True(new DayOfYear(2, 29).Is(new DateOnly(2027, 2, 28)));
        Assert.False(new DayOfYear(2, 29).Is(new DateOnly(2028, 2, 28)));
        Assert.True(new DayOfYear(2, 29).Is(new DateOnly(2028, 2, 29)));
    }

    [Fact]
    public void YearsTogether_OnlyOnTheDay_FromTheFirstYear()
    {
        var since = new DateOnly(2026, 11, 30);
        Assert.Equal(0, Occasions.YearsTogether(since, since));
        Assert.Equal(0, Occasions.YearsTogether(new DateOnly(2027, 11, 29), since));
        Assert.Equal(1, Occasions.YearsTogether(new DateOnly(2027, 11, 30), since));
        Assert.Equal(2, Occasions.YearsTogether(new DateOnly(2028, 11, 30), since));
        Assert.Equal(0, Occasions.YearsTogether(new DateOnly(2027, 11, 30), null));
    }

    // ---- the faces ----

    [Fact]
    public void EveryKey_IsOneOfHerExpressions_AndTheShowOnlyOnesToo()
    {
        foreach (var k in LifeFaces.Keys.Concat(LifeFaces.ShowOnly)) ExpressionCatalog.Get(k);
        Assert.Equal(31, LifeFaces.Keys.Length);
        Assert.Empty(LifeFaces.Keys.Intersect(LifeFaces.ShowOnly));
        // Every one of the 33 sheet faces is either wired or show-only.
        Assert.Equal(ExpressionCatalog.All.Where(e => e.Id >= 53).Select(e => e.Key).Order(), LifeFaces.Keys.Concat(LifeFaces.ShowOnly).Order());
    }

    [Fact]
    public void FirstHello_OnceEver()
    {
        var d = new FaceDiary();
        var f = LifeFaces.Pick(Now(At(2026, 11, 30, 14), first: true), d)!;
        Assert.Equal(("first-hello", LifeFaces.HeartEvent), (f.Key, f.Heart));
        d.Mark("first-hello", new DateOnly(2026, 11, 30));
        Assert.NotEqual("first-hello", LifeFaces.Pick(Now(At(2026, 12, 2, 14), first: true), d)?.Key);
    }

    [Fact]
    public void Occasions_OncePerDay_WithJoyAndLove()
    {
        var d = new FaceDiary();
        var day = At(2026, 3, 20, 14);   // Eid al-Fitr
        var f = LifeFaces.Pick(Now(day), d)!;
        Assert.Equal(("eid", LifeFaces.OccasionSeconds, "occasion"), (f.Key, f.Seconds, f.Heart));
        d.Mark("eid", DateOnly.FromDateTime(day.Date));
        Assert.NotEqual("eid", LifeFaces.Pick(Now(day.AddHours(3)), d)?.Key);
        Assert.Equal("eid", LifeFaces.Pick(Now(day.AddDays(1)), d)?.Key);   // a new day: again
        var heart = Sahar.Core.Heart.Appraisal.Default.For("occasion");
        Assert.Contains(heart, x => x.Feeling == Sahar.Core.Heart.Feeling.Joy && x.Value > 0);
        Assert.Contains(heart, x => x.Feeling == Sahar.Core.Heart.Feeling.Love && x.Value > 0);
    }

    [Fact]
    public void Birthday_Beats_Eid_AndNothingShowsWhileHeIsAway()
    {
        var d = new FaceDiary();
        var day = At(2026, 3, 20, 14);
        Assert.Equal("birthday", LifeFaces.Pick(Now(day, birthday: new DayOfYear(3, 20)), d)?.Key);
        Assert.Null(LifeFaces.Pick(Now(day, active: false, birthday: new DayOfYear(3, 20)), d));
        Assert.Equal("one-year", LifeFaces.Pick(Now(At(2027, 11, 30, 10), since: new DateOnly(2026, 11, 30)), d)?.Key);
        Assert.Equal("new-year", LifeFaces.Pick(Now(At(2027, 1, 1, 10)), d)?.Key);
        Assert.Equal("big-day", LifeFaces.Pick(Now(At(2026, 12, 2, 13), reminder: true), d)?.Key);
    }

    [Fact]
    public void Ramadan_Iftar_Suhoor()
    {
        var d = new FaceDiary();
        var prayer = new Dictionary<P, DateTimeOffset> { [P.Fajr] = At(2026, 3, 2, 4, 50), [P.Dhuhr] = At(2026, 3, 2, 12, 10), [P.Asr] = At(2026, 3, 2, 15, 30), [P.Maghrib] = At(2026, 3, 2, 18, 5) };
        Assert.Equal("suhoor", LifeFaces.Pick(Now(At(2026, 3, 2, 4, 20), prayer: prayer), d)?.Key);
        Assert.Equal("ramadan", LifeFaces.Pick(Now(At(2026, 3, 2, 9), prayer: prayer), d)?.Key);
        d.Mark("ramadan", new DateOnly(2026, 3, 2));
        Assert.Equal("iftar", LifeFaces.Pick(Now(At(2026, 3, 2, 18, 6), prayer: prayer), d)?.Key);
        Assert.Equal("maghrib", LifeFaces.Pick(Now(At(2026, 3, 2, 18, 6), prayer: prayer), Marked(d, "iftar", new DateOnly(2026, 3, 2)))?.Key);
    }

    private static FaceDiary Marked(FaceDiary d, string key, DateOnly day) { d.Mark(key, day); return d; }

    [Theory]
    [InlineData(2026, 12, 1, 0, 10, "midnight")]
    [InlineData(2026, 12, 1, 8, 0, "morning")]      // a Tuesday
    [InlineData(2026, 12, 4, 8, 0, "friday")]
    [InlineData(2026, 12, 6, 8, 0, "week-start")]   // Sunday: the week starts (Syria, Saudi)
    [InlineData(2026, 12, 1, 12, 15, "noon")]
    [InlineData(2026, 12, 1, 15, 40, "asr")]
    [InlineData(2026, 12, 1, 18, 10, "maghrib")]
    [InlineData(2026, 12, 3, 17, 0, "weekend")]     // Thursday evening
    [InlineData(2026, 12, 1, 13, 0, null)]
    [InlineData(2026, 12, 1, 22, 0, null)]
    public void TimeOfDay_WithoutAPrayerCity(int y, int mo, int d, int h, int mi, string? want) =>
        Assert.Equal(want, LifeFaces.Pick(Now(At(y, mo, d, h, mi)), new FaceDiary())?.Key);

    [Fact]
    public void TimeOfDay_FollowsHerPrayerTimes()
    {
        var prayer = new Dictionary<P, DateTimeOffset> { [P.Dhuhr] = At(2026, 12, 1, 11, 40), [P.Asr] = At(2026, 12, 1, 14, 45), [P.Maghrib] = At(2026, 12, 1, 17, 10) };
        Assert.Equal("noon", LifeFaces.Pick(Now(At(2026, 12, 1, 11, 45), prayer: prayer), new FaceDiary())?.Key);
        Assert.Equal("asr", LifeFaces.Pick(Now(At(2026, 12, 1, 14, 50), prayer: prayer), new FaceDiary())?.Key);
        Assert.Equal("maghrib", LifeFaces.Pick(Now(At(2026, 12, 1, 17, 20), prayer: prayer), new FaceDiary())?.Key);
        Assert.Null(LifeFaces.Pick(Now(At(2026, 12, 1, 12, 15), prayer: prayer), new FaceDiary()));   // its window passed
    }

    [Fact]
    public void AnHourOfWork_ProudOncePerDay()
    {
        var d = new FaceDiary();
        var t = At(2026, 12, 1, 13, 0);
        Assert.Null(LifeFaces.Pick(Now(t, working: TimeSpan.FromMinutes(59)), d));
        Assert.Equal("work-hour", LifeFaces.Pick(Now(t, working: TimeSpan.FromMinutes(61)), d)?.Key);
        d.Mark("work-hour", DateOnly.FromDateTime(t.Date));
        Assert.Null(LifeFaces.Pick(Now(t, working: TimeSpan.FromMinutes(90)), d));
    }

    [Theory]
    [InlineData(95, 20, 10, 25, null, "storm")]
    [InlineData(73, -2, 10, 0, null, "snow")]
    [InlineData(1, 20, 45, 25, null, "windy")]
    [InlineData(1, 2, 10, 8, null, "freezing")]
    [InlineData(0, 36, 10, 40, null, "heat")]
    [InlineData(1, 22, 10, 25, 1.0, "rainbow")]
    [InlineData(1, 22, 10, 25, 3.0, "sunny")]       // the rain was too long ago for a rainbow
    [InlineData(0, 22, 10, 25, null, "sunny")]
    [InlineData(3, 18, 10, 20, null, "cloudy")]
    [InlineData(61, 18, 10, 20, null, null)]        // raining now: her own rain face is an event's (#7)
    public void Weather_Faces(int code, double temp, double gust, double max, double? rainHoursAgo, string? want)
    {
        var now = At(2026, 11, 30, 13);
        DateTimeOffset? rain = rainHoursAgo is { } h ? now.AddHours(-h) : null;
        Assert.Equal(want, LifeFaces.WeatherFace(Weather(code, temp, gust, max), rain, now));
    }

    [Fact]
    public void Weather_OncePerDayPerKind_AndSunnyOnlyInDaylight()
    {
        var d = new FaceDiary();
        var t = At(2026, 12, 1, 13, 10);
        Assert.Equal("sunny", LifeFaces.Pick(Now(t, weather: Weather(0, 22)), d)?.Key);
        d.Mark("sunny", DateOnly.FromDateTime(t.Date));
        Assert.Null(LifeFaces.Pick(Now(t.AddHours(1), weather: Weather(0, 22)), d));
        Assert.Null(LifeFaces.WeatherFace(Weather(0, 22), null, At(2026, 12, 1, 21)));
        Assert.True(LifeFaces.Raining(61));
        Assert.False(LifeFaces.Raining(3));
    }

    [Fact]
    public void Media_LastWhileTheyPlay_AndComeAfterMoments()
    {
        var d = new FaceDiary();
        var t = At(2026, 12, 1, 13, 10);
        Assert.Equal(("watching", true), Key(LifeFaces.Pick(Now(t, media: new(true, false, false, false, false)), d)));
        Assert.Equal(("gaming", true), Key(LifeFaces.Pick(Now(t, media: new(false, true, false, false, false)), d)));
        Assert.Equal(("podcast", true), Key(LifeFaces.Pick(Now(t, media: new(false, false, true, false, false)), d)));
        Assert.Equal(("reading", true), Key(LifeFaces.Pick(Now(t, media: new(false, false, false, true, false)), d)));
        Assert.Equal(("song-ended", false), Key(LifeFaces.Pick(Now(t, media: new(false, false, false, false, true)), d)));
        // Away from the PC: still the video's face (it is what is in front of him), never a greeting.
        Assert.Equal("watching", LifeFaces.Pick(Now(At(2026, 12, 1, 8), active: false, media: new(true, false, false, false, false)), d)?.Key);
        // A moment first, then the sticky face.
        Assert.Equal("morning", LifeFaces.Pick(Now(At(2026, 12, 1, 8), media: new(true, false, false, false, false)), d)?.Key);
    }

    private static (string, bool) Key(LifeFace? f) => (f!.Key, f.Sticky);

    [Fact]
    public void Diary_RoundTrips_KeysAndDatesOnly()
    {
        var d = new FaceDiary { Since = new DateOnly(2026, 11, 30) };
        d.Mark("morning", new DateOnly(2026, 12, 1));
        d.Mark("first-hello", new DateOnly(2026, 12, 1));
        var json = d.ToJson();
        var back = FaceDiary.FromJson(json);
        Assert.True(back.Shown("morning", new DateOnly(2026, 12, 1)));
        Assert.False(back.Shown("morning", new DateOnly(2026, 12, 2)));
        Assert.True(back.Ever("first-hello"));
        Assert.Equal(new DateOnly(2026, 11, 30), back.Since);
        // A new day forgets yesterday's list.
        back.Mark("noon", new DateOnly(2026, 12, 2));
        Assert.False(back.Shown("morning", new DateOnly(2026, 12, 2)));
        // Bad or foreign content: an empty diary, unknown keys dropped.
        Assert.False(FaceDiary.FromJson("{nope").Ever("first-hello"));
        Assert.False(FaceDiary.FromJson("""{"day":"2026-12-01","today":["his name"],"ever":["x"]}""").Shown("his name", new DateOnly(2026, 12, 1)));
        Assert.Null(FaceDiary.FromJson(null).Since);
    }

    [Theory]
    [InlineData("The Daily", "NYT", "The Daily Podcast", "Spotify.exe", true)]
    [InlineData("الحلقة ١٢: عن النوم", "فنجان", "", "Spotify.exe", true)]
    [InlineData("Song", "Artist", "Album", "PocketCasts", true)]
    [InlineData("Shape of You", "Ed Sheeran", "Divide", "Spotify.exe", false)]
    [InlineData(null, null, null, null, false)]
    public void Podcast_ByItsWordsOrApp(string? title, string? artist, string? album, string? app, bool want) =>
        Assert.Equal(want, PodcastHint.Is(title, artist, album, app));
}
