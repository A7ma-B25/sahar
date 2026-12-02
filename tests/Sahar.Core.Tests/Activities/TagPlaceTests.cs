using System.Numerics;
using Sahar.Core.Activities;
using Sahar.Core.Art;
using Sahar.Core.Geometry;

namespace Sahar.Core.Tests.Activities;

public class TagPlaceTests
{
    private static readonly RectF Work = new(0, 0, 1920, 1040);
    private static Vector2 Tag(float dpi) => new(180 * dpi, TagPlace.HeightDip * dpi);

    [Fact]
    public void Place_BelowWhenRoom()
    {
        var body = new RectF(900, 400, 80, 77);
        var r = TagPlace.Place(body, Work, Tag(1), 1, out var side);
        Assert.Equal(TagSide.Below, side);
        Assert.Equal(body.Bottom + TagPlace.ThreadDip, r.Y);
        Assert.Equal(body.X + body.Width / 2, r.X + r.Width / 2, 1f);
    }

    [Fact]
    public void Place_SideWithMoreRoom_NearTaskbar()
    {
        var right = TagPlace.Place(new RectF(200, 960, 80, 77), Work, Tag(1), 1, out var s1);
        Assert.Equal(TagSide.Right, s1);
        Assert.True(right.X >= 280);
        var left = TagPlace.Place(new RectF(1700, 960, 80, 77), Work, Tag(1), 1, out var s2);
        Assert.Equal(TagSide.Left, s2);
        Assert.True(left.Right <= 1700);
    }

    [Theory]
    [InlineData(900, 400)]
    [InlineData(900, 960)]
    [InlineData(10, 960)]
    [InlineData(1830, 0)]
    public void Place_NeverAbove_AndInsideTheWorkArea(float x, float y)
    {
        var body = new RectF(x, y, 80, 77);
        var r = TagPlace.Place(body, Work, Tag(1), 1, out _);
        Assert.True(r.Y >= body.Y, "never above her: the bubble lives there");
        Assert.True(Work.Contains(r), $"{r} inside the work area");
    }

    [Theory]
    [InlineData(1f)]
    [InlineData(1.5f)]
    [InlineData(1.25f)]
    public void Place_WholePixels(float dpi)
    {
        var r = TagPlace.Place(new RectF(900.37f, 400.61f, 80.3f * dpi, 77.2f * dpi), Work, Tag(dpi) + new Vector2(0.3f), dpi, out _);
        Assert.Equal(MathF.Round(r.X), r.X);
        Assert.Equal(MathF.Round(r.Y), r.Y);
        Assert.Equal(MathF.Round(r.Width), r.Width);
        Assert.Equal(MathF.Round(r.Height), r.Height);
    }

    /// <summary>Her canvas and body for a size at a DPI, the body's top-left at (x, y).</summary>
    private static (RectF Canvas, RectF Body) Her(float bodyDip, float dpi, float x, float y)
    {
        var px = RigScale.RasterSize(bodyDip, dpi).Width;
        float k = px / RigScale.CanvasUnits;
        var canvas = new RectF(x - 70 * k, y - 88 * k, px, px);
        return (canvas, new RectF(x, y, 160 * k, 154 * k));
    }

    [Theory]
    [InlineData(80f, 1f)]
    [InlineData(80f, 1.5f)]
    [InlineData(120f, 1f)]
    [InlineData(120f, 1.5f)]
    [InlineData(48f, 1f)]
    public void Place_Below_InsideFollow_NoNeed(float bodyDip, float dpi)
    {
        var (canvas, body) = Her(bodyDip, dpi, 900, 300);
        var tag = TagPlace.Place(body, new RectF(0, 0, 3840, 2100), new Vector2(TagPlace.MaxWidthDip * dpi, TagPlace.HeightDip * dpi), dpi, out var side);
        Assert.Equal(TagSide.Below, side);
        Assert.False(TagPlace.OutsideFollow(TagPlace.WithShadow(tag, dpi), OverlayPlan.Follow(canvas, dpi)));
    }

    public static IEnumerable<object[]> Layouts()
    {
        foreach (var dpi in new[] { 1f, 1.5f })
        foreach (var edge in new[] { 0, 1, 2, 3 })
        foreach (var two in new[] { false, true })
            yield return [dpi, edge, two];
    }

    [Theory]
    [MemberData(nameof(Layouts))]
    public void Plan_WithTagNeed_NeverCoversAMonitor(float dpi, int taskbarEdge, bool twoMonitors)
    {
        var m1 = new RectI(0, 0, (int)(1280 * dpi), (int)(720 * dpi));
        var monitors = twoMonitors ? new List<RectI> { m1, new(m1.Right, 0, m1.Right + (int)(1280 * dpi), m1.Bottom) } : [m1];
        int bar = (int)(48 * dpi);
        var work = taskbarEdge switch
        {
            0 => new RectF(bar, 0, m1.Width - bar, m1.Height),
            1 => new RectF(0, bar, m1.Width, m1.Height - bar),
            2 => new RectF(0, 0, m1.Width - bar, m1.Height),
            _ => new RectF(0, 0, m1.Width, m1.Height - bar),
        };
        foreach (var size in new[] { 48f, 80f, 120f })
        foreach (var (fx, fy) in new[] { (0.02f, 0.02f), (0.5f, 0.5f), (0.97f, 0.9f), (0.02f, 0.9f), (0.97f, 0.02f) })
        {
            var (canvas, body) = Her(size, dpi, work.X + fx * (work.Width - 160), work.Y + fy * (work.Height - 160));
            var tag = TagPlace.WithShadow(TagPlace.Place(body, work, new Vector2(TagPlace.MaxWidthDip * dpi, TagPlace.HeightDip * dpi), dpi, out _), dpi);
            var plan = OverlayPlan.Plan(canvas, dpi, [tag], monitors);
            foreach (var m in monitors) Assert.False(OverlayPlan.Covers(plan, m), $"{plan} covers {m}");
        }
    }

    [Fact]
    public void Thread_GrowsWithBeads()
    {
        Assert.Equal(16, TagPlace.Thread(0, false));
        Assert.Equal(43, TagPlace.Thread(3, false));
        Assert.Equal(43 + TagPlace.KnotDip, TagPlace.Thread(3, true));
        var body = new RectF(900, 400, 80, 77);
        Assert.Equal(body.Bottom + 43, TagPlace.Place(body, Work, Tag(1), 1, out _, TagPlace.Thread(3, false)).Y);
    }
}

/// <summary>0.14.1 fix 3: his log had ~1 273 "activity error: ArgumentException" an hour (Math.Clamp with min &gt; max
/// in Place): her body below the work area (perched on the taskbar, flying low) left no room under or beside her.
/// Place is total now: any input gives a finite tag inside the work area whenever it fits there.</summary>
public class TagPlaceTotalTests
{
    private static readonly RectF Work = new(0, 0, 1920, 1032);   // a 1080p monitor above a 48 px taskbar

    [Theory]
    [InlineData(1700, 1040, 80, 77, 1f)]      // perched on the taskbar (the owner's case)
    [InlineData(1700, 1010, 80, 77, 1.5f)]    // half over the taskbar at 150 %
    [InlineData(-40, 1050, 80, 77, 1f)]       // flying in at the bottom-left corner
    [InlineData(500, 20, 80, 77, 2f)]         // a small work area at 200 %
    public void Place_NoRoom_DoesNotThrow_AndStaysInTheWorkArea(float x, float y, float w, float h, float dpi)
    {
        var r = TagPlace.Place(new RectF(x, y, w, h), Work, new Vector2(200 * dpi, TagPlace.HeightDip * dpi), dpi, out _);
        Assert.True(r.X >= Work.X && r.Right <= Work.Right, $"x {r.X}..{r.Right}");
        Assert.True(r.Y >= Work.Y && r.Bottom <= Work.Bottom, $"y {r.Y}..{r.Bottom}");
    }

    [Fact]
    public void Place_RandomInputs_AreFinite_AndInsideWhenTheyFit()
    {
        var rnd = new Random(20261120);
        for (int i = 0; i < 5000; i++)
        {
            float F(float lo, float hi) => lo + (float)rnd.NextDouble() * (hi - lo);
            var work = new RectF(F(-3000, 3000), F(-2000, 2000), F(0, 4000), F(0, 2500));
            var body = new RectF(F(-4000, 7000), F(-3000, 5000), F(0, 600), F(0, 600));
            float dpi = F(0.5f, 4f);
            var tag = new Vector2(F(0, 900), F(0, 200));
            var r = TagPlace.Place(body, work, tag, dpi, out var side, F(0, 80));
            Assert.True(float.IsFinite(r.X) && float.IsFinite(r.Y) && float.IsFinite(r.Width) && float.IsFinite(r.Height), $"seed row {i}");
            Assert.True(Enum.IsDefined(side));
            if (r.Width <= work.Width) Assert.True(r.X >= work.X - 0.5f && r.Right <= work.Right + 0.5f, $"row {i}: x {r.X}..{r.Right} in {work}");
            if (r.Height <= work.Height) Assert.True(r.Y >= work.Y - 0.5f && r.Bottom <= work.Bottom + 0.5f, $"row {i}: y {r.Y}..{r.Bottom} in {work}");
        }
    }

    /// <summary>0.27: at her side the thread ends at the tag's near edge and no bead sits on its words (it used to run over them).</summary>
    [Theory]
    [InlineData(200, 0, 1f)]
    [InlineData(200, 3, 1f)]
    [InlineData(200, 3, 1.5f)]
    [InlineData(1700, 0, 1.5f)]
    [InlineData(1700, 1, 1f)]
    [InlineData(1700, 3, 1.5f)]
    public void Side_ThreadAndBeads_NeverOverTheTag(float x, int beads, float dpi)
    {
        var body = new RectF(x, 1032 - 80 * dpi, 80 * dpi, 77 * dpi);
        var tag = TagPlace.Place(body, Work, new Vector2(180 * dpi, TagPlace.HeightDip * dpi), dpi, out var side, TagPlace.Thread(beads, knot: false));
        Assert.NotEqual(TagSide.Below, side);
        var (from, to) = TagPlace.Ends(body, tag, side, dpi);
        Assert.Equal(side == TagSide.Right ? tag.X : tag.Right, to.X, 1f);
        Assert.InRange(to.Y, tag.Y, tag.Bottom);
        Assert.InRange(from.X, body.X, body.Right);
        Assert.All(TagPlace.Hit(tag, from, to, beads, dpi).Skip(1), b => Assert.True(side == TagSide.Right ? b.Right <= tag.X + 1 : b.X >= tag.Right - 1, $"{b} over {tag}"));
    }

    [Fact]
    public void Below_ThreadEndsInTheTagsHole()
    {
        var body = new RectF(900, 400, 80, 77);
        var tag = TagPlace.Place(body, Work, new Vector2(180, TagPlace.HeightDip), 1, out var side, TagPlace.Thread(0, false));
        var (from, to) = TagPlace.Ends(body, tag, side, 1);
        Assert.Equal((tag.X + tag.Width / 2, tag.Y + 5.5f), (to.X, to.Y));
        Assert.Equal((940, body.Bottom - 2), (from.X, from.Y));
    }

    /// <summary>0.27 live bug 9: only the tag and its beads take his clicks — never the empty space around the thread.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(3)]
    public void Hit_IsTheTagAndItsBeads_NotTheSpaceAroundTheThread(int beads)
    {
        const float dpi = 1.5f;
        var body = new RectF(900, 400, 120, 116);
        var tag = TagPlace.Place(body, Work, new Vector2(180 * dpi, TagPlace.HeightDip * dpi), dpi, out _, TagPlace.Thread(beads, knot: false));
        var from = new Vector2(body.X + body.Width / 2, body.Bottom - 2 * dpi);
        var to = new Vector2(tag.X + tag.Width / 2, tag.Y + 5.5f * dpi);
        var hit = TagPlace.Hit(tag, from, to, beads, dpi);
        Assert.Equal(1 + beads, hit.Count);
        Assert.Equal(tag, hit[0]);
        for (int i = 0; i < beads; i++)   // a click in the middle of each bead lands on it
        {
            var c = TagPlace.Bead(from, to, i, dpi);
            Assert.Contains(hit, r => r.Contains(c.X, c.Y));
        }
        // beside the thread, above the tag: his click goes to the window under her
        Assert.DoesNotContain(hit, r => r.Contains(tag.X + 10, tag.Y - 6 * dpi));
        Assert.DoesNotContain(hit, r => r.Contains(tag.Right - 10, tag.Y - 6 * dpi));
        // her own edge keeps her clicks
        Assert.All(hit, r => Assert.True(r.Y >= body.Bottom, r.ToString()));
    }

    [Fact]
    public void Hit_NoLength_IsFinite() =>
        Assert.All(TagPlace.Hit(new RectF(5, 5, 10, 10), Vector2.One, Vector2.One, 3, 1), r => Assert.True(float.IsFinite(r.X) && float.IsFinite(r.Y)));

    [Fact]
    public void Place_NotFiniteInputs_GiveAFiniteTag()
    {
        var r = TagPlace.Place(new RectF(float.NaN, 10, 80, float.PositiveInfinity), Work, new Vector2(float.NaN, 40), float.NaN, out _);
        Assert.True(float.IsFinite(r.X) && float.IsFinite(r.Y) && float.IsFinite(r.Width) && float.IsFinite(r.Height));
    }
}
