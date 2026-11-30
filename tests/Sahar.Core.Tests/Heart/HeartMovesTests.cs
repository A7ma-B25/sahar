using System.Numerics;
using Sahar.Core.Heart;
using Sahar.Core.Life;
using Sahar.Core.Link;
using Sahar.Core.Motion;

namespace Sahar.Core.Tests.Heart;

/// <summary>0.22 her heart's moves: the owner's sheets M3 #70–75 and M4 #76–81, and the heart's say over her life's choice.</summary>
public sealed class HeartMovesTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 10, 0, 0, TimeSpan.FromHours(3));

    [Fact]
    public void TenMoves_38To47_FromTheSheets_ReusingShyAndYawn()
    {
        Assert.Equal(Enumerable.Range(38, 10), HeartMoves.All.Select(m => (int)m.Kind));
        Assert.Equal([70, 71, 72, 74, 76, 77, 78, 79, 80, 81], HeartMoves.All.Select(m => m.Sheet));   // #73 = Shy 17, #75 = Yawn 30
        Assert.Equal(17, (int)MotionKind.Shy);
        Assert.Equal(30, (int)MotionKind.Yawn);
        Assert.All(HeartMoves.All, m => Assert.InRange(m.Seconds, 1.5f, 6f));
        Assert.All(HeartMoves.All, m => Assert.True(m.Expression is not null || (m.Eyes is not null && m.Mouth is not null), m.Name));
        Assert.All(HeartMoves.All.Where(m => m.Expression is not null), m => Sahar.Core.Expressions.ExpressionCatalog.Get(m.Expression!));
    }

    [Fact]
    public void Keys_AreTheSheetsValues()
    {
        var wiggle = HeartMoves.Of(MotionKind.Wiggle)!;
        Assert.Equal(0.6f, wiggle.Cycle);
        Assert.Equal([0f, -10f, 10f, 0f], wiggle.Rotate!.Select(k => k.V));
        var sink = HeartMoves.Of(MotionKind.Sink)!;
        Assert.Equal(3f, sink.Cycle);
        Assert.Equal(70f / 48f, sink.Offset![^1].V.Y, 3);
        Assert.Equal(0.6f, sink.Opacity![^1].V);
        Assert.Equal(1.15f, HeartMoves.Of(MotionKind.Huff)!.Scale![1].V.X);
        Assert.Equal((1.2f, 30f / 48f), (HeartMoves.Of(MotionKind.Twirl)!.Cycle, HeartMoves.Of(MotionKind.Twirl)!.Circle));
        Assert.Equal(0.25f, HeartMoves.Of(MotionKind.Shiver)!.Cycle);
        Assert.Equal(3f / 48f, HeartMoves.Of(MotionKind.Shiver)!.Offset!.Max(k => k.V.X), 4);
        Assert.Equal(-8f / 48f, HeartMoves.Of(MotionKind.Hearts)!.Offset![1].V.Y, 4);
        Assert.Equal(new Vector2(1.12f, 0.88f), HeartMoves.Of(MotionKind.Laugh)!.Scale![1].V);
        Assert.Equal([0f, 0.1f, 0.2f, 0.3f, 0.4f, 1f], HeartMoves.Of(MotionKind.NodYes)!.Rotate!.Select(k => k.T));
        Assert.Equal([0f, 10f, 0f, 10f, 0f, 0f], HeartMoves.Of(MotionKind.NodYes)!.Rotate!.Select(k => k.V));
        Assert.Equal([0f, 0.08f, 0.16f, 0.24f, 0.32f, 0.4f, 1f], HeartMoves.Of(MotionKind.NodNo)!.Offset!.Select(k => k.T));
        Assert.Equal(new Vector2(0.92f, 0.9f), HeartMoves.Of(MotionKind.Sigh)!.Scale![2].V);
        Assert.Equal(4f, HeartMoves.Of(MotionKind.Sigh)!.Cycle);
        // Every keyed move starts and ends where she is (no jump).
        foreach (var m in HeartMoves.All)
        {
            if (m.Rotate is { } r) Assert.Equal((0f, 0f), (r[0].V, r[^1].V));
            if (m.Scale is { } s) Assert.Equal((Vector2.One, Vector2.One), (s[0].V, s[^1].V));
            if (m.Offset is { } o && m.Kind != MotionKind.Sink) Assert.Equal((Vector2.Zero, Vector2.Zero), (o[0].V, o[^1].V));
        }
    }

    [Theory]
    [InlineData(Feeling.Joy, 0.45f, LifeAction.Wiggle)]
    [InlineData(Feeling.Joy, 0.8f, LifeAction.Laugh)]
    [InlineData(Feeling.Sadness, 0.5f, LifeAction.Sink)]
    [InlineData(Feeling.Frustration, 0.5f, LifeAction.Huff)]
    [InlineData(Feeling.Anger, 0.4f, LifeAction.Huff)]
    [InlineData(Feeling.Shyness, 0.5f, LifeAction.Shy)]
    [InlineData(Feeling.Excitement, 0.5f, LifeAction.Twirl)]
    [InlineData(Feeling.Tension, 0.5f, LifeAction.Shiver)]
    [InlineData(Feeling.Love, 0.8f, LifeAction.Hearts)]
    [InlineData(Feeling.Relief, 0.5f, LifeAction.Sigh)]
    public void TheHeartPicks_TheMoveOfItsFeeling(Feeling f, float v, LifeAction want)
    {
        var h = new HeartEngine(Appraisal.Default, T0);
        h.State[f] = v;
        var view = h.View();
        Assert.True(view.Bias(want) >= 2f, want.ToString());
        // 0.25: love may also draw a heart of stars (M4 #98) — the same weight as rising in hearts.
        var also = want == LifeAction.Hearts ? LifeAction.HeartStars : want;
        foreach (var a in HeartMoves.Actions.Where(a => a != want && a != also)) Assert.Equal(0f, view.Bias(a));
        Assert.Equal(view.Bias(want), view.Bias(also));
    }

    [Fact]
    public void Calm_PicksNoHeartMove_AndSleepyYawns()
    {
        var h = new HeartEngine(Appraisal.Default, T0);
        Assert.All(HeartMoves.Actions, a => Assert.Equal(0f, h.View().Bias(a)));
        h.State[Feeling.Love] = 0.6f;   // the bond's warmth alone (counts at half)
        Assert.Equal(0f, h.View().Bias(LifeAction.Hearts));
        h.State[Feeling.Sleepy] = 0.6f;
        Assert.True(h.View().Bias(LifeAction.Yawn) > 2f);   // #75 is her Yawn
    }

    [Fact]
    public void Chooser_HeartMoves_OnlyWithHerHeart_AndNeverOverAVideo()
    {
        var c = new LifeContext(false, false, false, false, false, false, 10, true);
        var rng = new Random(7);
        float W(LifeAction a) => HeartMoves.IsHeart(a) ? 50f : 1f;   // as if every feeling were strong
        for (int i = 0; i < 300; i++) Assert.False(HeartMoves.IsHeart(LifeChooser.Choose(c, W, rng)));
        int heart = 0;
        for (int i = 0; i < 300; i++) if (HeartMoves.IsHeart(LifeChooser.Choose(c with { Heart = true }, W, rng))) heart++;
        Assert.True(heart > 150, heart.ToString());
        for (int i = 0; i < 300; i++) Assert.False(HeartMoves.IsHeart(LifeChooser.Choose(c with { Heart = true, VideoPlaying = true }, W, rng)));
    }

    [Fact]
    public void ShowAndLink_KnowEveryHeartMove_WithTheSheetsNames()
    {
        foreach (var m in HeartMoves.All)
        {
            var step = Showcase.Steps.Single(s => s.Kind == ShowcaseKind.Motion && s.Id == m.Kind.ToString());
            Assert.Contains(m.Name, step.Caption);
            Assert.Equal(m.Kind, LinkNames.Motion(m.Kind.ToString()));
        }
        Assert.Contains("NodYes", LinkNames.Motions);
        Assert.Contains("NodNo", LinkNames.Motions);
        Assert.DoesNotContain(MotionKind.NodYes, Showcase.PlayPicks);   // «العبي» keeps its own moves
    }
}
