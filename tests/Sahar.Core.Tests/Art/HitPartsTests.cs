using Sahar.Core.Art;
using Sahar.Core.Geometry;

namespace Sahar.Core.Tests.Art;

/// <summary>0.27 live bug 9: her click window is her shape (body and sprout), not the rectangle around it: a click in the empty
/// corners reaches the window under her.</summary>
public class HitPartsTests
{
    private static bool In(float scale, float x, float y) =>
        RigScale.HitParts(scale).Any(p => x * scale >= p.Left && x * scale < p.Right && y * scale >= p.Top && y * scale < p.Bottom);

    [Theory]
    [InlineData(0.3f)]
    [InlineData(0.45f)]
    [InlineData(0.75f)]
    [InlineData(1.125f)]
    public void Shape_HoldsHer_NotTheCorners(float s)
    {
        // Rig units from the window's corner (70, 30): the body's middle, its sides and hem, the leaves and the stem.
        foreach (var (x, y) in new[] { (80f, 135f), (8f, 170f), (152f, 170f), (80f, 205f), (30f, 120f), (130f, 120f), (80f, 70f), (60f, 25f), (105f, 25f), (82f, 45f) })
            Assert.True(In(s, x, y), $"{x},{y} at {s}");
        foreach (var (x, y) in new[] { (5f, 5f), (155f, 5f), (5f, 60f), (155f, 60f), (20f, 45f), (140f, 45f), (8f, 95f), (152f, 95f) })
            Assert.False(In(s, x, y), $"corner {x},{y} at {s}");
    }

    [Theory]
    [InlineData(0.3f)]
    [InlineData(0.75f)]
    public void Shape_StaysInsideTheWindow(float s) =>
        Assert.All(RigScale.HitParts(s), p => Assert.True(p.Left >= 0 && p.Top >= 0 && p.Right <= 160 * s + 1 && p.Bottom <= 212 * s + 1 && p.Width > 0 && p.Height > 0));
}
