using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Sahar.Core.Find;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Settings;

namespace Sahar.Mind.Find;

/// <summary>
/// 0.32.1 E3 «دوّري», the Mind half: one find turn through lane B6's <see cref="FindTurn"/>. Her window and his Chrome are the
/// engine's (each step a <c>browse</c> line, its answer the usual <c>tool-result</c>, served only within that find's caps);
/// pages are read by the SSRF-safe <see cref="PageFetcher"/>. The online brain only for the chat window's own find, never for
/// Chrome or the page in front of him. Her history keeps a fixed line, never the page's words; nothing is learned. Logs codes
/// and counts only.
/// </summary>
internal sealed class FindHost(Func<SaharSettings> settings, ITurnIO io, IMindRuntime runtime, OnlineHost online,
    Func<Tier?> tier, Func<bool> othersBusy, bool testMode)
{
    private static readonly TimeSpan FetchCap = TimeSpan.FromSeconds(8);
    private readonly PageFetcher _pages = Pages(testMode);

    private static PageFetcher Pages(bool testMode)
    {
        var test = TestHosts.FromEnvironment(testMode);
        return new PageFetcher(PageFetcher.CreateHandler(PageFetcher.SystemResolve, test), PageFetcher.SystemResolve, test);
    }

    /// <summary>Runs the find of <paramref name="turn"/>; his cancel throws (the caller sends «cancelled»: no say, no card).</summary>
    public async Task RunAsync(MindMsg turn, MindMsg hello, CancellationToken ct)
    {
        var id = turn.Id!;
        var kind = turn.Kind switch { "chrome" => FindKind.Chrome, "page" => FindKind.ThisPage, "deeper" => FindKind.Deeper, _ => FindKind.Hers };
        var q = turn.Text ?? "";
        var s = settings();
        io.Send(new MindMsg { T = "state", Id = id, Phase = "thinking" });
        // The brain loads while she searches; the first call that needs it waits for it.
        var warm = runtime.Loaded ? Task.CompletedTask : Task.Run(async () => io.Send(new MindMsg { T = "ready", Ready = await runtime.WarmAsync(ct) }), ct);

        string brain = "local";
        ILlm? web = null;
        if (turn.Source == "chat" && turn.Window == true && kind is FindKind.Hers or FindKind.Deeper)
        {
            var chain = online.Chain();
            if (BrainRouter.Decide(new RouteInput("chat", true, turn.Brain, s.MindLocalOnly, s.MindOnlineConsent, q, online.AnyUsable(chain))).Item1 == BrainChoice.Online)
                web = chain.Where(c => online.State.Usable(c.P.Id)).Select(c => online.Client(c.P, c.Key)).FirstOrDefault();
        }

        var titles = new Dictionary<string, string>(StringComparer.Ordinal);
        var deps = new FindDeps(new PipeWindow(io, id, titles),
            async (url, t) =>
            {
                using var cap = CancellationTokenSource.CreateLinkedTokenSource(t);
                cap.CancelAfter(FetchCap);
                if (await _pages.TextAsync(url, cap.Token) is not { } text) return null;
                lock (titles) return new FindPage(0, url, titles.GetValueOrDefault(url, ""), text);
            },
            (r, t) => { brain = "local"; return Stream(runtime, warm, r, t); },
            web is null ? null : (r, t) =>
            {
                if (settings() is not { MindLocalOnly: false, MindOnlineConsent: true }) throw new InvalidOperationException("local only");   // 1أ: turned off while she searched: the local brain answers
                brain = "online";
                return Stream(web, r, t);
            },
            () => runtime.Loaded, () => FindCode.Ok,   // the engine keeps the 2 s gap (it serves each search)
            () => WebRule.Ok(settings()), tier() is null or Tier.Light ? 4096 : 8192, TimeProvider.System,
            async t => { while (othersBusy()) await Task.Delay(250, t); });

        bool answered = false;
        string last = "";
        void Phase(string words) { if (!Volatile.Read(ref answered)) io.Send(new MindMsg { T = "partial", Id = id, Text = words }); }
        void Partial(string text) { last = text; Volatile.Write(ref answered, true); io.Send(new MindMsg { T = "partial", Id = id, Text = text }); }

        var a = await new FindTurn(deps).RunAsync(new FindRequest(kind, q), Phase, Partial, ct);
        ct.ThrowIfCancellationRequested();
        MindLog.Write(FormattableString.Invariant($"find: {a.Code} items={a.Items.Count} sources={a.Sources.Count}{(a.Partial ? " partial" : "")}"));
        if (a.Items.Count > 0 || a.Sources.Count > 0)
            io.Send(new MindMsg { T = "find-card", Id = id, Data = FindCardView.Card(new FindCardData(id, a.Code, a.Items, a.Sources, a.Partial)) });
        bool chrome = kind is FindKind.Chrome or FindKind.ThisPage;
        io.Send(new MindMsg { T = "say", Id = id, Text = answered ? last : FindWords.For(a), Final = true, Brain = brain, Error = a.Code });
        // Spec §12.5: her history keeps a fixed line, the one she said (a Chrome page's words never reach an online brain).
        online.History.Add(q, FindWords.History(a, answered, chrome), brain);
    }

    private static async IAsyncEnumerable<string> Stream(IMindRuntime runtime, Task warm, LlmRequest r, [EnumeratorCancellation] CancellationToken ct)
    {
        await warm;
        await foreach (var d in Stream(runtime.Llm, r, ct)) yield return d;
    }

    /// <summary>The model's words as they come (its whole reply when it gave no pieces).</summary>
    private static async IAsyncEnumerable<string> Stream(ILlm llm, LlmRequest r, [EnumeratorCancellation] CancellationToken ct)
    {
        var ch = Channel.CreateUnbounded<string>();
        _ = Task.Run(async () =>
        {
            bool any = false;
            try
            {
                var reply = await llm.CompleteAsync(r, d => { any = true; ch.Writer.TryWrite(d); }, ct);
                if (!any) ch.Writer.TryWrite(reply.Text);
                ch.Writer.TryComplete();
            }
            catch (Exception e) { ch.Writer.TryComplete(e); }
        }, CancellationToken.None);
        await foreach (var d in ch.Reader.ReadAllAsync(ct)) yield return d;
    }

    /// <summary>Her window and his Chrome, asked of the engine one <c>browse</c> line at a time.</summary>
    private sealed class PipeWindow(ITurnIO io, string id, Dictionary<string, string> titles) : IFindWindow
    {
        private int _call;

        public async Task<SearchReply> SearchAsync(string query, CancellationToken ct) => Hits(await Ask("search", query, ct));
        public async Task<SearchReply> ChromeSearchAsync(string query, CancellationToken ct) => Hits(await Ask("chrome-search", query, ct));
        public async Task<string?> RenderAsync(string url, CancellationToken ct) => await Ask("render", url, ct) is { Ok: true, Text: { } t } ? t : null;

        public async Task<ChromePage> ChromeReadAsync(string? url, CancellationToken ct)
        {
            var r = await Ask("chrome-read", url ?? "", ct);
            var hit = r.Data is { } d ? FindGateRules.ReadHits(d).Hits.FirstOrDefault() : null;
            return new(r.Ok == true ? FindCode.Ok : r.Error ?? FindCode.NoChrome, hit?.Title ?? "", hit?.Url ?? "", r.Text ?? "");
        }

        /// <summary>Not awaited: his cancel already stopped the window on the engine's side.</summary>
        public Task StopAsync()
        {
            io.Send(new MindMsg { T = "browse", Op = "stop", Id = id, Call = Interlocked.Increment(ref _call) });
            return Task.CompletedTask;
        }

        private Task<MindMsg> Ask(string op, string text, CancellationToken ct)
        {
            int n = Interlocked.Increment(ref _call);
            var reply = io.ReplyAsync(id, n, ct);
            io.Send(new MindMsg { T = "browse", Op = op, Id = id, Call = n, Text = text });
            return reply;
        }

        private SearchReply Hits(MindMsg r)
        {
            var hits = r.Data is { } d ? FindGateRules.ReadHits(d) : new SearchReply(r.Error ?? FindCode.Offline, []);
            lock (titles) foreach (var h in hits.Hits) titles[h.Url] = h.Title;
            return hits;
        }
    }
}
