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
    private static readonly TimeSpan SearchLimit = TimeSpan.FromSeconds(8);

    public async Task<SearchReply> SearchAsync(string query, CancellationToken ct)
    {
        var clock = Stopwatch.StartNew();
        var (ok, status) = await GoAsync(ResultLinks.SearchUrl(query, testEngine), SearchLimit, ct);
        if (status == 0) return new(ok ? FindCode.None : FindCode.Offline, []);
        if (status != 200) return new(FindCode.Blocked, []);   // the engine refused: never read as «nothing found»
        // The normal page draws its results after it loads.
        while (true)
        {
            var reply = ResultLinks.Read(await DomAsync(ct));
            if (reply.Code != FindCode.None || clock.Elapsed > SearchLimit) return reply;
            await Task.Delay(200, ct);
        }
    }

    /// <summary>The page's text (at most 200 KB), or null: nothing readable in time, or a robot check.</summary>
    public async Task<string?> RenderAsync(string url, CancellationToken ct)
    {
        await GoAsync("about:blank", FindLimits.RenderCap, ct);   // so the last page is never read as this one
        var clock = Stopwatch.StartNew();
        window.Page.Navigate(url);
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
            view.Navigate(url);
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
