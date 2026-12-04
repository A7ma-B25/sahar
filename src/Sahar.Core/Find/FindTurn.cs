using System.Text;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Settings;

namespace Sahar.Core.Find;

/// <summary>Everything one find needs. <see cref="Fetch"/>: the safe page reader (null: not read). <see cref="Online"/>: null
/// when the online brain may not answer. <see cref="TakeSearch"/>: <see cref="SearchQuota.Take"/>. <see cref="WebOk"/>: may she
/// open web pages now (false under «محلي فقط» without the web setting). <see cref="Idle"/>: done when no other turn runs
/// (Deeper waits for it before its one answer call); null: never waits.</summary>
public sealed record FindDeps(IFindWindow Window, Func<string, CancellationToken, Task<FindPage?>> Fetch,
    Func<LlmRequest, CancellationToken, IAsyncEnumerable<string>> Local, Func<LlmRequest, CancellationToken, IAsyncEnumerable<string>>? Online,
    Func<bool> BrainLoaded, Func<string> TakeSearch, Func<bool> WebOk, int ContextTokens, TimeProvider Clock,
    Func<CancellationToken, Task>? Idle = null);

/// <summary>
/// 0.32.1 B6 one «دوّري», start to end: queries (the brain only if already loaded, else his words) → search (the second query
/// <see cref="FindLimits.Gap"/> later; a first block or no net ends it) → read the pages together, a thin one rendered by her
/// window → the best pieces → <b>one</b> answer call → only checked sentences out. Every stage has its cap and keeps what it
/// has at the cap; the whole is <see cref="FindLimits.Total"/>. His cancel ends every stage and closes her window. Chrome and
/// the page in front of him are always answered by the local brain. Pure: everything outside comes through
/// <see cref="FindDeps"/>; never logs.
/// </summary>
public sealed class FindTurn(FindDeps d)
{
    private const int Thin = 400, PerSite = 2, DeeperQueries = 4, DeeperPages = 20;

    /// <summary>What the turn has so far, for an honest end at the cap.</summary>
    private sealed class Run
    {
        public IReadOnlyList<SearchHit> Links = [];
        public FindStream? Stream;

        /// <summary>The checked items so far (<see cref="FindAnswer.Partial"/>), or none and the nearest links.</summary>
        public FindAnswer Late() => Stream?.End(FindCode.Time) is { Items.Count: > 0 } a ? a : new FindAnswer(FindCode.Time, [], Sources(Links));
    }

    /// <summary><paramref name="phase"/> gets <see cref="FindWords.Searching"/>, <see cref="FindWords.Reading"/>,
    /// <see cref="FindWords.Thinking"/>; <paramref name="partial"/> the whole checked text so far.</summary>
    public async Task<FindAnswer> RunAsync(FindRequest r, Action<string> phase, Action<string> partial, CancellationToken ct)
    {
        bool deeper = r.Kind == FindKind.Deeper;
        using var total = CancellationTokenSource.CreateLinkedTokenSource(ct);
        using var timer = Timer(total, deeper ? FindLimits.Deeper : FindLimits.Total);
        var run = new Run();
        try
        {
            return r.Kind switch
            {
                FindKind.ThisPage => await ThisPage(r.Question, run, phase, partial, total.Token),
                FindKind.Chrome => await Chrome(r.Question, run, phase, partial, total.Token),
                _ => await Web(r.Question, deeper, run, phase, partial, total.Token),
            };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            if (r.Kind is FindKind.Hers or FindKind.Deeper) await d.Window.StopAsync();
            return Empty(FindCode.Stopped);
        }
        catch (OperationCanceledException) when (total.IsCancellationRequested)
        {
            return run.Late();
        }
    }

    private async Task<FindAnswer> Web(string q, bool deeper, Run run, Action<string> phase, Action<string> partial, CancellationToken token)
    {
        if (!d.WebOk()) return Empty(FindCode.LocalOnly);
        phase(FindWords.Searching);
        var queries = await Queries(q, mayOnline: true, token);
        if (deeper) queries = [.. queries.Concat(FindQuery.FromWords(q)).Distinct().Take(DeeperQueries)];
        var (code, hits) = await Search(queries, token);
        if (!d.WebOk()) return Empty(FindCode.LocalOnly);
        run.Links = Pick(hits, deeper ? DeeperPages : FindLimits.Pages);
        if (run.Links.Count == 0) return Empty(code == FindCode.Ok ? FindCode.None : code);

        phase(FindWords.Reading(run.Links.Count));
        var pages = await Read(run.Links, token);
        if (!d.WebOk()) return Empty(FindCode.LocalOnly);
        if (deeper && d.Idle is { } idle) await idle(token);   // gathered; the one answer call waits for the brain to be free
        phase(FindWords.Thinking);
        return await Answer(q, pages, mayOnline: true, run, partial, token);
    }

    private async Task<FindAnswer> Chrome(string q, Run run, Action<string> phase, Action<string> partial, CancellationToken token)
    {
        if (!d.WebOk()) return Empty(FindCode.LocalOnly);
        phase(FindWords.Searching);
        var queries = await Queries(q, mayOnline: false, token);
        if (queries.Count == 0) return Empty(FindCode.None);
        if (!d.WebOk()) return Empty(FindCode.LocalOnly);
        if (d.TakeSearch() != FindCode.Ok) return Empty(FindCode.Busy);
        SearchReply reply;
        using (var cap = CancellationTokenSource.CreateLinkedTokenSource(token))
        using (Timer(cap, FindLimits.SearchCap))
        {
            try { reply = await d.Window.ChromeSearchAsync(queries[0], cap.Token); }
            catch (Exception) when (!token.IsCancellationRequested) { return Empty(cap.IsCancellationRequested ? FindCode.Time : FindCode.NoChrome); }   // 10 s: slow, not missing
        }
        if (reply.Code != FindCode.Ok) return Empty(reply.Code);
        run.Links = Pick(reply.Hits, FindLimits.ChromePages);

        // his Chrome: the results page in front of him, then each page once, one after the other
        phase(FindWords.Reading(1 + run.Links.Count));
        var pages = new List<FindPage>();
        using (var cap = CancellationTokenSource.CreateLinkedTokenSource(token))
        using (Timer(cap, FindLimits.ReadCap))
            foreach (var url in run.Links.Select(h => h.Url).Prepend(null))
            {
                try
                {
                    var p = await d.Window.ChromeReadAsync(url, cap.Token);
                    // the tab on top must be the site she opened (he may have switched tabs, or it went elsewhere)
                    if (p.Code == FindCode.Ok && Letters(p.Text) > 0 && (url is null || Site(url) is { } s && s == Site(p.Url)))
                        pages.Add(new FindPage(pages.Count + 1, p.Url, p.Title, p.Text));
                }
                catch (Exception) when (!token.IsCancellationRequested) { if (cap.IsCancellationRequested) break; }   // 12 s: the pages so far
            }
        token.ThrowIfCancellationRequested();
        phase(FindWords.Thinking);
        return await Answer(q, pages, mayOnline: false, run, partial, token);
    }

    /// <summary>The page in front of him: one read. Not web traffic, so «محلي فقط» does not stop it.</summary>
    private async Task<FindAnswer> ThisPage(string q, Run run, Action<string> phase, Action<string> partial, CancellationToken token)
    {
        phase(FindWords.Reading(1));
        ChromePage p;
        using (var cap = CancellationTokenSource.CreateLinkedTokenSource(token))
        using (Timer(cap, FindLimits.ThisPage))
        {
            try { p = await d.Window.ChromeReadAsync(null, cap.Token); }
            catch (OperationCanceledException) when (!token.IsCancellationRequested) { return Empty(FindCode.Time); }
            catch (Exception e) when (e is not OperationCanceledException) { return Empty(FindCode.NoChrome); }
        }
        if (p.Code != FindCode.Ok) return Empty(p.Code);
        phase(FindWords.Thinking);
        return await Answer(q, Letters(p.Text) > 0 ? [new FindPage(1, p.Url, p.Title, p.Text)] : [], mayOnline: false, run, partial, token);
    }

    /// <summary>The brain writes the queries only when it is already loaded (or online); at its cap or on any error: his words.</summary>
    private async Task<IReadOnlyList<string>> Queries(string q, bool mayOnline, CancellationToken token)
    {
        var model = mayOnline && d.Online is not null ? d.Online : d.BrainLoaded() ? d.Local : null;
        if (model is null) return FindQuery.FromWords(q);
        using var cap = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var timer = Timer(cap, FindLimits.QueryCap);
        var text = new StringBuilder();
        try
        {
            await foreach (var x in model(FindQuery.Ask(q), cap.Token).WithCancellation(cap.Token)) text.Append(x);
        }
        catch (Exception) when (!token.IsCancellationRequested) { return FindQuery.FromWords(q); }
        return FindQuery.FromModel(text.ToString(), q);
    }

    /// <summary>The code of the first answer (busy: no search allowed; no-window: no answer at all) and every hit.</summary>
    private async Task<(string Code, List<SearchHit> Hits)> Search(IReadOnlyList<string> queries, CancellationToken token)
    {
        var hits = new List<SearchHit>();
        string? first = null;
        using var cap = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var timer = Timer(cap, FindLimits.SearchCap);
        try
        {
            for (int i = 0; i < queries.Count; i++)
            {
                if (i > 0) await Task.Delay(FindLimits.Gap, d.Clock, cap.Token);
                if (!d.WebOk()) break;   // the caller says «محلي فقط»
                if (d.TakeSearch() != FindCode.Ok) { first ??= FindCode.Busy; break; }
                var reply = await d.Window.SearchAsync(queries[i], cap.Token);
                first ??= reply.Code;
                if (reply.Code == FindCode.Ok) hits.AddRange(reply.Hits);
                else if (reply.Code is FindCode.Blocked or FindCode.Offline) break;   // a block is not tried again
            }
        }
        catch (Exception) when (!token.IsCancellationRequested) { first ??= FindCode.NoWindow; }   // 10 s or a broken window: the links so far
        return (first ?? FindCode.NoWindow, hits);
    }

    /// <summary>All pages at once, each with its own cap; a thin one (a shop that loads its prices later) rendered by her window,
    /// at most <see cref="FindLimits.Rendered"/>. A page that fails or runs out of time is left out. Numbered 1… in link order.</summary>
    private async Task<List<FindPage>> Read(IReadOnlyList<SearchHit> links, CancellationToken token)
    {
        var got = new FindPage?[links.Count];
        int renders = 0;
        using (var all = CancellationTokenSource.CreateLinkedTokenSource(token))
        using (Timer(all, FindLimits.ReadCap))
            await Task.WhenAll(links.Select(async (h, i) =>
            {
                try
                {
                    FindPage? p;
                    using (var one = CancellationTokenSource.CreateLinkedTokenSource(all.Token))
                    using (Timer(one, FindLimits.PageCap))
                        p = await d.Fetch(h.Url, one.Token);
                    if (p is not null && Letters(p.Text) < Thin && Interlocked.Increment(ref renders) <= FindLimits.Rendered)
                        using (var one = CancellationTokenSource.CreateLinkedTokenSource(all.Token))
                        using (Timer(one, FindLimits.RenderCap))
                            if (await d.Window.RenderAsync(h.Url, one.Token) is { } text && Letters(text) > Letters(p.Text)) p = p with { Text = text };
                    got[i] = p;
                }
                catch (Exception) { }   // his cancel is seen below
            }));
        token.ThrowIfCancellationRequested();
        return [.. got.OfType<FindPage>().Where(p => Letters(p.Text) > 0).Select((p, i) => p with { N = i + 1 })];
    }

    /// <summary>The one answer call. Online (when given): on an error before any true item, the local brain answers from the
    /// same pages in the same time. At <see cref="FindLimits.AnswerCap"/>: what was checked so far.</summary>
    private async Task<FindAnswer> Answer(string q, List<FindPage> pages, bool mayOnline, Run run, Action<string> partial, CancellationToken token)
    {
        if (pages.Count == 0) return new FindAnswer(FindCode.Nothing, [], Sources(run.Links));
        var pieces = FindPieces.Pick(q, pages, FindLimits.PieceChars(d.ContextTokens));
        bool her = Address.You == Gender.Female;
        using var cap = CancellationTokenSource.CreateLinkedTokenSource(token);
        using var timer = Timer(cap, FindLimits.AnswerCap);
        try
        {
            if (mayOnline && d.Online is { } online)
            {
                run.Stream = new FindStream(q, pages) { Tolerant = true };
                try
                {
                    await Stream(online, FindPrompt.Build(q, pages, pieces, her, grammar: false), run.Stream, partial, cap.Token);
                    return Done(run.Stream.End(FindCode.Ok), pages, pieces);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    if (run.Stream.End(FindCode.Ok) is { Items.Count: > 0 } kept) return kept;
                }
            }
            run.Stream = new FindStream(q, pages);
            try { await Stream(d.Local, FindPrompt.Build(q, pages, pieces, her, grammar: true), run.Stream, partial, cap.Token); }
            catch (Exception e) when (e is not OperationCanceledException) { return new FindAnswer(FindCode.NoBrain, [], Sources(run.Links)); }
            return Done(run.Stream.End(FindCode.Ok), pages, pieces);
        }
        catch (OperationCanceledException) when (!token.IsCancellationRequested) { return run.Late(); }
    }

    private static async Task Stream(Func<LlmRequest, CancellationToken, IAsyncEnumerable<string>> model, LlmRequest request, FindStream stream, Action<string> partial, CancellationToken ct)
    {
        await foreach (var delta in model(request, ct).WithCancellation(ct))
            if (stream.Push(delta) is { } text) partial(text);
    }

    /// <summary>Nothing true: the nearest page (the one whose piece scored best) as its one link.</summary>
    private static FindAnswer Done(FindAnswer a, List<FindPage> pages, IReadOnlyList<FindPiece> pieces)
    {
        if (a.Code != FindCode.Nothing) return a;
        var near = pages.First(p => p.N == (pieces.Count > 0 ? pieces[0].Page : pages[0].N));
        return a with { Sources = [new FindSource(near.Url, near.Title, near.Date)] };
    }

    /// <summary>
    /// Which links are read, as the search probe picked them (lab/0321-search <c>ProbeParts.Pick</c>): the engine's order, each
    /// page once (host without «www.» + path), at most 2 of one site, only https to a public host; at most <paramref name="max"/>.
    /// </summary>
    public static IReadOnlyList<SearchHit> Pick(IEnumerable<SearchHit> hits, int max)
    {
        var sites = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var picked = new List<SearchHit>();
        foreach (var h in hits)
        {
            if (picked.Count == max) break;
            if (!Uri.TryCreate(h.Url, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps || !UrlGuard.PublicHost(h.Url)) continue;
            var host = u.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? u.Host[4..] : u.Host;
            if (!seen.Add(host + u.AbsolutePath.TrimEnd('/'))) continue;
            if ((sites[host] = sites.GetValueOrDefault(host) + 1) <= PerSite) picked.Add(h);
        }
        return picked;
    }

    private static IReadOnlyList<FindSource> Sources(IReadOnlyList<SearchHit> links) => [.. links.Select(h => new FindSource(h.Url, h.Title, null))];

    private static FindAnswer Empty(string code) => new(code, [], []);

    /// <summary>The host without «www.», lower case; null when not a web link. ponytail: a redirect to another host of the same
    /// site (m., a country domain) is dropped too; compare registrable domains if that loses real pages.</summary>
    private static string? Site(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Host.Length > 0 ? (u.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? u.Host[4..] : u.Host).ToLowerInvariant() : null;

    private static int Letters(string text) => text.Count(char.IsLetterOrDigit);

    /// <summary>Cancels <paramref name="cts"/> after <paramref name="after"/> on the turn's clock.</summary>
    private ITimer Timer(CancellationTokenSource cts, TimeSpan after) => d.Clock.CreateTimer(Cancel, cts, after, Timeout.InfiniteTimeSpan);

    private static void Cancel(object? cts)
    {
        try { ((CancellationTokenSource)cts!).Cancel(); }
        catch (ObjectDisposedException) { }   // the stage ended as the timer fired
    }
}
