using System.Text;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Hands;

namespace Sahar.Core.Find;

/// <summary>
/// 0.32.1 his Chrome: the read page's text made plain, and the result links of a search page he has open. Pure; from the
/// probe-2 lab (<c>tools/lab/ChromeRead/PageRules.cs</c> on <c>lab/0321-chrome</c>).
/// </summary>
public static class ChromeText
{
    public const int Max = 60_000;
    private const int RepeatMin = 20;   // a line this long seen before is a menu or a bar; a short one (a price, "10") may repeat

    /// <summary>Plain readable text: no control, direction or invisible marks, single spaces, at most one empty line, a long
    /// line only once, at most <see cref="Max"/> letters.</summary>
    public static string Clean(string? text)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var b = new StringBuilder();
        foreach (var line in Plain(text).Split('\n'))
        {
            if (line.Length >= RepeatMin && !seen.Add(line)) continue;
            if (b.Length > 0) b.Append('\n');
            b.Append(line);
            if (b.Length >= Max) break;
        }
        if (b.Length <= Max) return b.ToString();
        return b.ToString(0, char.IsHighSurrogate(b[Max - 1]) ? Max - 1 : Max);
    }

    /// <summary>The tree walk's reading, unless it has under 95 % of TextPattern's words (probe 2: TextPattern glues Arabic
    /// to the numbers beside it once it was used, and the walk read every page whole).</summary>
    public static string Choose(string byPattern, string byWalk) => Words(byWalk) >= Words(byPattern) * 0.95 ? byWalk : byPattern;

    /// <summary>A search page's result links: https to a public host, Google's /url wrapper taken off, none of Google's own,
    /// each once, at most <see cref="FindLimits.Links"/>.</summary>
    public static IReadOnlyList<SearchHit> Results(IEnumerable<(string? Name, string? Url)> links) =>
        [.. links.Select(l => (Title: Plain(l.Name).Replace('\n', ' '), Url: HandsRules.HttpsUrl(Unwrap(l.Url))))
            .Where(l => l.Url is { } u && UrlGuard.PublicHost(u) && !Google(u))
            .DistinctBy(l => l.Url).Take(FindLimits.Links).Select(l => new SearchHit(l.Url!, l.Title, ""))];

    private static int Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    private static bool Google(string url) =>
        new Uri(url).Host.Split('.').Any(l => l.StartsWith("google", StringComparison.OrdinalIgnoreCase) || l.Equals("gstatic", StringComparison.OrdinalIgnoreCase));

    /// <summary>google.*/url?q=… or ?url=… → the link inside; anything else as it is.</summary>
    private static string? Unwrap(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || !Google(u.AbsoluteUri) || u.AbsolutePath != "/url") return url;
        foreach (var part in u.Query.TrimStart('?').Split('&'))
            if (part.StartsWith("q=", StringComparison.Ordinal) || part.StartsWith("url=", StringComparison.Ordinal))
                return Uri.UnescapeDataString(part[(part.IndexOf('=') + 1)..]);
        return null;
    }

    /// <summary>The lab's Clean, without the cut.</summary>
    private static string Plain(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var b = new StringBuilder(text.Length);
        int lines = 0;
        bool space = false;
        foreach (var r in text.EnumerateRunes())
        {
            int c = r.Value;
            if (c == '\n') { lines++; space = false; continue; }
            if (c is 0xFFFC or 0x200B || (Rune.IsWhiteSpace(r) && c != '\r')) { space = true; continue; }   // 200B: a zero-width space parts words
            // Control and direction marks, soft hyphen, BOM, and the invisible «tag» letters. The joiners 200C/200D stay.
            if (Rune.IsControl(r) || c is 0xAD or 0x200E or 0x200F or 0x61C or 0xFEFF or (>= 0x202A and <= 0x202E)
                or (>= 0x2060 and <= 0x2069) or (>= 0xE0000 and <= 0xE007F)) continue;
            int gap = b.Length == 0 ? 0 : lines > 0 ? Math.Min(lines, 2) : space ? 1 : 0;
            if (gap > 0) b.Append(lines > 0 ? '\n' : ' ', gap);
            b.Append(r.ToString());
            lines = 0;
            space = false;
        }
        return b.ToString();
    }
}
