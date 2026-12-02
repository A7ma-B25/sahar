using System.Numerics;
using Sahar.Core.Brain;
using Sahar.Core.Expressions;
using Sahar.Core.Life;
using Sahar.Core.Motion;

namespace Sahar.Core.Tests.Motion;

/// <summary>0.25 «حياتها»: the sheet moves (M2 #40, 43, 47; M3 #51–53, 57, 61, 63, 64; M4 #82, 84–89, 91–94, 96–99),
/// value for value, and when they play.</summary>
public sealed class SheetMovesTests
{
    private static HeartMove Of(MotionKind k) => SheetMoves.Of(k)!;
    private static float U(float units, float mini) => units / (mini * 160f / 300f);

    [Fact]
    public void TwentyFive_48To72_InSheetOrder()
    {
        Assert.Equal(Enumerable.Range(48, 25), SheetMoves.All.Select(m => (int)m.Kind));
        Assert.Equal([40, 43, 47, 51, 52, 53, 57, 61, 63, 64, 82, 84, 85, 86, 87, 88, 89, 91, 92, 93, 94, 96, 97, 98, 99], SheetMoves.All.Select(m => m.Sheet));
        Assert.All(SheetMoves.All, m => Assert.True(m.Expression is not null || (m.Eyes is not null && m.Mouth is not null), m.Name));
        Assert.All(SheetMoves.All.Where(m => m.Expression is not null), m => ExpressionCatalog.Get(m.Expression!));
        Assert.All(SheetMoves.All, m => Assert.InRange(m.Seconds, 2f, 13f));
        Assert.Empty(SheetMoves.All.Select(m => m.Kind).Intersect(HeartMoves.All.Select(m => m.Kind)));
    }

    [Fact]
    public void Keys_AreTheSheetsValues()
    {
        var hi = Of(MotionKind.HighFive);
        Assert.Equal((2.4f, 1), (hi.Cycle, hi.Cycles));
        Assert.Equal([0f, 0.3f, 0.42f, 0.55f, 0.68f, 1f], hi.Scale!.Select(k => k.T));
        Assert.Equal(new Vector2(1.14f, 0.84f), hi.Scale![2].V);
        Assert.Equal([0f, 0f, 1f, 0f, 0f], hi.Props[0].Opacity!.Select(k => k.V));
        Assert.Equal(0.3f, Of(MotionKind.Tickle).Cycle);
        Assert.Equal(U(3, 90), Of(MotionKind.Tickle).Offset!.Max(k => k.V.X), 4);
        Assert.Equal("هههه", Of(MotionKind.Tickle).Props[0].Glyph);
        Assert.Equal([0f, -12f, -12f, 0f], Of(MotionKind.LeanIn).Rotate!.Select(k => k.V));
        Assert.Equal([0f, 0.2f, 0.4f, 0.85f, 1f], Of(MotionKind.WindowPeek).Toward!.Select(k => k.T));
        Assert.Equal([0f, 0.35f, 0.9f, 1f], Of(MotionKind.WindowFollow).Toward!.Select(k => k.T));
        // 0.27 live bug 9: she never stays on a full-screen window's title bar (her window took his clicks there).
        Assert.False(Of(MotionKind.WindowTop).Stays);
        Assert.Equal([(0f, 0f), (0.4f, 1f), (0.5f, 1f), (1f, 0f)], Of(MotionKind.WindowTop).Toward!.Select(k => (k.T, k.V)));
        Assert.Equal([0f, -14f, 0f, -14f, 0f, 0f], Of(MotionKind.TapWindow).Rotate!.Select(k => k.V));
        Assert.Equal(1.8f, Of(MotionKind.TapWindow).Cycle);
        var sweep = Of(MotionKind.SweepTaskbar);
        Assert.Equal((0.5f, 4f, MoveAnchor.Taskbar), (sweep.Cycle, sweep.Seconds, sweep.Anchor));
        Assert.Equal(U(240, 40), sweep.Travel![1].V.X, 4);
        Assert.Equal(20f, sweep.Rotate!.Max(k => k.V));
        var peek = Of(MotionKind.PeekStart);
        Assert.Equal(new Vector2(U(14, 50), U(-64, 50)), peek.Travel![2].V);
        Assert.Equal([0f, 0.2f, 0.35f, 0.8f, 1f], peek.Travel!.Select(k => k.T));
        Assert.Equal(new Vector2(1.04f, 0.96f), Of(MotionKind.ByClock).Scale![1].V);
        Assert.Equal("M60 40 Q 200 20, 300 160", Of(MotionKind.Fetch).Path);
        Assert.Equal([0f, 0f, 0.9f, 0f, 0f], Of(MotionKind.Pose).Props[0].Opacity!.Select(k => k.V));
        Assert.Equal("M380 40 Q 200 20, 160 110", Of(MotionKind.Letter).Path);
        Assert.Equal((0.3f, "🔔"), (Of(MotionKind.RingBell).Cycle, Of(MotionKind.RingBell).Props[0].Glyph));
        Assert.Equal((2f, 8f, "rain"), (Of(MotionKind.Umbrella).Cycle, Of(MotionKind.Umbrella).Seconds, Of(MotionKind.Umbrella).Expression));
        Assert.Equal(U(280, 66), Of(MotionKind.Umbrella).Travel![1].V.X, 4);
        Assert.Equal(1.05f, Of(MotionKind.Charge).Scale![1].V.X);
        Assert.Equal((U(90, 70), 0.5f), (Of(MotionKind.BatteryOut).Travel![1].V.Y, Of(MotionKind.BatteryOut).Opacity![1].V));
        Assert.Equal((2f, "celebrate", 360f), (Of(MotionKind.Party).Cycle, Of(MotionKind.Party).Expression, Of(MotionKind.Party).Rotate![1].V));
        Assert.Equal(new Vector2(U(170, 64), U(-20, 64)), Of(MotionKind.Teleport).Travel![^1].V);
        Assert.Equal([1f, 1f, 0f, 0f, 1f, 1f], Of(MotionKind.Teleport).Opacity!.Select(k => k.V));
        Assert.Equal(5, Of(MotionKind.Stardust).Props.Length);
        Assert.Equal(1.25f, Of(MotionKind.Pulse).Scale![1].V.X);
        Assert.Equal(0.7f, Of(MotionKind.MoonTrail).Props[0].Lead);
        Assert.Equal([0f, 0.2f, 0.4f, 0.7f, 1f], Of(MotionKind.Bow).Rotate!.Select(k => k.T));
        Assert.Equal(20f, Of(MotionKind.Bow).Rotate!.Max(k => k.V));
        Assert.StartsWith("M180 170 C 60 100", Of(MotionKind.HeartStars).Path);
        var med = Of(MotionKind.Meditate);
        Assert.Equal((6f, 1.06f), (med.Cycle, med.Scale![1].V.X));
        Assert.Equal(70f / 44, med.Props[0].Grow![1].V, 4);
        // Every keyed move starts upright, at home and opaque (no jump).
        foreach (var m in SheetMoves.All)
        {
            if (m.Rotate is { } r) Assert.Equal(0f, r[0].V);
            if (m.Scale is { } s) Assert.Equal(Vector2.One, s[0].V);
            if (m.Offset is { } o) Assert.Equal(Vector2.Zero, o[0].V);
            if (m.Travel is { } t) Assert.Equal(Vector2.Zero, t[0].V);
        }
    }

    [Fact]
    public void Paths_AreFlyable_AndTheHeartCloses()
    {
        foreach (var m in SheetMoves.All.Where(m => m.Path is not null))
        {
            var p = new SheetPath(m.Path!);
            Assert.True(p.Length > 100, m.Name);
            Assert.True(m.PathUnits > 20, m.Name);
        }
        Assert.True(new SheetPath(Of(MotionKind.HeartStars).Path!).Offset(1).Length() < 0.01f);
    }

    [Theory]
    [InlineData(EventKind.DownloadDone, MotionKind.Fetch)]
    [InlineData(EventKind.Screenshot, MotionKind.Pose)]
    [InlineData(EventKind.Notification, MotionKind.Letter)]
    [InlineData(EventKind.TimerDone, MotionKind.RingBell)]
    [InlineData(EventKind.Reminder, MotionKind.RingBell)]
    [InlineData(EventKind.WeatherRain, MotionKind.Umbrella)]
    [InlineData(EventKind.BatteryCharging, MotionKind.Charge)]
    [InlineData(EventKind.BatteryLow, MotionKind.BatteryOut)]
    [InlineData(EventKind.ClaudeDone, MotionKind.Party)]
    public void Events_PlayTheirSheetMove(EventKind e, MotionKind k) => Assert.Equal(k, SheetMoves.ForEvent(e));

    [Fact]
    public void OtherEvents_PlayNothing()
    {
        foreach (var e in new[] { EventKind.Music, EventKind.UserAway, EventKind.Error, EventKind.Dnd, EventKind.MusicStop, EventKind.ClaudePermission })
            Assert.Null(SheetMoves.ForEvent(e));
    }

    [Fact]
    public void Gate_NeverOverFullscreenVideoTypingOrHidden_AndOncePerTenMinutes()
    {
        Assert.False(MoveGate.Calm(hidden: false, fullscreen: true, video: false, typing: false, busy: false));
        Assert.False(MoveGate.Calm(false, false, video: true, false, false));
        Assert.False(MoveGate.Calm(false, false, false, typing: true, false));
        Assert.False(MoveGate.Calm(hidden: true, false, false, false, false));
        Assert.False(MoveGate.Calm(false, false, false, false, busy: true));
        Assert.True(MoveGate.Calm(false, false, false, false, false));
        var g = new MoveGate();
        var t = new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
        Assert.False(g.May(MotionKind.Letter, t, calm: false));
        Assert.True(g.May(MotionKind.Letter, t, calm: true));
        Assert.False(g.May(MotionKind.Letter, t.AddMinutes(9), calm: true));
        Assert.True(g.May(MotionKind.Pose, t.AddMinutes(9), calm: true));
        Assert.True(g.May(MotionKind.Letter, t.AddMinutes(10), calm: true));
        Assert.True(g.May(MotionKind.WindowPeek, t, true));
        Assert.True(g.May(MotionKind.WindowPeek, t.AddMinutes(3), true));
        Assert.True(g.May(MotionKind.Tickle, t, true));
        Assert.False(g.May(MotionKind.Tickle, t.AddSeconds(30), true));
        Assert.True(g.May(MotionKind.Tickle, t.AddMinutes(1), true));
    }

    /// <summary>CI 46451730794 (menu): a LeanIn played while «لا تزعجني» was on. Quiet — do-not-disturb, the camera or the
    /// mic in use, the adhan or the Quran — holds every sheet move, as her old moves are held; only #99's calm plays at
    /// the adhan and the Quran.</summary>
    [Theory]
    [InlineData(true, false, false, MotionKind.LeanIn, true)]
    [InlineData(true, false, false, MotionKind.Meditate, true)]
    [InlineData(false, true, false, MotionKind.Letter, true)]
    [InlineData(false, false, true, MotionKind.Party, true)]
    [InlineData(false, false, true, MotionKind.Meditate, false)]
    [InlineData(false, false, false, MotionKind.LeanIn, false)]
    public void Quiet_HoldsThem_ButTheCalmOfPrayer(bool dnd, bool cameraMic, bool prayerOrQuran, MotionKind k, bool held) =>
        Assert.Equal(held, MoveGate.Quiet(k, dnd, cameraMic, prayerOrQuran));

    [Fact]
    public void Idle_TheyJoinHerChoice_NeverOverAVideo_AndTheMoonLikesEvenings()
    {
        var c = new LifeContext(false, false, false, false, false, false, 20, true);
        var rng = new Random(3);
        var seen = new HashSet<LifeAction>();
        for (int i = 0; i < 6000; i++) seen.Add(LifeChooser.Choose(c, _ => 1f, rng));
        foreach (var a in new[] { LifeAction.SweepTaskbar, LifeAction.PeekStart, LifeAction.ByClock, LifeAction.Teleport, LifeAction.Stardust, LifeAction.MoonTrail })
            Assert.Contains(a, seen);
        Assert.DoesNotContain(LifeAction.HeartStars, seen);   // the heart's: only while she is shown and feels love
        var video = c with { VideoPlaying = true };
        for (int i = 0; i < 3000; i++) Assert.Null(SheetMoves.MotionFor(LifeChooser.Choose(video, _ => 1f, rng)));
        Assert.True(SheetMoves.Weight(LifeAction.MoonTrail, 20) > SheetMoves.Weight(LifeAction.MoonTrail, 10));
    }

    [Fact]
    public void Heart_LoveMayDrawAHeartOfStars()
    {
        var s = new Sahar.Core.Heart.HeartState();
        s[Sahar.Core.Heart.Feeling.Love] = 0.9f;
        Assert.True(HeartMoves.IsHeart(LifeAction.HeartStars));
        Assert.Equal(MotionKind.HeartStars, HeartMoves.MotionFor(LifeAction.HeartStars));
        Assert.Equal(HeartMoves.Pick(LifeAction.Hearts, s), HeartMoves.Pick(LifeAction.HeartStars, s));
        Assert.True(HeartMoves.Pick(LifeAction.HeartStars, s) > 0);
    }

    [Fact]
    public void ShowAndLink_NameEveryOne()
    {
        var motions = Showcase.Steps.Where(st => st.Kind == ShowcaseKind.Motion).ToDictionary(st => st.Id);
        foreach (var m in SheetMoves.All)
        {
            Assert.Contains(m.Name, motions[m.Kind.ToString()].Caption);
            Assert.Contains(m.Kind.ToString(), Sahar.Core.Link.LinkNames.Motions);
        }
    }
}

public sealed class MovePlanTests
{
    private static readonly Sahar.Core.Geometry.RectF Work = new(0, 0, 1920, 1040);

    [Fact]
    public void TheSheetsWayFirst_ThenMirrored_NeverEndingOnThePointer()
    {
        Vector2 Right(float t) => new(800 * t, 0);
        Assert.Equal(new Vector2(1, 1), MovePlan.Plan(Right, new(100, 500, 100, 100), Work, []));
        Assert.Equal(new Vector2(-1, 1), MovePlan.Plan(Right, new(1700, 500, 100, 100), Work, []));
        Assert.Equal(new Vector2(-1, 1), MovePlan.Plan(Right, new(900, 500, 100, 100), Work, [new(1720, 500, 50, 50)]));
        Assert.Null(MovePlan.Plan(t => new(3000 * t, 0), new(500, 500, 100, 100), Work, []));
        Vector2 Down(float t) => new(0, 300 * t);
        Assert.Equal(-1, MovePlan.Plan(Down, new(500, 900, 100, 100), Work, [])!.Value.Y);
        // Out and back (#61, #87): it ends where it began, so the pointer there is fine.
        Assert.NotNull(MovePlan.Plan(t => new(800 * (t < 0.5f ? 2 * t : 2 - 2 * t), 0), new(100, 500, 100, 100), Work, [new(120, 520, 20, 20)]));
    }
}
