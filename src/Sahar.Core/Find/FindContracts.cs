namespace Sahar.Core.Find;

/// <summary>0.32.1 «دوّري»: her own window, his Chrome, the page in front of him, or five more minutes on the last question.</summary>
public enum FindKind { Hers, Chrome, ThisPage, Deeper }

/// <summary>His request, parsed by the engine from his whole line (never from the 60-letter clip).</summary>
public sealed record FindRequest(FindKind Kind, string Question);

public sealed record SearchHit(string Url, string Title, string Excerpt);

/// <summary><see cref="Code"/>: one of <see cref="FindCode"/>.</summary>
public sealed record SearchReply(string Code, IReadOnlyList<SearchHit> Hits);

/// <summary>Logged and stored; two causes never share a code.</summary>
public static class FindCode
{
    public const string Ok = "ok", None = "none", Nothing = "nothing", Blocked = "blocked", Offline = "offline",
        Slow = "slow",   // 25/12: the page was still coming when its time was up: a slow line, not «ما في نت»
        Busy = "busy", NoWindow = "no-window", NoChrome = "no-chrome", Refused = "refused",
        NoBrain = "no-brain", Time = "time", Stopped = "stopped",
        // 0.32.1 review: a page his Chrome may not show me (password, bank, incognito), and a gate that is not in use.
        Private = "private", NoGate = "no-gate",
        // Chrome is on her «عيوني» block list; Chrome is not installed (no-chrome: no Chrome window in front of him).
        ChromeBlocked = "chrome-blocked", ChromeMissing = "chrome-missing";
}

public static class FindLimits
{
    public const int Queries = 2, Links = 10, Pages = 6, Rendered = 2, ChromePages = 3, Items = 4, PiecesPerPage = 2;
    public static readonly TimeSpan Total = TimeSpan.FromSeconds(60), QueryCap = TimeSpan.FromSeconds(4),
        SearchCap = TimeSpan.FromSeconds(10), ReadCap = TimeSpan.FromSeconds(12), PageCap = TimeSpan.FromSeconds(8),
        RenderCap = TimeSpan.FromSeconds(6), AnswerCap = TimeSpan.FromSeconds(25), Gap = TimeSpan.FromSeconds(2),
        ThisPage = TimeSpan.FromSeconds(15), Deeper = TimeSpan.FromMinutes(5), StopWithin = TimeSpan.FromSeconds(2);

    /// <summary>Page text the one answer call gets.</summary>
    public static int PieceChars(int contextTokens) => contextTokens >= 8192 ? 12_000 : 5_000;
}

public sealed record ChromePage(string Code, string Title, string Url, string Text);

public sealed record FindItem(int Page, string Quote, string Text);

public sealed record FindSource(string Url, string Title, string? Date);

public sealed record FindAnswer(string Code, IReadOnlyList<FindItem> Items, IReadOnlyList<FindSource> Sources, bool Partial = false);
