using System.Text;
using Sahar.Core.Mind.Eyes;
using Sahar.Core.Senses;

namespace Sahar.Lab.ChromeRead;

public readonly record struct PageLink(string Name, string Address);

/// <summary>The spike's pure parts: no window, no UI Automation.</summary>
public static class PageRules
{
    public const int MaxChars = 200_000, MaxLinks = 500;
    private const int MaxName = 200;
    private static readonly string[] Browsers = ["chrome", "msedge", "firefox"];

    /// <summary>Plain readable text: no control, direction or invisible marks, single spaces, at most one empty line.</summary>
    public static string Clean(string? text, int max = MaxChars)
    {
        if (string.IsNullOrEmpty(text)) return "";
        var b = new StringBuilder(Math.Min(text.Length, max));
        int lines = 0;
        bool space = false;
        foreach (var r in text.EnumerateRunes())
        {
            int c = r.Value;
            if (c == '\n') { lines++; space = false; continue; }
            if (c is 0xFFFC or 0x200B || (Rune.IsWhiteSpace(r) && c != '\r')) { space = true; continue; }   // 200B: a zero-width space parts words
            // Control and direction marks, soft hyphen, BOM, and the invisible «tag» letters.
            // The joiners 200C/200D stay (emoji, Persian).
            if (Rune.IsControl(r) || c is 0xAD or 0x200E or 0x200F or 0x61C or 0xFEFF or (>= 0x202A and <= 0x202E)
                or (>= 0x2060 and <= 0x2069) or (>= 0xE0000 and <= 0xE007F)) continue;
            int gap = b.Length == 0 ? 0 : lines > 0 ? Math.Min(lines, 2) : space ? 1 : 0;
            if (b.Length + gap + r.Utf16SequenceLength > max) break;
            if (gap > 0) b.Append(lines > 0 ? '\n' : ' ', gap);
            b.Append(r.ToString());
            lines = 0;
            space = false;
        }
        return b.ToString();
    }

    /// <summary>The page's web address (http or https, no user name or password), or null when it is not one.</summary>
    public static string? Address(string? raw)
    {
        var s = Clean(raw, 4096);
        if (s.Length == 0 || s.Contains(' ') || s.Contains('\n')) return null;
        if (!s.Contains("://", StringComparison.Ordinal))   // the address bar hides the scheme
        {
            var host = s[..(s.IndexOfAny(['/', '?', '#']) is >= 0 and var i ? i : s.Length)];
            var name = host.Split(':')[0];
            if (host.Contains('@') || (name != "localhost" && !name.Trim('.').Contains('.'))) return null;
            s = "https://" + s;
        }
        if (!Uri.TryCreate(s, UriKind.Absolute, out var u) || (u.Scheme != "http" && u.Scheme != "https") || u.Host.Length == 0) return null;
        return u.UserInfo.Length == 0 ? u.AbsoluteUri : new UriBuilder(u) { UserName = "", Password = "" }.Uri.AbsoluteUri;
    }

    /// <summary>The same page: the scheme and the #part do not count.</summary>
    public static bool Same(string? a, string? b)
    {
        static string? Key(string? x) => Address(x) is { } n && new Uri(n) is var u ? u.Host + ":" + (u.IsDefaultPort ? "" : u.Port.ToString()) + u.PathAndQuery : null;
        return Key(a) is { } k && k == Key(b);
    }

    public static List<PageLink> Links(IEnumerable<(string? Name, string? Address)> raw) =>
        [.. raw.Where(l => l.Address?.Contains("://", StringComparison.Ordinal) == true)
            .Select(l => (Name: Clean(l.Name, MaxName).Replace('\n', ' '), To: Address(l.Address)))
            .Where(l => l.To != null).Select(l => new PageLink(l.Name, l.To!)).Distinct().Take(MaxLinks)];

    /// <summary>"ok", or why she does not read it: EyeRules on the window's title, then on its accessible name (it says
    /// «Incognito» where the title may not), then on the site's host and path.</summary>
    public static string Refuse(string exe, string cls, string? title, string? uiaName, string? address, bool? passwordFocused, IReadOnlyList<string> blocked)
    {
        if (!Browsers.Contains(PrivacyLists.ExeName(exe))) return "not-browser";
        string Rule(string? words) => EyeRules.Check(new WindowFacts { Exe = exe, Class = cls, Title = words, PasswordFocused = passwordFocused }, blocked).Reason;
        var why = Rule(title);
        if (why == EyeRules.Ok && !string.IsNullOrWhiteSpace(uiaName)) why = Rule(uiaName);
        if (why != EyeRules.Ok) return why;
        if (Address(address) is not { } a) return "not-web";
        var u = new Uri(a);
        if (u.Host.Contains("bank", StringComparison.Ordinal)) return "bank";   // alrajhibank.com: one word for EyeRules
        return Rule(u.Host + " " + Uri.UnescapeDataString(u.AbsolutePath));     // not the query: that is what he searched for
    }

    /// <summary>The tree walk's reading, unless it has under 95 % of TextPattern's words (run 47266147142: TextPattern glues
    /// Arabic to the numbers beside it once it was used, and the walk read every page whole).</summary>
    public static string Choose(string byPattern, string byWalk) => Words(byWalk).Length >= Words(byPattern).Length * 0.95 ? byWalk : byPattern;

    public static string[] Words(string text) =>
        [.. text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(w => w.Trim([.. w.Where(c => !char.IsLetterOrDigit(c)).Distinct()]).ToLowerInvariant()).Where(w => w.Length > 0)];

    /// <summary>The share of the expected words found (a word twice must be found twice).</summary>
    public static double Found(string expected, string got) => Missing(expected, got) is var (missing, all) && all == 0 ? 1 : 1 - (double)missing.Count / all;

    public static (List<string> Missing, int All) Missing(string expected, string got)
    {
        var have = Words(got).GroupBy(w => w).ToDictionary(g => g.Key, g => g.Count());
        var missing = new List<string>();
        var want = Words(expected);
        foreach (var w in want)
        {
            if (have.TryGetValue(w, out var n) && n > 0) have[w] = n - 1;
            else missing.Add(w);
        }
        return (missing, want.Length);
    }

    /// <summary>The longest run of expected words in the same order (LCS), as a share of the expected ones.</summary>
    public static double Order(string expected, string got)
    {
        string[] a = Words(expected), b = Words(got);
        if (a.Length == 0) return 1;
        var row = new int[b.Length + 1];
        foreach (var w in a)
        {
            int diagonal = 0;
            for (int j = 1; j <= b.Length; j++)
            {
                int up = row[j];
                row[j] = w == b[j - 1] ? diagonal + 1 : Math.Max(up, row[j - 1]);
                diagonal = up;
            }
        }
        return (double)row[b.Length] / a.Length;
    }
}
