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
}
