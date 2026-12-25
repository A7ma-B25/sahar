using Sahar.Core.Mind.Eyes;

namespace Sahar.Core.Find;

/// <summary>
/// 0.32.1 his Chrome (spec §6): whether she may read the page in front of him. <see cref="EyeRules"/> on the window and on
/// the page's title, then: bank, payment or sign-in words in the site's host and path (24/12: first, whatever is in the page), a
/// password box anywhere in the page, a private window (told by the browser's own controls: the title may say nothing), and a page
/// that is not http(s) (chrome:, file:, view-source:). Null = it could not tell = refuse. The engine asks before the read and again after it, and
/// <see cref="Same"/> must hold between the two. Pure; returns a fixed code, never a title or a link.
/// </summary>
public static class ChromeRules
{
    public const string Ok = EyeRules.Ok, NotWeb = "not-web", Changed = "changed";

    public static string Check(WindowFacts w, bool? anyPasswordField, string? url, string title, IReadOnlyList<string> blocked, bool? incognito)
    {
        string Rule(WindowFacts f) => EyeRules.Check(f, blocked).Reason;
        var why = Rule(w);
        if (why == Ok && !string.IsNullOrWhiteSpace(title)) why = Rule(w with { Title = title });
        if (why == Ok && Web(url) is { } u)
            why = u.Host.Contains("bank", StringComparison.OrdinalIgnoreCase) ? "bank"   // alrajhibank.com: one word for EyeRules
                : Rule(w with { Title = u.Host + " " + Uri.UnescapeDataString(u.AbsolutePath) });   // not the query: that is what he searched for
        if (why != Ok) return why;
        if (Box(anyPasswordField) is var box && box != Ok) return box;
        if (incognito != false) return incognito == true ? "private" : "unsure";
        return url is null ? "unsure" : Web(url) is null ? NotWeb : Ok;
    }

    /// <summary>The find code for a refusal of <see cref="Check"/> (or <see cref="Changed"/>): a password, payment or sign-in
    /// page or a private window → <see cref="FindCode.Private"/>; Chrome on her block list → <see cref="FindCode.ChromeBlocked"/>;
    /// anything else she could not make sure of keeps its own code (she says she could not read the page).</summary>
    public static string Code(string why) => why switch
    {
        "password-field" or "password-manager" or "bank" or "login" or "private" => FindCode.Private,
        "blocked" => FindCode.ChromeBlocked,
        _ => why,
    };

    /// <summary>What a password box anywhere in a window or a page means, focused or not; null = it could not tell.</summary>
    public static string Box(bool? anyPasswordField) => anyPasswordField switch { false => Ok, true => "password-field", null => "unsure" };

    /// <summary>25/12: a split window shows two pages, and the picture takes both: the address rule (<see cref="Check"/>) for every web page on
    /// show that is at least a quarter of the biggest one (smaller = a frame inside a page, not one he is on).</summary>
    public static string Shown(WindowFacts w, IReadOnlyList<(string Url, long Area)> pages, IReadOnlyList<string> blocked)
    {
        long biggest = pages.Count == 0 ? 0 : pages.Max(p => p.Area);
        foreach (var (url, area) in pages)
            if (OnShow(area, biggest) && Check(w, false, url, "", blocked, false) is var why && why != Ok) return why;
        return Ok;
    }

    private static bool OnShow(long area, long biggest) => area > 0 && area * 4 >= biggest;

    /// <summary>25/12: two pages side by side. Only then is the whole window searched for a password box: Firefox keeps the tabs behind in
    /// the same tree, and a box in one of them refused the plain page in front.</summary>
    public static bool Split(IReadOnlyList<(string Url, long Area)> pages) => pages.Count > 1 && pages.Max(p => p.Area) is var biggest && pages.Count(p => OnShow(p.Area, biggest)) > 1;

    /// <summary>24/12: what <see cref="Check"/> means for the picture of the window: the reason she does not take it, or null. A bank or
    /// sign-in address: never. What the page could not make sure of (no address read, a password box in it): when he asked and it stays on
    /// the laptop, only the words stay out and the window's own rules decide; online, or on her own, in doubt she does not look.</summary>
    public static string? Picture(string why, EyeLook look) => why switch
    {
        Ok => null,
        "password-field" or "unsure" or NotWeb when look == EyeLook.Asked => null,
        NotWeb => "unsure",
        _ => why,
    };

    /// <summary>UI find (CI 47302576213): read his page once more? Only after a read that could not be done (null: a cold
    /// Chrome still building its tree failed a call, or another read held the lock) or found no page yet (nothing), and only
    /// while a second's wait and one more read (its 2 s call limit + 1 s to connect) fit in <paramref name="limit"/>.</summary>
    public static bool ReadAgain(string? code, TimeSpan took, TimeSpan limit) =>
        code is null or FindCode.Nothing && took + TimeSpan.FromSeconds(4) <= limit;

    /// <summary>UI find round 5 (CI 47325599081): the engine log for a read of his page that is not ok: its code, the Chrome
    /// windows seen, the reads and the failed calls, and in the last read the documents, those off screen and those with a web
    /// address. Codes and counts only.</summary>
    public static string MissLine(string code, int windows, int tries, int failed, int docs, int offscreen, int web, string addr, long ms) => FormattableString.Invariant(
        $"chrome: read {(code.Length > 0 && code.All(c => c is >= 'a' and <= 'z' or '-') ? code : "other")} windows={windows} tries={tries} failed={failed} docs={docs} offscreen={offscreen} web={web} addr={(addr is "none" or "web" or "chrome" or "about" ? addr : "other")} ms={ms}");

    /// <summary>UI find round 6: the kind of a document's address for <see cref="MissLine"/> (none, web, chrome, about,
    /// other), never the address.</summary>
    public static string AddrKind(string? address) =>
        string.IsNullOrEmpty(address) ? "none"
        : address.StartsWith("https://", StringComparison.OrdinalIgnoreCase) || address.StartsWith("http://", StringComparison.OrdinalIgnoreCase) ? "web"
        : address.StartsWith("chrome", StringComparison.OrdinalIgnoreCase) ? "chrome"
        : address.StartsWith("about:", StringComparison.OrdinalIgnoreCase) ? "about"
        : "other";

    /// <summary>The same page: the scheme and the #part do not count. Null on either side = not the same.</summary>
    public static bool Same(string? a, string? b)
    {
        static string? Key(string? x) => Web(x) is { } u ? u.Host + ":" + (u.IsDefaultPort ? "" : u.Port.ToString()) + u.PathAndQuery : null;
        return Key(a) is { } k && k == Key(b);
    }

    private static Uri? Web(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || u.Scheme == Uri.UriSchemeHttp) && u.Host.Length > 0 ? u : null;
}
