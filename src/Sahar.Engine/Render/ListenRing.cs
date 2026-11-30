using System.Numerics;
using Windows.UI.Composition;

namespace Sahar.Engine.Render;

/// <summary>
/// 0.23 «عم اسمع» (spec I-a §1): while her ear listens to him (after «سحر» or the hotkey) a soft green ring breathes around
/// her, just inside the timer's ring; it goes the moment she stops listening. Still with reduced motion (no breathing).
/// </summary>
internal sealed class ListenRing(SaharVisual v, Func<bool> reduced)
{
    private static readonly Windows.UI.Color Colour = Windows.UI.Color.FromArgb(230, 0x5E, 0xD6, 0xA8);
    private ShapeVisual? _ring;

    public bool Shown => _ring is not null;

    public void Show()
    {
        if (_ring is not null) return;
        var c = v.Root.Compositor;
        var units = SaharVisual.BodyUnits;
        var centre = new Vector2(units.X + units.Width / 2, units.Y + units.Height / 2) * v.Scale;
        // inside her canvas (CI 46415201808: a ring further out was cut off by the overlay), just inside the timer's ring
        float radius = units.Width / 2 * v.Scale + 5 * v.DpiScale;
        var g = c.CreateEllipseGeometry();
        g.Center = centre;
        g.Radius = new Vector2(radius);
        var s = c.CreateSpriteShape(g);
        s.StrokeBrush = c.CreateColorBrush(Colour);
        s.StrokeThickness = 2.5f * v.DpiScale;
        _ring = c.CreateShapeVisual();
        _ring.Size = v.Root.Size;
        _ring.Shapes.Add(s);
        _ring.CenterPoint = new Vector3(centre, 0);
        v.Root.Children.InsertAtBottom(_ring);
        if (reduced()) return;
        var breathe = c.CreateScalarKeyFrameAnimation();
        breathe.InsertKeyFrame(0f, 0.55f);
        breathe.InsertKeyFrame(0.5f, 1f);
        breathe.InsertKeyFrame(1f, 0.55f);
        breathe.Duration = TimeSpan.FromMilliseconds(1400);
        breathe.IterationBehavior = AnimationIterationBehavior.Forever;
        _ring.StartAnimation("Opacity", breathe);
    }

    public void Hide()
    {
        if (_ring is null) return;
        v.Root.Children.Remove(_ring);
        _ring.Dispose();
        _ring = null;
    }
}
