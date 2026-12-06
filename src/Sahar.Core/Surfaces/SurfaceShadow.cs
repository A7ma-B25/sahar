namespace Sahar.Core.Surfaces;

/// <summary>Bug 1: a surface window is its card plus a transparent margin that holds the shadow. The window's hit region is
/// the card only (the margin must not take clicks meant for other apps); the host, which sets the region, and sahar_windows,
/// which checks it, share this one rule.</summary>
public static class SurfaceShadow
{
    /// <summary>The margin around a card (DIP).</summary>
    public const float Left = 24, Top = 20, Right = 24, Bottom = 32;

    /// <summary>The card's drawn rect inside a window of <paramref name="w"/> × <paramref name="h"/> px (window coordinates)
    /// at <paramref name="dpi"/> (1 = 96 dpi).</summary>
    public static (int L, int T, int R, int B) Card(int w, int h, float dpi)
    {
        int l = (int)MathF.Round(Left * dpi), t = (int)MathF.Round(Top * dpi);
        return (l, t, Math.Max(l, w - (int)MathF.Round(Right * dpi)), Math.Max(t, h - (int)MathF.Round(Bottom * dpi)));
    }

    /// <summary>What draws outside the card: the ask bubble's tail (10 DIP below, centred, 22 wide) and the side panel's
    /// clasp (a 14 DIP dot centred on the card's edge plus a 3 DIP ring: 10 DIP out and 10 DIP up and down).</summary>
    public const float TailDown = 11, TailHalfWidth = 12, ClaspOut = 10;

    /// <summary>The hit region: the card, the tail's rect when it is an ask bubble (<paramref name="tail"/>), and the
    /// clasp's square when there is one (window coordinates). <paramref name="claspSide"/> is -1 (card's left edge),
    /// 1 (right edge) or 0 (no clasp); <paramref name="claspY"/> is its centre in DIP from the card's top, as the page
    /// gets it. The rest of the margin stays click-through.</summary>
    public static (int L, int T, int R, int B)[] Parts(int w, int h, float dpi, bool tail = false, int claspSide = 0, float claspY = 0)
    {
        var c = Card(w, h, dpi);
        int cx = (c.L + c.R) / 2, down = (int)MathF.Round(TailDown * dpi), half = (int)MathF.Round(TailHalfWidth * dpi), out_ = (int)MathF.Round(ClaspOut * dpi);
        var parts = new List<(int L, int T, int R, int B)> { c };
        if (tail) parts.Add((cx - half, c.B, cx + half, c.B + down));
        int cy = c.T + (int)MathF.Round(claspY * dpi);
        if (claspSide < 0) parts.Add((c.L - out_, cy - out_, c.L, cy + out_));
        else if (claspSide > 0) parts.Add((c.R, cy - out_, c.R + out_, cy + out_));
        return [.. parts];
    }

    /// <summary>The bounding box of <see cref="Parts"/>: the hit area sahar_windows compares a surface against.</summary>
    public static (int L, int T, int R, int B) Bounds(int w, int h, float dpi)
    {
        var c = Card(w, h, dpi);
        return (c.L - (int)MathF.Round(ClaspOut * dpi), c.T, c.R + (int)MathF.Round(ClaspOut * dpi), c.B + (int)MathF.Round(TailDown * dpi));
    }
}
