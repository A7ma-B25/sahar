using System.Numerics;
using Sahar.Core.Art;

namespace Sahar.Core.Motion;

/// <summary>
/// 0.25: a path from the owner's motion sheets (an SVG <c>animateMotion</c> path), flattened, and the point a fraction of
/// the way along it — by length, as SVG's default paced motion moves (the same speed all the way). Offsets are from the
/// path's first point, in the sheet's units. Pure.
/// </summary>
public sealed class SheetPath
{
    private readonly Vector2[] _pts;
    private readonly float[] _len;

    public SheetPath(string d)
    {
        var pts = new List<Vector2>();
        Vector2 cur = default, start = default;
        foreach (var c in PathData.Parse(d))
        {
            switch (c.Op)
            {
                case PathOp.MoveTo:
                    cur = start = c.P3;
                    if (pts.Count == 0) pts.Add(cur);
                    break;
                case PathOp.LineTo:
                    pts.Add(cur = c.P3);
                    break;
                case PathOp.CubicTo:
                    for (int i = 1; i <= 24; i++)
                    {
                        float t = i / 24f, u = 1 - t;
                        pts.Add(u * u * u * cur + 3 * u * u * t * c.P1 + 3 * u * t * t * c.P2 + t * t * t * c.P3);
                    }
                    cur = c.P3;
                    break;
                case PathOp.QuadTo:
                    for (int i = 1; i <= 24; i++)
                    {
                        float t = i / 24f, u = 1 - t;
                        pts.Add(u * u * cur + 2 * u * t * c.P1 + t * t * c.P3);
                    }
                    cur = c.P3;
                    break;
                case PathOp.ArcTo:
                    pts.AddRange(Arc(cur, c));
                    cur = c.P3;
                    break;
                case PathOp.Close:
                    pts.Add(cur = start);
                    break;
            }
        }
        if (pts.Count == 0) pts.Add(Vector2.Zero);
        _pts = [.. pts];
        _len = new float[_pts.Length];
        for (int i = 1; i < _pts.Length; i++) _len[i] = _len[i - 1] + Vector2.Distance(_pts[i - 1], _pts[i]);
    }

    public float Length => _len[^1];
    public Vector2 Start => _pts[0];
    public Vector2 End => _pts[^1];

    /// <summary>The point at <paramref name="t"/> (0–1) of the way, by length.</summary>
    public Vector2 At(float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        if (Length <= 0) return _pts[0];
        float s = t * Length;
        int i = Array.BinarySearch(_len, s);
        if (i >= 0) return _pts[i];
        i = ~i;
        if (i >= _pts.Length) return _pts[^1];
        float seg = _len[i] - _len[i - 1];
        return seg <= 0 ? _pts[i] : Vector2.Lerp(_pts[i - 1], _pts[i], (s - _len[i - 1]) / seg);
    }

    /// <summary>The offset from the start at <paramref name="t"/>.</summary>
    public Vector2 Offset(float t) => At(t) - Start;

    /// <summary>SVG's elliptical arc (endpoint form, F.6.5 of the SVG spec) as 48 points.</summary>
    private static IEnumerable<Vector2> Arc(Vector2 p0, PathCommand c)
    {
        var p1 = c.P3;
        float rx = MathF.Abs(c.Radii.X), ry = MathF.Abs(c.Radii.Y);
        if (rx < 1e-6f || ry < 1e-6f || p0 == p1) { yield return p1; yield break; }
        float phi = c.XRotation * MathF.PI / 180f, cos = MathF.Cos(phi), sin = MathF.Sin(phi);
        var d = (p0 - p1) / 2;
        float x1 = cos * d.X + sin * d.Y, y1 = -sin * d.X + cos * d.Y;
        float lambda = x1 * x1 / (rx * rx) + y1 * y1 / (ry * ry);
        if (lambda > 1) { float k = MathF.Sqrt(lambda); rx *= k; ry *= k; }
        float num = rx * rx * ry * ry - rx * rx * y1 * y1 - ry * ry * x1 * x1, den = rx * rx * y1 * y1 + ry * ry * x1 * x1;
        float co = MathF.Sqrt(MathF.Max(0, num / den)) * (c.LargeArc == c.Sweep ? -1 : 1);
        float cx1 = co * rx * y1 / ry, cy1 = -co * ry * x1 / rx;
        var mid = (p0 + p1) / 2;
        float cx = cos * cx1 - sin * cy1 + mid.X, cy = sin * cx1 + cos * cy1 + mid.Y;
        static float Angle(float ux, float uy, float vx, float vy)
        {
            float a = MathF.Atan2(ux * vy - uy * vx, ux * vx + uy * vy);
            return a;
        }
        float th1 = Angle(1, 0, (x1 - cx1) / rx, (y1 - cy1) / ry);
        float dth = Angle((x1 - cx1) / rx, (y1 - cy1) / ry, (-x1 - cx1) / rx, (-y1 - cy1) / ry);
        if (!c.Sweep && dth > 0) dth -= 2 * MathF.PI;
        else if (c.Sweep && dth < 0) dth += 2 * MathF.PI;
        for (int i = 1; i <= 48; i++)
        {
            float a = th1 + dth * i / 48f;
            float ex = rx * MathF.Cos(a), ey = ry * MathF.Sin(a);
            yield return new Vector2(cos * ex - sin * ey + cx, sin * ex + cos * ey + cy);
        }
    }
}

/// <summary>Keyed points (SVG <c>values</c> with <c>keyTimes</c>, linear between them).</summary>
public static class SheetKeys
{
    public static Vector2 At(IReadOnlyList<Key2> keys, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        for (int i = 1; i < keys.Count; i++)
            if (t <= keys[i].T)
            {
                float span = keys[i].T - keys[i - 1].T;
                return span <= 0 ? keys[i].V : Vector2.Lerp(keys[i - 1].V, keys[i].V, (t - keys[i - 1].T) / span);
            }
        return keys[^1].V;
    }

    public static float At(IReadOnlyList<Key1> keys, float t)
    {
        t = Math.Clamp(t, 0f, 1f);
        for (int i = 1; i < keys.Count; i++)
            if (t <= keys[i].T)
            {
                float span = keys[i].T - keys[i - 1].T;
                return span <= 0 ? keys[i].V : keys[i - 1].V + (keys[i].V - keys[i - 1].V) * (t - keys[i - 1].T) / span;
            }
        return keys[^1].V;
    }

    /// <summary>Evenly spaced SVG <c>values</c> (no keyTimes).</summary>
    public static Key1[] Even(params float[] v) => [.. v.Select((x, i) => new Key1(v.Length == 1 ? 0 : i / (float)(v.Length - 1), x))];
}
