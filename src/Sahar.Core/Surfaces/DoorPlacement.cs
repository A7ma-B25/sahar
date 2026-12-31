using Sahar.Core.Geometry;

namespace Sahar.Core.Surfaces;

/// <summary>The door («بيلمسها فبتنفتح»): its window is her whole monitor, and the page must draw her exactly where she already
/// stands, so the hand-over between the two drawings is never seen.</summary>
public static class DoorPlacement
{
    /// <summary>Her drawing is 300 units a side; her body (what she tells the others of her place) is this part of it.</summary>
    public const float Units = 300, BodyX = 70, BodyY = 88, BodyWidth = 160;

    /// <summary>Her whole drawing in the page's own units: its corner from the window's corner, and its side.</summary>
    /// <param name="body">Her body on the screen (px).</param>
    /// <param name="monitor">Her monitor (px).</param>
    /// <param name="dpi">1 = 96 dpi.</param>
    public static (float X, float Y, float Size) Drawing(RectF body, RectF monitor, float dpi)
    {
        float unit = body.Width / BodyWidth, d = dpi > 0 ? dpi : 1;
        return ((body.X - BodyX * unit - monitor.X) / d, (body.Y - BodyY * unit - monitor.Y) / d, Units * unit / d);
    }
}
