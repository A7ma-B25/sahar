using Sahar.Core.Geometry;

namespace Sahar.Core.Art;

/// <summary>Maps the rig's design units (300×300 canvas, body 160 wide) to DIPs and pixels.</summary>
public static class RigScale
{
    public const float CanvasUnits = 300f;
    public const float BodyUnits = 160f;

    /// <summary>DIPs per design unit for a body <paramref name="bodyDip"/> DIPs wide.</summary>
    public static float DipPerUnit(float bodyDip) => bodyDip / BodyUnits;

    /// <summary>0.27 live bug 9: where her body window takes his clicks, in pixels from its corner (rig 70,30): the sprout, her
    /// dome in three steps and her lower body. The rectangle's empty corners belong to the window under her.</summary>
    public static RectI[] HitParts(float scale)
    {
        RectI Part(float l, float t, float r, float b) =>
            new((int)MathF.Round(l * scale), (int)MathF.Round(t * scale), (int)MathF.Round(r * scale), (int)MathF.Round(b * scale));
        return [Part(48, 0, 116, 70), Part(38, 58, 122, 120), Part(18, 80, 142, 140), Part(0, 112, 160, 212)];
    }

    /// <summary>The corner (pixels) of those parts.</summary>
    public static int HitCorner(float scale) => (int)MathF.Round(40 * scale);

    /// <summary>Pixel size of the square canvas surface at a DPI scale (1.0 = 96 DPI).</summary>
    public static SizeI RasterSize(float bodyDip, float dpiScale)
    {
        int px = (int)MathF.Ceiling(CanvasUnits * bodyDip / BodyUnits * dpiScale - 1e-4f);
        return new SizeI(px, px);
    }
}
