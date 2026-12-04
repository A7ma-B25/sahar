namespace Sahar.Core.Jobs;

/// <summary>0.32 one search result: the link is made by our code, the title and the excerpt are the site's words (data, never orders).</summary>
public sealed record SearchHit(string Url, string Title, string Excerpt);

/// <summary>One search's outcome: ok | none | blocked | offline | limit | busy. Hits only with ok. The provider seam is one function,
/// <c>Func&lt;string, CancellationToken, Task&lt;SearchReply&gt;&gt;</c>.</summary>
public sealed record SearchReply(string Code, IReadOnlyList<SearchHit> Hits);

/// <summary>A fact whose quote the code found on the page.</summary>
public sealed record ResearchNote(int N, string Url, string Title, string Fact, string Quote);

/// <summary>The nearest text when nothing is certain: at most 300 characters, word for word.</summary>
public sealed record NearPiece(string Url, string Title, string Text);

/// <summary>What a local research keeps between its steps (encrypted; no page text).</summary>
public sealed record ResearchWork(IReadOnlyList<string> Queries, bool Searched, IReadOnlyList<SearchHit> Pages,
    IReadOnlyList<string> Done, IReadOnlyList<ResearchNote> Notes, int Opened, long WorkMs, NearPiece? Near = null);

public sealed record InsideEnd(string Code, ResearchReport? Report, VerifiedReport? Verified);

/// <summary>How a local research ended; the codes are stored and never mixed (spec §8.1).</summary>
public static class InsideCode
{
    public const string Ok = "ok", Nothing = "nothing", None = "none", Blocked = "search-blocked", Offline = "offline",
        Limit = "search-limit", NoPages = "no-pages", LocalOnly = "local-only", Slot = "slot", Load = "inside-load", Weak = "wiki-weak";
}
