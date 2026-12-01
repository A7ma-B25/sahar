using Sahar.Core.Mind.Life;

namespace Sahar.Core.Tests.Mind.Life;

/// <summary>0.26 «دفتري» (spec §4.1, §4.2): when her inner life may run, and when the diary is due.</summary>
public class LifeScheduleTests
{
    private static readonly TimeSpan Off = TimeSpan.FromHours(3);
    private static DateTimeOffset At(int day, int h, int m) => new(2026, 12, day, h, m, 0, Off);

    private static LifeMoment M(DateTimeOffset? now = null, bool onBattery = false, int battery = 100, bool fullscreen = false,
        bool video = false, bool call = false, bool locked = false, bool busy = false, DateOnly? last = null, int notes = 0,
        string? lastFamily = null) =>
        new(now ?? At(10, 22, 0), onBattery, battery, fullscreen, video, call, locked, busy, last, notes, lastFamily);

    [Fact]
    public void MayRun_NeedsPowerAndQuiet()
    {
        Assert.False(LifeSchedule.MayRun(M(onBattery: true, battery: 50)));
        Assert.True(LifeSchedule.MayRun(M(onBattery: true, battery: 51)));
        Assert.True(LifeSchedule.MayRun(M(onBattery: false, battery: 10)));
        Assert.False(LifeSchedule.MayRun(M(fullscreen: true)));
        Assert.False(LifeSchedule.MayRun(M(video: true)));
        Assert.False(LifeSchedule.MayRun(M(call: true)));
        Assert.False(LifeSchedule.MayRun(M(locked: true)));
        Assert.False(LifeSchedule.MayRun(M(busy: true)));
    }

    [Fact]
    public void Due_JournalAfterNine()
    {
        var yesterday = new DateOnly(2026, 12, 9);
        var today = new DateOnly(2026, 12, 10);
        Assert.Equal(LifeJob.None, LifeSchedule.Due(M(At(10, 20, 59), last: yesterday)));
        Assert.Equal(LifeJob.Journal, LifeSchedule.Due(M(At(10, 21, 0), last: yesterday)));
        Assert.Equal(LifeJob.None, LifeSchedule.Due(M(At(10, 23, 0), last: today)));
    }

    [Fact]
    public void Journal_CatchesUpOnlyYesterday()
    {
        Assert.Equal(LifeJob.CatchUp, LifeSchedule.Due(M(At(10, 10, 0), last: new DateOnly(2026, 12, 5))));
        Assert.Equal(new DateOnly(2026, 12, 9), LifeSchedule.DayFor(LifeJob.CatchUp, At(10, 10, 0)));
        // Written (dated yesterday): nothing more until 21:00, and never a backlog of the older days.
        Assert.Equal(LifeJob.None, LifeSchedule.Due(M(At(10, 10, 5), last: new DateOnly(2026, 12, 9))));
        Assert.Equal(LifeJob.None, LifeSchedule.Due(M(At(10, 20, 59), last: new DateOnly(2026, 12, 9))));
        Assert.Equal(LifeJob.Journal, LifeSchedule.Due(M(At(10, 21, 0), last: new DateOnly(2026, 12, 9))));
        Assert.Equal(new DateOnly(2026, 12, 10), LifeSchedule.DayFor(LifeJob.Journal, At(10, 21, 0)));
    }

    [Fact]
    public void Due_FirstDayEver_NoCatchUp()
    {
        Assert.Equal(LifeJob.None, LifeSchedule.Due(M(At(10, 10, 0), last: null)));
        Assert.Equal(LifeJob.Journal, LifeSchedule.Due(M(At(10, 21, 30), last: null)));
    }

    [Fact]
    public void NoteWorthy_NoDailyCap_StrongNewFamily()
    {
        Assert.False(LifeSchedule.NoteWorthy(M(), "warm", 0.69f));
        Assert.True(LifeSchedule.NoteWorthy(M(), "warm", 0.7f));
        Assert.True(LifeSchedule.NoteWorthy(M(notes: 12), "warm", 0.9f));   // no daily cap
        Assert.False(LifeSchedule.NoteWorthy(M(notes: 1, lastFamily: "warm"), "warm", 0.9f));
        Assert.True(LifeSchedule.NoteWorthy(M(notes: 2, lastFamily: "heat"), "warm", 0.9f));
    }
}
