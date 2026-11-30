using System.Numerics;
using Sahar.Core.Art;
using Sahar.Core.Geometry;
using Sahar.Core.Motion;
using Windows.UI.Composition;

namespace Sahar.Engine.Render;

/// <summary>
/// 0.25: what a sheet move draws with her (Core <see cref="MoveProp"/>): an emoji (in colour), a word, a flash, a soft
/// disc, a star, a few strokes — each a sprite in her extras layer (her overlay: it never takes a click), placed in her
/// body widths from her middle, with the sheet's keys looping as compositor animations. Gone when the move ends.
/// </summary>
internal sealed class MoveProps : IDisposable
{
    private readonly SaharVisual _v;
    private readonly List<SwapSurface> _surfaces = [];
    private readonly List<SpriteVisual> _sprites = [];
    private readonly List<(SpriteVisual Sprite, Vector2 Base, float Lead)> _leads = [];

    public MoveProps(SaharVisual v) => _v = v;

    /// <param name="centre">Her middle in her canvas (px).</param>
    /// <param name="bw">Her body's width (px).</param>
    /// <param name="flip">−1 mirrors the sheet (the thing it points at is on her right).</param>
    public void Start(HeartMove m, Vector2 centre, float bw, float flip)
    {
        foreach (var p in m.Props) Add(p, centre, bw, flip, p.Cycle > 0 ? p.Cycle : m.Cycle);
    }

    /// <summary>Props that lead her along her path (#96): their offset from her now (px).</summary>
    public void Lead(Func<float, Vector2> ahead)
    {
        foreach (var (s, b, lead) in _leads) s.Offset = new Vector3(b + ahead(lead), 0);
    }

    private void Add(MoveProp p, Vector2 centre, float bw, float flip, float cycle)
    {
        var c = _v.Root.Compositor;
        float extent = p.Kind switch
        {
            PropKind.Lines => 2.6f * bw,
            PropKind.Text => p.Size * bw * MathF.Max(3, p.Glyph?.Length ?? 1) * 0.75f,
            PropKind.Glow => p.Size * bw * (p.Grow?.Max(k => k.V) ?? 1) + 4,
            _ => p.Size * bw * 1.3f + 2,
        };
        int px = Math.Max(4, (int)MathF.Ceiling(extent));
        var surface = new SwapSurface(_v.Host, new SizeI(px, px));
        surface.DrawCurrent(dc => Draw(dc, p, px, bw, flip));
        _surfaces.Add(surface);
        var sprite = c.CreateSpriteVisual();
        sprite.Brush = surface.Brushes[0];
        sprite.Size = new Vector2(px, px);
        sprite.AnchorPoint = new Vector2(0.5f);
        sprite.CenterPoint = new Vector3(px / 2f, px / 2f, 0);
        var at = centre + new Vector2(p.At.X * flip, p.At.Y) * bw;
        sprite.Offset = new Vector3(at, 0);
        var period = TimeSpan.FromSeconds(Math.Max(0.05f, cycle));
        T Loop<T>(T a) where T : KeyFrameAnimation
        {
            a.Duration = period;
            a.IterationBehavior = AnimationIterationBehavior.Forever;
            return a;
        }
        if (p.Rotate is { } r)
        {
            var a = c.CreateScalarKeyFrameAnimation();
            foreach (var k in r) a.InsertKeyFrame(k.T, k.V * flip);
            sprite.RotationAngleInDegrees = r[0].V * flip;
            sprite.StartAnimation("RotationAngleInDegrees", Loop(a));
        }
        if (p.Opacity is { } o)
        {
            var a = c.CreateScalarKeyFrameAnimation();
            foreach (var k in o) a.InsertKeyFrame(k.T, k.V);
            sprite.Opacity = o[0].V;
            sprite.StartAnimation("Opacity", Loop(a));
        }
        if (p.Grow is { } g)
        {
            var a = c.CreateVector3KeyFrameAnimation();
            foreach (var k in g) a.InsertKeyFrame(k.T, new Vector3(k.V, k.V, 1));
            sprite.Scale = new Vector3(g[0].V, g[0].V, 1);
            sprite.StartAnimation("Scale", Loop(a));
        }
        if (p.Move is { } mv)
        {
            var a = c.CreateVector3KeyFrameAnimation();
            foreach (var k in mv) a.InsertKeyFrame(k.T, new Vector3(at + new Vector2(k.V.X * flip, k.V.Y) * bw, 0));
            sprite.StartAnimation("Offset", Loop(a));
        }
        if (p.Lead > 0) _leads.Add((sprite, at, p.Lead));
        _v.Extras.Children.InsertAtTop(sprite);
        _sprites.Add(sprite);
    }

    private static void Draw(D2DContext dc, MoveProp p, int px, float bw, float flip)
    {
        float half = px / 2f;
        var color = new D2DColor(Rgba.Parse(p.Color ?? "#FFFFFF"));
        switch (p.Kind)
        {
            case PropKind.Glyph:
            case PropKind.Text:
                dc.SetTransform(Matrix3x2.Identity);
                dc.Text(p.Glyph ?? "", p.Kind == PropKind.Glyph ? "Segoe UI Emoji" : "Segoe UI", p.Size * bw, 600,
                    new D2DRect { Left = 0, Top = 0, Right = px, Bottom = px }, dc.SolidBrush(color), rightToLeft: p.Kind == PropKind.Text);
                break;
            case PropKind.Flash:
            case PropKind.Glow:
                dc.SetTransform(Matrix3x2.Identity);
                dc.FillEllipse(new Vector2(half), new Vector2(p.Size * bw / 2), dc.SolidBrush(color));
                break;
            case PropKind.Stars:
                // The sheets' s2Star (r 8), its size in body widths.
                dc.SetTransform(Matrix3x2.CreateScale(p.Size * bw / 16f) * Matrix3x2.CreateTranslation(half, half));
                dc.FillGeometry(dc.Path(PathData.Parse("M0 -8 L2 -2 L8 0 L2 2 L0 8 L-2 2 L-8 0 L-2 -2Z")), dc.SolidBrush(color));
                break;
            case PropKind.Lines:
                // The sheet's strokes, in its units (p.Size of them make her body width), mirrored with her.
                float k = bw / p.Size;
                dc.SetTransform(Matrix3x2.CreateScale(k * flip, k) * Matrix3x2.CreateTranslation(half, half));
                dc.DrawGeometry(dc.Path(PathData.Parse(p.Path ?? "M0 0")), dc.SolidBrush(color), p.Width, dc.StrokeStyle("round"));
                break;
        }
    }

    public void Dispose()
    {
        foreach (var s in _sprites) { _v.Extras.Children.Remove(s); s.Dispose(); }
        _sprites.Clear();
        _leads.Clear();
        foreach (var s in _surfaces) s.Dispose();
        _surfaces.Clear();
    }
}
