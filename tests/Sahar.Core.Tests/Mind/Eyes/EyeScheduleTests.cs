using Sahar.Core.Mind.Eyes;

namespace Sahar.Core.Tests.Mind.Eyes;

/// <summary>0.24 Mark I-b: when she looks — every 1–2 minutes and when the front app changes, never while paused, on
/// battery saver, in fullscreen, with a video, away, locked or busy; slower on battery; a fake clock.</summary>
public sealed class EyeScheduleTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 10, 0, 0, TimeSpan.Zero);

    private static EyeMoment At(double seconds, string app = "code", double appSince = -60) =>
        new(T0.AddSeconds(seconds)) { On = true, EveryMinutes = 2, FrontApp = app, FrontSince = T0.AddSeconds(appSince) };

    [Fact]
    public void TheFirstLook_ComesOnceTheFrontAppSettled()
    {
        var s = new EyeSchedule();
        Assert.Equal(new EyeStep(false, "settling"), s.Decide(At(0, appSince: -3)));
        Assert.Equal(new EyeStep(true, "first"), s.Decide(At(0, appSince: -9)));
    }

    [Fact]
    public void EveryTwoMinutes_ThenEveryMinute_WhenHeChoseOne()
    {
        var s = new EyeSchedule();
        s.Looked(T0, "code");
        Assert.False(s.Decide(At(60)).Look);
        Assert.Equal(new EyeStep(true, "interval"), s.Decide(At(120)));
        s.Looked(T0.AddSeconds(120), "code");
        Assert.True(s.Decide(At(180) with { EveryMinutes = 1 }).Look);
    }

    [Fact]
    public void ANewFrontApp_IsLookedAt_AfterEightSeconds_AndNotSoonerThan45sAfterTheLastLook()
    {
        var s = new EyeSchedule();
        s.Looked(T0, "code");
        Assert.Equal(new EyeStep(false, "gap"), s.Decide(At(30, "chrome", appSince: 10)));
        Assert.Equal(new EyeStep(false, "settling"), s.Decide(At(50, "chrome", appSince: 45)));
        Assert.Equal(new EyeStep(true, "app"), s.Decide(At(55, "chrome", appSince: 45)));
        s.Looked(T0.AddSeconds(55), "chrome");
        Assert.False(s.Decide(At(110, "chrome", appSince: 45)).Look);   // the same app: the interval decides
    }

    [Fact]
    public void ARefusedWindow_CountsAsSeen_SoTheSameAppIsNotCheckedEveryTick()
    {
        var s = new EyeSchedule();
        s.Refused(T0, "keepassxc");
        Assert.False(s.Decide(At(20, "keepassxc", appSince: -60)).Look);
        Assert.Equal(new EyeStep(true, "app"), s.Decide(At(60, "code", appSince: 40)));
    }

    [Theory]
    [InlineData("off")]
    [InlineData("paused")]
    [InlineData("battery-saver")]
    [InlineData("fullscreen")]
    [InlineData("video")]
    [InlineData("away")]
    [InlineData("locked")]
    [InlineData("busy")]
    [InlineData("no-eyes")]
    public void SheNeverLooks_While(string why)
    {
        var s = new EyeSchedule();
        var m = At(600);
        m = why switch
        {
            "off" => m with { On = false },
            "paused" => m with { PausedUntil = T0.AddHours(1) },
            "battery-saver" => m with { BatterySaver = true },
            "fullscreen" => m with { Fullscreen = true },
            "video" => m with { Video = true },
            "away" => m with { Away = true },
            "locked" => m with { Locked = true },
            "busy" => m with { Busy = true },
            _ => m with { Ready = false },
        };
        Assert.Equal(new EyeStep(false, why), s.Decide(m));
    }

    [Fact]
    public void APauseThatEnded_LetsHerLookAgain()
    {
        var s = new EyeSchedule();
        Assert.True(s.Decide(At(600) with { PausedUntil = T0.AddSeconds(599) }).Look);
    }

    [Fact]
    public void OnBattery_SheLooksHalfAsOften_AndNotOnEveryAppChange()
    {
        var s = new EyeSchedule();
        s.Looked(T0, "code");
        Assert.False(s.Decide(At(130) with { OnBattery = true }).Look);
        Assert.False(s.Decide(At(200, "chrome", appSince: 100) with { OnBattery = true }).Look);
        Assert.Equal(new EyeStep(true, "interval"), s.Decide(At(240) with { OnBattery = true }));
    }

    [Fact]
    public void NoFrontApp_NothingToLookAt()
    {
        var s = new EyeSchedule();
        Assert.Equal(new EyeStep(false, "no-window"), s.Decide(At(600) with { FrontApp = null }));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(2, 2)]
    [InlineData(5, 2)]
    [InlineData(0, 1)]
    public void HisChoice_IsOneOrTwoMinutes(int asked, int used) => Assert.Equal(used, EyeSchedule.Every(asked));
}
