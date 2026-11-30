using System.Numerics;
using Sahar.Core.Geometry;
using Sahar.Core.Motion;

namespace Sahar.Core.Tests.Motion;

/// <summary>0.25: the pointer and her (sheet M2 #40, 43, 47, 48) and the window in front (M3 #51–53).</summary>
public sealed class MousePlayTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 12, 0, 0, TimeSpan.Zero);
    private static readonly RectF Her = new(500, 500, 100, 100);

    [Fact]
    public void Resting_OnHer_LeansIn_OncePer15Seconds()
    {
        var m = new MousePlay();
        Assert.Equal(MouseGesture.None, m.Update(T0, new(550, 550), Her, 1f));
        Assert.Equal(MouseGesture.None, m.Update(T0.AddSeconds(1), new(552, 551), Her, 1f));
        Assert.Equal(MouseGesture.Over, m.Update(T0.AddSeconds(1.3), new(553, 551), Her, 1f));
        Assert.Equal(MouseGesture.None, m.Update(T0.AddSeconds(3), new(553, 551), Her, 1f));
        Assert.Equal(MotionKind.LeanIn, MousePlay.MotionFor(MouseGesture.Over));
    }

    [Fact]
    public void Passing_OverHer_IsNothing()
    {
        var m = new MousePlay();
        for (int i = 0; i < 30; i++) Assert.Equal(MouseGesture.None, m.Update(T0.AddMilliseconds(33 * i), new(400 + 10 * i, 550), Her, 1f));
    }

    [Fact]
    public void Rubbing_OverHer_Tickles()
    {
        var m = new MousePlay();
        var got = MouseGesture.None;
        for (int i = 0; i < 40 && got == MouseGesture.None; i++)
            got = m.Update(T0.AddMilliseconds(33 * i), new(550 + ((i / 3) % 2 == 0 ? 3 * (i % 3) : 9 - 3 * (i % 3)), 550), Her, 1f);
        Assert.Equal(MouseGesture.Tickle, got);
        Assert.Equal(MotionKind.Tickle, MousePlay.MotionFor(got));
    }

    [Fact]
    public void Shaking_NearHer_MakesHerDizzy_HerExistingMove()
    {
        var m = new MousePlay();
        var got = MouseGesture.None;
        for (int i = 0; i < 40 && got == MouseGesture.None; i++)
            got = m.Update(T0.AddMilliseconds(40 * i), new(i % 2 == 0 ? 420 : 520, 450), Her, 1f);
        Assert.Equal(MouseGesture.Shake, got);
        Assert.Equal(MotionKind.Dizzy, MousePlay.MotionFor(got));
        // Far away: nothing.
        var far = new MousePlay();
        for (int i = 0; i < 40; i++) Assert.Equal(MouseGesture.None, far.Update(T0.AddMilliseconds(40 * i), new(i % 2 == 0 ? 1200 : 1300, 100), Her, 1f));
    }

    [Fact]
    public void FastIn_AndStopping_OnHer_IsAHighFive()
    {
        var m = new MousePlay();
        m.Update(T0, new(1000, 550), Her, 1f);
        m.Update(T0.AddMilliseconds(100), new(700, 550), Her, 1f);   // 3000 DIP/s, not on her yet
        Assert.Equal(MouseGesture.HighFive, m.Update(T0.AddMilliseconds(200), new(560, 550), Her, 1f));
        Assert.Equal(MotionKind.HighFive, MousePlay.MotionFor(MouseGesture.HighFive));
        // Slow in: nothing.
        var slow = new MousePlay();
        slow.Update(T0, new(700, 550), Her, 1f);
        slow.Update(T0.AddMilliseconds(500), new(650, 550), Her, 1f);
        Assert.Equal(MouseGesture.None, slow.Update(T0.AddMilliseconds(1000), new(560, 550), Her, 1f));
    }

    // ---- the window in front ----

    [Fact]
    public void Window_Closed_Minimized_Maximized_WithWhereItWas()
    {
        var w = new WindowWatch();
        var rect = new RectF(100, 100, 800, 600);
        Assert.Equal(WindowChange.None, w.Update(11, rect, false, true, false).Change);
        Assert.Equal(WindowChange.None, w.Update(11, rect, false, true, false).Change);
        var max = new RectF(0, 0, 1920, 1040);
        Assert.Equal((WindowChange.Maximized, max), w.Update(11, max, true, true, false));
        Assert.Equal(WindowChange.None, w.Update(11, max, true, true, false).Change);   // once
        Assert.Equal((WindowChange.Minimized, max), w.Update(0, default, false, true, true));
        Assert.Equal(WindowChange.None, w.Update(0, default, false, true, true).Change);   // once
        Assert.Equal(WindowChange.None, w.Update(22, rect, false, true, false).Change);
        Assert.Equal((WindowChange.Closed, rect), w.Update(33, new RectF(5, 5, 50, 50), false, false, false));
        Assert.Equal(33, w.Watched);
        Assert.Equal(MotionKind.WindowPeek, WindowWatch.MotionFor(WindowChange.Closed));
        Assert.Equal(MotionKind.WindowFollow, WindowWatch.MotionFor(WindowChange.Minimized));
        Assert.Equal(MotionKind.WindowTop, WindowWatch.MotionFor(WindowChange.Maximized));
    }

    [Fact]
    public void Window_AlreadyMaximized_WhenSeenFirst_IsNotAChange()
    {
        var w = new WindowWatch();
        Assert.Equal(WindowChange.None, w.Update(11, new RectF(0, 0, 1920, 1040), true, true, false).Change);
        Assert.Equal(WindowChange.None, w.Update(11, new RectF(0, 0, 1920, 1040), true, true, false).Change);
    }
}
