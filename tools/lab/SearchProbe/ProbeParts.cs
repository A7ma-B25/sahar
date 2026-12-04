using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using Sahar.Core.Jobs;
using Sahar.Core.Text;

namespace Sahar.Lab;

/// <summary><paramref name="Pattern"/> is for folded text (ArabicFold) and counts only within 150 characters of a word of
/// <paramref name="Near"/> (empty: anywhere). <paramref name="Yes"/> / <paramref name="No"/>: examples, for the tests.</summary>
public sealed record Question(int Id, string Lang, string Kind, string[] Queries, string[] Topic, string[] Near, string Pattern, string Yes, string No);

public sealed record Row(int Q, string Lang, string Kind, string Status, int Http, int Searches, int Hits, int Tried, int Opened, int Rendered,
    int Walls, int Useful, int Answered, long SearchMs, long PagesMs, long TotalMs);

public sealed record Summary(int Asked, int Answered, int AnsweredAr, int AnsweredEn, long MedianMs, bool Pass, IReadOnlyDictionary<string, int> Status);

/// <summary>The parts of the search probe that need no browser and no net.</summary>
public static class ProbeParts
{
    public const int EnoughChars = 300;
    private const int MaxLinks = 10, MaxPages = 6, PerSite = 2, NearBy = 150, AnswersWanted = 16, MaxMedianMs = 12000;
    private static readonly Uri Engine = new("https://duckduckgo.com/");
    private static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = true };
    private static readonly Regex Anchor = new("<a\\s(?:[^>\"']|\"[^\"]*\"|'[^']*')*>", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);
    private static readonly Regex Attribute = new("\\s(class|href|data-testid)\\s*=\\s*(\"[^\"]*\"|'[^']*')", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);
    // by markup, inside a tag: a result that only talks about a captcha is not one
    private static readonly Regex Captcha = new("<[^<>]*(?:anomaly-modal|challenge-form|g-recaptcha|h-captcha|cf-challenge|cf-turnstile)[^<>]*>", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);
    private static readonly Regex Nothing = new("<[^<>]*(?:class=[\"'][^\"'<>]*no-results?[\"' ]|data-testid=[\"']no-results)", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);

    public static IReadOnlyList<Question> Questions(string json) => JsonSerializer.Deserialize<Question[]>(json, Json) ?? [];

    /// <summary>The page behind a result link: an https page of a public host, never the engine's own (that drops its ads); null: none.</summary>
    public static string? Decode(string href)
    {
        if (href.Length == 0 || !Uri.TryCreate(Engine, href, out var uri)) return null;
        var target = uri.AbsoluteUri;
        if (Engines(uri))
        {
            if (uri.AbsolutePath != "/l/") return null;
            var pair = uri.Query.TrimStart('?').Split('&').FirstOrDefault(p => p.StartsWith("uddg=", StringComparison.Ordinal));
            if (pair is null) return null;
            target = Uri.UnescapeDataString(pair[5..]);   // once: an Arabic link stays encoded inside
            if (!Uri.TryCreate(target, UriKind.Absolute, out var page) || Engines(page)) return null;
            target = page.AbsoluteUri;
        }
        return UrlGuard.PublicHost(target) ? target : null;
    }

    private static bool Engines(Uri u) => u.IsAbsoluteUri && (u.Host == Engine.Host || u.Host.EndsWith("." + Engine.Host, StringComparison.OrdinalIgnoreCase));

    /// <summary>Both pages: class «result__a» (html.) and data-testid «result-title-a» (normal); at most 10, each once.</summary>
    public static IReadOnlyList<string> Links(string html)
    {
        var found = new List<string>();
        foreach (Match a in Anchor.Matches(html))
        {
            string cls = "", href = "", id = "";
            foreach (Match m in Attribute.Matches(a.Value))
            {
                var value = WebUtility.HtmlDecode(m.Groups[2].Value[1..^1]);
                switch (m.Groups[1].Value.ToLowerInvariant())
                {
                    case "class": cls = value; break;
                    case "href": href = value; break;
                    default: id = value; break;
                }
            }
            if (id != "result-title-a" && !cls.Split(' ').Contains("result__a")) continue;
            if (Decode(href) is { } url && !found.Contains(url)) found.Add(url);
            if (found.Count == MaxLinks) break;
        }
        return found;
    }

    /// <summary>offline, ok, captcha, none, or blocked (any other answer: a refusal is never read as «nothing found»).</summary>
    public static string Status(int http, string html) =>
        http == 0 ? "offline"
        : http == 200 && Links(html).Count > 0 ? "ok"
        : Challenge(html) ? "captcha"
        : http == 200 && Nothing.IsMatch(html) ? "none"
        : "blocked";

    public static bool Challenge(string html) => Captcha.IsMatch(html);

    /// <summary>The best 6 as the engine ordered them, at most 2 of one site (a burst on one site is what blocked the earlier probe).</summary>
    public static IReadOnlyList<string> Pick(IReadOnlyList<string> urls)
    {
        var sites = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var picked = new List<string>();
        foreach (var url in urls)
        {
            var host = new Uri(url).Host;
            if (host.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) host = host[4..];
            if ((sites[host] = sites.GetValueOrDefault(host) + 1) <= PerSite) picked.Add(url);
            if (picked.Count == MaxPages) break;
        }
        return picked;
    }

    public static int UsefulChars(string text) => text.Count(c => !char.IsWhiteSpace(c));

    public static bool Useful(string text, Question q) => UsefulChars(text) >= EnoughChars && Fold(text) is var folded && q.Topic.Count(w => Has(folded, w)) >= 2;

    public static bool Answered(string text, Question q)
    {
        var folded = Fold(text);
        try
        {
            foreach (Match m in Regex.Matches(folded, q.Pattern, RegexOptions.CultureInvariant, TimeSpan.FromSeconds(2)))
            {
                int from = Math.Max(0, m.Index - NearBy), to = Math.Min(folded.Length, m.Index + m.Length + NearBy);
                var around = folded[from..to];
                if (q.Near.Length == 0 || q.Near.Any(n => around.Contains(Fold(n), StringComparison.Ordinal))) return true;
            }
        }
        catch (RegexMatchTimeoutException) { }
        return false;
    }

    private static string Fold(string s) => ArabicFold.Fold(s);

    /// <summary>The word at the start of a word; an Arabic one also behind و ف ب ك ل and «ال».</summary>
    private static bool Has(string folded, string word) =>
        Regex.IsMatch(folded, @"(?<![\p{L}\p{N}])" + (word[0] > 127 ? "[وفبكل]{0,2}(?:ال)?" : "") + Regex.Escape(Fold(word)), RegexOptions.CultureInvariant);

    /// <summary>The median is of the questions that were searched: a block that comes back in 8 ms must not look fast.</summary>
    public static Summary Count(IReadOnlyList<Row> rows, int planned)
    {
        var ms = rows.Where(r => r.Status == "ok").Select(r => r.SearchMs + r.PagesMs).Order().ToList();
        long median = ms.Count == 0 ? 0 : (ms[(ms.Count - 1) / 2] + ms[ms.Count / 2]) / 2;
        int answered = rows.Sum(r => r.Answered);
        return new(rows.Count, answered, rows.Where(r => r.Lang == "ar").Sum(r => r.Answered), rows.Where(r => r.Lang == "en").Sum(r => r.Answered),
            median, rows.Count == planned && answered >= AnswersWanted && median <= MaxMedianMs, rows.GroupBy(r => r.Status).ToDictionary(g => g.Key, g => g.Count()));
    }
}
