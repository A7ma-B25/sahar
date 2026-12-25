namespace Sahar.Core.Find;

/// <summary>How far the page view is with a load: its text was read to the end (<paramref name="Parsed"/>, its pictures and scripts may
/// still come); the load ended (<paramref name="Done"/>), well (<paramref name="Ok"/>) and with this answer (<paramref name="Status"/>, 0: none).</summary>
public readonly record struct PageState(bool Parsed, bool Done, bool Ok, int Status);

/// <summary>
/// 25/12: what one look at the engine's page means, and when its full page is asked. Before, a search waited for every file of the page
/// and called its own 8 s limit «ما في نت»; now the links count as soon as the page's text is there, and a page that was still coming
/// is <see cref="FindCode.Slow"/>. Pure.
/// </summary>
public static class SearchLook
{
    /// <summary>Null: look again in a moment.</summary>
    /// <param name="read">the links in what is there now (<see cref="ResultLinks.Read"/>).</param>
    /// <param name="late">its time is up: there is no other look.</param>
    /// <param name="draws">the page draws its links by script after it loads (the full page).</param>
    public static SearchReply? At(SearchReply read, PageState page, bool late, bool draws)
    {
        if (read.Code == FindCode.Blocked) return read;
        if (page is { Done: true, Status: not (0 or 200) }) return new(FindCode.Blocked, []);   // the engine refused: never read as «nothing found»
        if (read.Hits.Count > 0 && (page.Parsed || late || read.Hits.Count >= FindLimits.Links)) return read;
        if (page is { Done: true, Ok: false, Status: 0 }) return new(FindCode.Offline, []);
        if (page is { Done: true, Ok: false }) return new(FindCode.Slow, []);   // cut in the middle: not «nothing found»
        if (page.Done && (late || !draws)) return new(FindCode.None, []);
        return late ? new(FindCode.Slow, []) : null;
    }

    /// <summary>The light page refused or was empty: the full one may still have it. Not on a slow or cut line: it is far heavier.</summary>
    public static bool AsksFull(string light) => light is FindCode.Blocked or FindCode.None;

    /// <summary>The full page counts when it has links; else what the light one said stands.</summary>
    public static SearchReply Best(SearchReply light, SearchReply full) => full.Code == FindCode.Ok ? full : light;
}
