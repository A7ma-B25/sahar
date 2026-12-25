using System.Net;
using System.Text.RegularExpressions;
using Sahar.Core.Jobs;

namespace Sahar.Core.Find;

/// <summary>
/// 0.32.1 (probe 1) the links on the search engine's result page, as <c>tools/lab/SearchProbe/ProbeParts.cs</c> took them:
/// the normal DuckDuckGo page, anchors marked <c>result-title-a</c>, at most 10, each once, in the engine's order. Ads and
/// the engine's own links are out; its redirect links are unwrapped; only https pages of public hosts stay.
/// </summary>
public static class ResultLinks
{
    private static readonly Uri Engine = new("https://duckduckgo.com/");
    private static readonly Regex Anchor = new("<a\\s(?:[^>\"']|\"[^\"]*\"|'[^']*')*>", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);
    private static readonly Regex Attribute = new("\\s(class|href|data-testid)\\s*=\\s*(\"[^\"]*\"|'[^']*')", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);
    private static readonly Regex Tag = new("<[^>]*>", RegexOptions.NonBacktracking);
    // By markup, inside a tag: a result that only talks about a captcha is not one.
    private static readonly Regex Captcha = new("<[^<>]*(?:anomaly-modal|challenge-form|g-recaptcha|h-captcha|cf-challenge|cf-turnstile)[^<>]*>", RegexOptions.IgnoreCase | RegexOptions.NonBacktracking);

    /// <summary>25/12: the engine's light page for <paramref name="query"/> (32 KB, no script draws it), asked first: on his line the normal
    /// one never came within its time. <paramref name="engine"/>: as in <see cref="SearchUrl"/>.</summary>
    public static string LightUrl(string query, string? engine = null) =>
        (Test(engine) is { } test ? test + "html/" : "https://html.duckduckgo.com/html/") + "?q=" + Uri.EscapeDataString(query);

    /// <summary>The UI test's fake engine, with its last slash; null: the real one.</summary>
    private static string? Test(string? engine) =>
        engine is { Length: > 0 } && UrlGuard.PublicHost(engine) ? new Uri(engine).GetLeftPart(UriPartial.Authority) + "/" : null;

    /// <summary>The search page for <paramref name="query"/>. <paramref name="engine"/>: the UI test's fake engine
    /// (<c>SAHAR_TEST_ENGINE</c>, read in test mode only); anything but a public https address is ignored.</summary>
    public static string SearchUrl(string query, string? engine = null) =>
        (Test(engine) ?? Engine.ToString()) + "?ia=web&q=" + Uri.EscapeDataString(query);

    /// <summary>ok with the hits; blocked on a robot check; none for anything else (no results, or a page we cannot read).</summary>
    public static SearchReply Read(string html)
    {
        if (Robot(html)) return new(FindCode.Blocked, []);
        var hits = new List<SearchHit>();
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
            if (Decode(href) is not { } url || hits.Any(h => h.Url == url)) continue;
            int close = html.IndexOf("</a>", a.Index + a.Length, StringComparison.OrdinalIgnoreCase);
            var title = close < 0 ? "" : WebUtility.HtmlDecode(Tag.Replace(html[(a.Index + a.Length)..close], "")).Trim();
            hits.Add(new SearchHit(url, title.Length > 200 ? title[..200] : title, ""));
            if (hits.Count == FindLimits.Links) break;
        }
        return new(hits.Count > 0 ? FindCode.Ok : FindCode.None, hits);
    }

    /// <summary>A robot check («are you human?») in the page's markup.</summary>
    public static bool Robot(string html) => Captcha.IsMatch(html);

    /// <summary>The page behind a result link: an https page of a public host, never the engine's own; null: none.</summary>
    private static string? Decode(string href)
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
}
