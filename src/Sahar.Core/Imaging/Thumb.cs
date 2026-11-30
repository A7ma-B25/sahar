namespace Sahar.Core.Imaging;

/// <summary>A picture in memory: top-down BGRA, opaque.</summary>
public readonly record struct ThumbImage(byte[] Bgra, int Width, int Height);

/// <summary>
/// 0.24 her eyes: his front window made small in memory before her brain sees it (a glance fits 768 px on its long side,
/// a deeper look 1280 px: fewer picture tokens, less work for the GPU or CPU), and a coarse hash so the same picture is
/// never asked about twice in a row. Nothing here touches the disk. Pure.
/// </summary>
public static class Thumb
{
    public const int GlanceSide = 768, DeepSide = 1280;

    /// <summary>The size that fits <paramref name="max"/> on the long side (never larger than the picture; at least 1×1).</summary>
    public static (int Width, int Height) Fit(int width, int height, int max)
    {
        if (width <= max && height <= max) return (width, height);
        double k = (double)max / Math.Max(width, height);
        return (Math.Max(1, (int)Math.Round(width * k)), Math.Max(1, (int)Math.Round(height * k)));
    }

    /// <summary>An area average down to fit <paramref name="max"/> (alpha dropped: every pixel opaque).</summary>
    public static ThumbImage Downscale(ReadOnlySpan<byte> bgra, int width, int height, int max)
    {
        if (width <= 0 || height <= 0 || bgra.Length < width * height * 4) throw new ArgumentException("bad size");
        var (w, h) = Fit(width, height, max);
        var dst = new byte[w * h * 4];
        for (int dy = 0; dy < h; dy++)
        {
            int y0 = (int)((long)dy * height / h), y1 = Math.Max(y0 + 1, (int)((long)(dy + 1) * height / h));
            for (int dx = 0; dx < w; dx++)
            {
                int x0 = (int)((long)dx * width / w), x1 = Math.Max(x0 + 1, (int)((long)(dx + 1) * width / w));
                long b = 0, g = 0, r = 0, n = 0;
                for (int y = y0; y < y1; y++)
                {
                    int row = y * width * 4;
                    for (int x = x0; x < x1; x++)
                    {
                        int i = row + x * 4;
                        b += bgra[i]; g += bgra[i + 1]; r += bgra[i + 2];
                        n++;
                    }
                }
                int o = (dy * w + dx) * 4;
                dst[o] = (byte)(b / n); dst[o + 1] = (byte)(g / n); dst[o + 2] = (byte)(r / n); dst[o + 3] = 255;
            }
        }
        return new ThumbImage(dst, w, h);
    }

    /// <summary>A coarse fingerprint (16×16 grey cells, 4 bits each, FNV-1a): equal for the same picture, different once
    /// a part of it really changed.</summary>
    public static ulong Hash(ReadOnlySpan<byte> bgra, int width, int height)
    {
        var small = Downscale(bgra, width, height, 16);
        ulong h = 14695981039346656037UL;
        void Mix(byte v) { h ^= v; h *= 1099511628211UL; }
        Mix((byte)small.Width);
        Mix((byte)small.Height);
        for (int i = 0; i < small.Bgra.Length; i += 4)
            Mix((byte)((small.Bgra[i] * 29 + small.Bgra[i + 1] * 150 + small.Bgra[i + 2] * 77) >> 12));
        return h;
    }
}
