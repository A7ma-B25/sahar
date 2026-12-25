using System.Diagnostics;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Sahar.Core.Find;
using Sahar.Core.Mind.Learn.Readers;

namespace Sahar.Settings.Browser;

/// <summary>
/// 0.32.1 what her window does: search (the engine's result page, links read by <see cref="ResultLinks"/>), render one page
/// to text, and the start check that proves the gate is in use. Reading is our own fixed script; nothing from a page runs
/// here. Under the Lock a robot check cannot be solved (POST is blocked), so it is <c>blocked</c> at once (plan ruling).
/// </summary>
internal sealed class BrowserSearch(BrowserWindow window, BrowserGate gate, string? testEngine)
{
    /// <summary>The page's markup without scripts and styles: a string, nothing else.</summary>
    private const string ReadDom = "(()=>{const d=document.documentElement.cloneNode(true);d.querySelectorAll('script,style,noscript,template').forEach(e=>e.remove());return d.outerHTML})()";
    private const int MaxText = 200_000, Enough = 300;
    /// <summary>A whole search; the light page's share of it (his line on 25/12: 0.8–1.6 s).</summary>
    private static readonly TimeSpan SearchLimit = TimeSpan.FromSeconds(8), LightLimit = TimeSpan.FromSeconds(6), Look = TimeSpan.FromMilliseconds(150);

    public async Task<SearchReply> SearchAsync(string query, CancellationToken ct)
    {
        var clock = Stopwatch.StartNew();
        var light = await PageAsync(ResultLinks.LightUrl(query, testEngine), LightLimit, draws: false, ct);
        if (!SearchLook.AsksFull(light.Code)) return light;
        return SearchLook.Best(light, await PageAsync(ResultLinks.SearchUrl(query, testEngine), SearchLimit - clock.Elapsed, draws: true, ct));
    }

    /// <summary>One result page, looked at until <see cref="SearchLook.At"/> knows: its links count once its text is there, whatever else
    /// of it still loads. Never the page before it: nothing is read until this load's own document came.</summary>
    private async Task<SearchReply> PageAsync(string url, TimeSpan limit, bool draws, CancellationToken ct)
    {
        var view = window.Page;
        var ids = new HashSet<ulong>();
        bool came = false, parsed = false;
        (bool Ok, int Status)? end = null;
        void Starting(object? _, CoreWebView2NavigationStartingEventArgs e) { if (e.Uri != "about:blank") ids.Add(e.NavigationId); }   // a hide just before is not this load
        void Loading(object? _, CoreWebView2ContentLoadingEventArgs e) => came |= ids.Contains(e.NavigationId) && !e.IsErrorPage;
        void Parsed(object? _, CoreWebView2DOMContentLoadedEventArgs e) => parsed |= came && ids.Contains(e.NavigationId);
        void Completed(object? _, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (ids.Contains(e.NavigationId) && e.HttpStatusCode != 407) end = (e.IsSuccess, e.HttpStatusCode);   // 407: see GoAsync
        }
        view.NavigationStarting += Starting;
        view.ContentLoading += Loading;
        view.DOMContentLoaded += Parsed;
        view.NavigationCompleted += Completed;
        var clock = Stopwatch.StartNew();
        try
        {
            window.Go(url);
            while (true)
            {
                await Task.Delay(Look, ct);
                bool late = clock.Elapsed > limit;
                var state = new PageState(parsed, end is not null, end?.Ok == true, end?.Status ?? 0);   // before the read: what is read is at least that far
                var read = came ? ResultLinks.Read(await DomAsync(ct)) : new SearchReply(FindCode.None, []);
                if (SearchLook.At(read, state, late, draws) is not { } reply) continue;
                if (end is null) view.Stop();   // its pictures and scripts are not wanted
                return reply;
            }
        }
        finally
        {
            view.NavigationStarting -= Starting;
            view.ContentLoading -= Loading;
            view.DOMContentLoaded -= Parsed;
            view.NavigationCompleted -= Completed;
        }
    }

    /// <summary>The page's text (at most 200 KB), or null: nothing readable in time, or a robot check.</summary>
    public async Task<string?> RenderAsync(string url, CancellationToken ct)
    {
        await GoAsync("about:blank", FindLimits.RenderCap, ct);   // so the last page is never read as this one
        var clock = Stopwatch.StartNew();
        window.Go(url);
        string text = "";
        while (clock.Elapsed < FindLimits.RenderCap)
        {
            await Task.Delay(300, ct);
            var html = await DomAsync(ct);
            if (ResultLinks.Robot(html)) return null;
            text = ArticleText.From(html).Text;
            if (text.Count(c => !char.IsWhiteSpace(c)) >= Enough) break;
        }
        window.Page.Stop();
        return text.Length == 0 ? null : text.Length > MaxText ? text[..MaxText] : text;
    }

    /// <summary>Settled by probe 3: at start, ask for a name the gate must refuse. It must reach the gate and must not load;
    /// else the gate is not in use and there is no search.</summary>
    public async Task<bool> GateCheckAsync(CancellationToken ct)
    {
        int before = gate.Counts.Values.Sum();
        var (ok, status) = await GoAsync(BrowserArgs.GateCheck, TimeSpan.FromSeconds(10), ct);
        bool seen = gate.Counts.Values.Sum() > before;
        await GoAsync("about:blank", TimeSpan.FromSeconds(2), ct);
        return seen && !ok && status != 200;
    }

    /// <summary>Opens <paramref name="url"/> and waits for its end. Probe 3: the first try through the gate "completes" with
    /// 407 and WebView2 then tries again with the password, so a 407 completion is not the end. Status 0: no answer in time.</summary>
    private async Task<(bool Ok, int Status)> GoAsync(string url, TimeSpan limit, CancellationToken ct)
    {
        var view = window.Page;
        var done = new TaskCompletionSource<(bool, int)>(TaskCreationOptions.RunContinuationsAsynchronously);
        var ids = new HashSet<ulong>();
        void Starting(object? _, CoreWebView2NavigationStartingEventArgs e) => ids.Add(e.NavigationId);
        void Completed(object? _, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (ids.Contains(e.NavigationId) && e.HttpStatusCode != 407) done.TrySetResult((e.IsSuccess, e.HttpStatusCode));
        }
        view.NavigationStarting += Starting;
        view.NavigationCompleted += Completed;
        try
        {
            window.Go(url);
            return await done.Task.WaitAsync(limit, ct);
        }
        catch (TimeoutException) { view.Stop(); return (false, 0); }
        finally
        {
            view.NavigationStarting -= Starting;
            view.NavigationCompleted -= Completed;
        }
    }

    private async Task<string> DomAsync(CancellationToken ct)
    {
        try { return JsonSerializer.Deserialize<string>(await window.Page.ExecuteScriptAsync(ReadDom).WaitAsync(TimeSpan.FromSeconds(5), ct)) ?? ""; }
        catch (Exception e) when (e is TimeoutException or JsonException) { return ""; }
    }
}
