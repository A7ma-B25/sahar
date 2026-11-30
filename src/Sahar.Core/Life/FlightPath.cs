using System.Numerics;
using Sahar.Core.Expressions;
using Sahar.Core.Motion;
using Sahar.Core.Settings;

namespace Sahar.Core.Life;

/// <summary>Flight patterns from the motion boards ("حركة سَحَر" M2 #26–31, 33, 34, 36, 37).</summary>
public enum FlightPattern { Zigzag, FigureEight, SpiralUp, Dive, Wave, GlideHigh, BigCircle, DashAndStop, FallingLeaf, TaskbarPatrol }

/// <summary>
/// 0.25: one flight as the owner's sheet M2 draws it: its <c>animateMotion</c> path (or its translate keys), its length,
/// the size of the sheet's mini Sahar (her body is 160/300 of it: sheet units become body widths), the turn and scale
/// keys it adds, and her face for it.
/// </summary>
public sealed record FlightSheet(FlightPattern Pattern, int Sheet, string Name, float Seconds, float Mini,
    string? Path = null, Key2[]? Moves = null, Key1[]? Rotate = null, float RotateCycle = 0, Key1[]? Scale = null,
    Eyes? Eyes = null, Mouth? Mouth = null)
{
    /// <summary>Her body's width in the sheet's units.</summary>
    public float Body => Mini * 160f / 300f;
}

/// <summary>Where a flight puts her, in DIPs from where it started (y down), from the sheet's own path and timing.</summary>
public static class FlightPath
{
    private static Key2 K(float t, float x, float y) => new(t, new Vector2(x, y));

    /// <summary>The sheet M2 values (paths, durations, mini sizes, turns, scale, faces), unchanged.</summary>
    public static IReadOnlyList<FlightSheet> Sheets { get; } =
    [
        new(FlightPattern.Zigzag, 26, "طيران زكزاك", 6f, 56, Path: "M40 120 L90 60 L140 120 L190 60 L240 120 L290 60 L320 100 L40 120",
            Eyes: Expressions.Eyes.Happy, Mouth: Expressions.Mouth.Grin),
        new(FlightPattern.FigureEight, 27, "رقم 8 بالهوا", 6f, 56, Path: "M180 100 C 260 30, 300 170, 180 100 C 60 30, 100 170, 180 100",
            Eyes: Expressions.Eyes.Happy, Mouth: Expressions.Mouth.Smile),
        new(FlightPattern.SpiralUp, 28, "لفّة حلزونية لفوق", 4f, 70, Path: "M180 170 C 300 160, 290 90, 180 100 C 90 110, 110 50, 180 40",
            Scale: SheetKeys.Even(1f, 0.6f), Eyes: Expressions.Eyes.Happy, Mouth: Expressions.Mouth.Smile),
        new(FlightPattern.Dive, 29, "غطسة", 3.5f, 60, Path: "M40 40 Q 180 230, 320 40",
            Eyes: Expressions.Eyes.Sparkle, Mouth: Expressions.Mouth.Grin),
        new(FlightPattern.Wave, 31, "موجة", 6f, 56, Path: "M20 110 Q 65 60, 110 110 T 200 110 T 290 110 T 380 110",
            Eyes: Expressions.Eyes.Happy, Mouth: Expressions.Mouth.Smile),
        new(FlightPattern.GlideHigh, 30, "بتطير بالعالي", 9f, 56, Moves: [K(0, -40, 40), K(1, 400, 40)],
            Rotate: SheetKeys.Even(-6, 6, -6), RotateCycle: 3f, Eyes: Expressions.Eyes.Closed, Mouth: Expressions.Mouth.Smile),
        new(FlightPattern.BigCircle, 33, "دايرة كبيرة", 7f, 54, Path: "M180 30 a80 70 0 1 1 -0.1 0"),
        new(FlightPattern.DashAndStop, 34, "ركضة سريعة ووقفة", 4f, 68, Moves: [K(0, 40, 100), K(0.2f, 300, 100), K(0.8f, 300, 100), K(1, 40, 100)],
            Eyes: Expressions.Eyes.Look, Mouth: Expressions.Mouth.O),
        new(FlightPattern.FallingLeaf, 36, "نزلة متل ورقة شجر", 5f, 58, Path: "M180 20 C 300 50, 60 80, 180 110 C 300 140, 60 160, 180 170",
            Rotate: SheetKeys.Even(-20, 20, -20), RotateCycle: 2.5f, Eyes: Expressions.Eyes.Closed, Mouth: Expressions.Mouth.Smile),
    ];

    private static readonly Dictionary<FlightPattern, SheetPath> Paths =
        Sheets.Where(s => s.Path is not null).ToDictionary(s => s.Pattern, s => new SheetPath(s.Path!));

    public static FlightSheet? Of(FlightPattern p) => Sheets.FirstOrDefault(s => s.Pattern == p);

    /// <param name="sizeDip">Her body's width in DIPs (sheet units are scaled so the sheet's body is hers).</param>
    public static Vector2 Offset(FlightPattern p, float t, float sizeDip)
    {
        t = Math.Clamp(t, 0f, 1f);
        if (Of(p) is not { } s)
            // #37 دورية فوق التاسك بار is not re-pinned in 0.25 (out of its scope): the 0.8 patrol, in DIPs.
            return p == FlightPattern.TaskbarPatrol ? new(220 * MathF.Sin(2 * MathF.PI * t), 0) : Vector2.Zero;
        var units = s.Path is not null ? Paths[p].Offset(t) : SheetKeys.At(s.Moves!, t) - s.Moves![0].V;
        return units / s.Body * sizeDip;
    }

    /// <summary>Her turn (degrees) at <paramref name="seconds"/> into the flight (the sheet's own loop), or null: she leans
    /// into her speed instead.</summary>
    public static float? Turn(FlightPattern p, float seconds) =>
        Of(p) is { Rotate: { } r, RotateCycle: > 0 } s ? SheetKeys.At(r, seconds / s.RotateCycle % 1f) : null;

    /// <summary>Her scale at <paramref name="t"/> of the flight (1 = her size).</summary>
    public static float Scale(FlightPattern p, float t) => Of(p) is { Scale: { } k } ? SheetKeys.At(k, t) : 1f;

    /// <summary>
    /// 0.25: her idle flights by «قديش نشيطة»: calm — the slow, round ones; medium — also the dive, the spiral and the
    /// zigzag; lively — every one, the dash too.
    /// </summary>
    public static IReadOnlyList<FlightPattern> Pool(ActivityLevel level) => level switch
    {
        ActivityLevel.Calm => [FlightPattern.FigureEight, FlightPattern.GlideHigh, FlightPattern.Wave, FlightPattern.FallingLeaf, FlightPattern.BigCircle, FlightPattern.TaskbarPatrol],
        ActivityLevel.Medium => [FlightPattern.FigureEight, FlightPattern.GlideHigh, FlightPattern.Wave, FlightPattern.FallingLeaf, FlightPattern.BigCircle, FlightPattern.TaskbarPatrol,
            FlightPattern.Dive, FlightPattern.SpiralUp, FlightPattern.Zigzag],
        _ => Enum.GetValues<FlightPattern>(),
    };

    /// <summary>Which way to fly a pattern from <paramref name="body"/> (physical px): (±1, ±1) mirrors, or null if it doesn't fit.</summary>
    /// Tries the board's shape first (sideways toward the side with more room), then mirrored up/down, then the other side.
    /// The whole path must stay inside <paramref name="work"/>, and a flight that ends somewhere new must not end on
    /// anything in <paramref name="avoid"/> (the pointer, where you type).</summary>
    public static Vector2? Plan(FlightPattern p, Geometry.RectF body, Geometry.RectF work, float dpiScale, IReadOnlyList<Geometry.RectF> avoid)
    {
        // Seated on the taskbar, peeking or perched she pokes out of the work area; a flight starts from inside it.
        body = body with
        {
            X = Math.Clamp(body.X, work.X, Math.Max(work.X, work.Right - body.Width)),
            Y = Math.Clamp(body.Y, work.Y, Math.Max(work.Y, work.Bottom - body.Height)),
        };
        float toward = body.X + body.Width / 2 > work.X + work.Width / 2 ? -1 : 1;
        foreach (var dir in new Vector2[] { new(toward, 1), new(toward, -1), new(-toward, 1), new(-toward, -1) })
            if (Fits(p, body, work, dpiScale, avoid, dir)) return dir;
        return null;
    }

    private static bool Fits(FlightPattern p, Geometry.RectF body, Geometry.RectF work, float dpi, IReadOnlyList<Geometry.RectF> avoid, Vector2 dir)
    {
        const int Samples = 120;
        float sizeDip = body.Width / dpi;
        for (int i = 0; i <= Samples; i++)
        {
            var o = Offset(p, i / (float)Samples, sizeDip) * dir * dpi;
            if (!work.Contains(body with { X = body.X + o.X, Y = body.Y + o.Y })) return false;
        }
        var end = Offset(p, 1, sizeDip) * dir * dpi;
        if (end.Length() < 1) return true;   // a loop: she ends where she already was
        var endRect = body with { X = body.X + end.X, Y = body.Y + end.Y };
        foreach (var a in avoid)
            if (endRect.Intersects(a)) return false;
        return true;
    }

    /// <summary>The ramp: a tenth of the flight to reach speed, a tenth to stop.</summary>
    public const float Ramp = 0.1f;

    /// <summary>
    /// CI 46451730794: the sheet's paced motion never starts (it loops forever); she flies it once, from rest, so her
    /// speed ramps up over the first <see cref="Ramp"/> of the time and down over the last (a trapezoid), the same speed
    /// in between. Time (0–1) in, the fraction of the way out; the path is the sheet's.
    /// </summary>
    public static float Ease(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        float v = 1f / (1f - Ramp);   // the top speed, so the whole way is 1
        if (t < Ramp) return v * t * t / (2 * Ramp);
        if (t > 1 - Ramp) { float u = 1 - t; return 1 - v * u * u / (2 * Ramp); }
        return v * (t - Ramp / 2);
    }

    /// <summary>How long a pattern takes (the sheet's <c>dur</c>).</summary>
    public static float Seconds(FlightPattern p) => Of(p)?.Seconds ?? 6f;
}
