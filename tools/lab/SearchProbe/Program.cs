using System.Diagnostics;
using System.Text.Json;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Learn.Readers;

namespace Sahar.Lab;

/// <summary>
/// 0.32.1 experiment 1 (spec §9): 20 questions on the real DuckDuckGo in a plain InPrivate WebView2, then the pages. Numbers only:
/// no query, link or page text is ever printed or saved. A captcha or a block is counted and left alone. Runs on demand only.
/// </summary>
internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (Environment.GetEnvironmentVariable("SAHAR_PROBE") != "1" || args.Length != 2 || args[0] is not ("html" or "normal"))
        {
            Console.WriteLine("usage: SAHAR_PROBE=1 SearchProbe html|normal <out.json>");
            return 2;
        }
        Application.EnableVisualStyles();
        using var form = new ProbeForm(args[0], args[1]);
        Application.Run(form);
        return form.ExitCode;
    }
}

internal sealed class ProbeForm : Form
{
    private const int EnoughLinks = 6, RenderedPerQuestion = 2, BlocksInARow = 5;
    private static readonly TimeSpan Gap = TimeSpan.FromSeconds(2), SearchLimit = TimeSpan.FromSeconds(15), PagesLimit = TimeSpan.FromSeconds(8),
        RenderLimit = TimeSpan.FromSeconds(6), RunLimit = TimeSpan.FromMinutes(22);
    // the page without its code, so a script that only mentions a captcha is not taken for one
    private const string ReadDom = "(()=>{const d=document.documentElement.cloneNode(true);d.querySelectorAll('script,style,noscript,template').forEach(e=>e.remove());return d.outerHTML})()";

    private readonly string _mode, _out, _data = Path.Combine(Path.GetTempPath(), "sahar-search-probe-" + Guid.NewGuid().ToString("N"));
    private readonly WebView2 _web = new() { Dock = DockStyle.Fill };
    private readonly Stopwatch _run = Stopwatch.StartNew();
    private readonly List<Row> _rows = [];
    private readonly PageFetcher _fetcher = new(PageFetcher.CreateHandler(PageFetcher.SystemResolve), PageFetcher.SystemResolve);
    private Stopwatch? _sinceSearch;
    private int _blocks;
    private string _stopped = "done";

    public int ExitCode { get; private set; } = 3;

    public ProbeForm(string mode, string outPath)
    {
        (_mode, _out) = (mode, outPath);
        (Text, Width, Height) = ("search probe", 1200, 900);
        Controls.Add(_web);
        Shown += async (_, _) =>
        {
            try { await RunAsync(); }
            catch (Exception e) { _stopped = "fault:" + e.GetType().Name; }
            finally
            {
                try { Report(); } catch (Exception e) { Console.WriteLine("probe: report fault " + e.GetType().Name); }
                _web.Dispose();
                Close();
            }
        };
        // the browser may still hold its folder for a moment; the runner is thrown away anyway
        FormClosed += (_, _) => { try { Directory.Delete(_data, true); } catch (Exception) { } };
    }

    private async Task RunAsync()
    {
        var questions = ProbeParts.Questions(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "questions.json")));
        await StartBrowserAsync();
        foreach (var q in questions)
        {
            if (_run.Elapsed > RunLimit) { _stopped = "time"; return; }
            await AskAsync(q);
            if (_blocks >= BlocksInARow) { _stopped = "blocks"; return; }
        }
    }

    private async Task StartBrowserAsync()
    {
        var env = await CoreWebView2Environment.CreateAsync(null, _data);
        var options = env.CreateCoreWebView2ControllerOptions();
        options.IsInPrivateModeEnabled = true;
        await _web.EnsureCoreWebView2Async(env, options);
        var view = _web.CoreWebView2;
        var s = view.Settings;
        s.AreDefaultScriptDialogsEnabled = s.AreDevToolsEnabled = s.AreHostObjectsAllowed = s.IsWebMessageEnabled = false;
        s.IsGeneralAutofillEnabled = s.IsPasswordAutosaveEnabled = false;
        // opens and reads only: no download, window, permission, sign-in, program, or page of the house network
        view.DownloadStarting += (_, e) => { e.Cancel = true; e.Handled = true; };
        view.NewWindowRequested += (_, e) => e.Handled = true;
        view.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
        view.BasicAuthenticationRequested += (_, e) => e.Cancel = true;
        view.LaunchingExternalUriScheme += (_, e) => e.Cancel = true;
        view.NavigationStarting += (_, e) => e.Cancel = e.Uri != "about:blank" && !UrlGuard.PublicHost(e.Uri);
    }

    private async Task AskAsync(Question q)
    {
        await WaitGapAsync();   // between questions: not part of any time below
        var total = Stopwatch.StartNew();
        var search = Stopwatch.StartNew();
        string status = "none";
        int http = 0, searches = 0;
        var links = new List<string>();
        foreach (var query in q.Queries)
        {
            await WaitGapAsync();   // between the two searches of one question he would wait too: counted
            searches++;
            (var one, http, var found) = await SearchAsync(query);
            _blocks = one is "blocked" or "captcha" ? _blocks + 1 : 0;
            links.AddRange(found.Except(links).ToList());
            status = links.Count > 0 ? "ok" : one;
            if (one is "blocked" or "captcha" || links.Count >= EnoughLinks) break;
        }
        search.Stop();

        var pagesClock = Stopwatch.StartNew();
        var picked = ProbeParts.Pick(links);
        var pages = await FetchAsync(picked);
        int rendered = 0, walls = 0, useful = 0;
        var texts = new List<string>();
        foreach (var (url, text) in pages)
        {
            // only a page that did open but came empty; one that refused the reader stays refused
            if (ProbeParts.UsefulChars(text) >= ProbeParts.EnoughChars || rendered >= RenderedPerQuestion) { texts.Add(text); continue; }
            rendered++;
            var (shown, wall) = await RenderAsync(url);
            if (wall) walls++;
            else texts.Add(shown);
        }
        var answered = 0;
        await Task.Run(() =>
        {
            foreach (var t in texts.Where(t => ProbeParts.Useful(t, q)))
            {
                useful++;
                if (ProbeParts.Answered(t, q)) answered = 1;
            }
        });
        pagesClock.Stop();
        var row = new Row(q.Id, q.Lang, q.Kind, status, http, searches, links.Count, picked.Count, pages.Count, rendered, walls, useful, answered,
            search.ElapsedMilliseconds, pagesClock.ElapsedMilliseconds, total.ElapsedMilliseconds);
        _rows.Add(row);
        Console.WriteLine($"probe: mode={_mode} q={row.Q} {row.Lang} {row.Kind} status={row.Status} http={row.Http} searches={row.Searches} hits={row.Hits} tried={row.Tried} opened={row.Opened} rendered={row.Rendered} walls={row.Walls} useful={row.Useful} answered={row.Answered} search_ms={row.SearchMs} pages_ms={row.PagesMs} total_ms={row.TotalMs}");
    }

    private async Task WaitGapAsync()
    {
        if (_sinceSearch is { } s && Gap - s.Elapsed is var left && left > TimeSpan.Zero) await Task.Delay(left);
    }

    private async Task<(string Status, int Http, IReadOnlyList<string> Links)> SearchAsync(string query)
    {
        var url = (_mode == "html" ? "https://html.duckduckgo.com/html/?q=" : "https://duckduckgo.com/?ia=web&q=") + Uri.EscapeDataString(query);
        try
        {
            var clock = Stopwatch.StartNew();
            var http = await GoAsync(url, SearchLimit);
            if (http == 0) return ("offline", 0, []);
            while (true)
            {
                var html = await DomAsync();
                var status = ProbeParts.Status(http, html);
                // the normal page draws its results after it loads
                if (status != "blocked" || http != 200 || _mode == "html" || clock.Elapsed > SearchLimit)
                    return (status, http, status == "ok" ? ProbeParts.Links(html) : []);
                await Task.Delay(200);
            }
        }
        finally { _sinceSearch = Stopwatch.StartNew(); }
    }

    /// <summary>The HTTP status of the page; 0: no answer, or none in time.</summary>
    private async Task<int> GoAsync(string url, TimeSpan limit)
    {
        var view = _web.CoreWebView2;
        var done = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        ulong id = 0;
        void Starting(object? _, CoreWebView2NavigationStartingEventArgs e) { if (id == 0) id = e.NavigationId; }
        void Completed(object? _, CoreWebView2NavigationCompletedEventArgs e) { if (id != 0 && e.NavigationId == id) done.TrySetResult(e.HttpStatusCode); }
        view.NavigationStarting += Starting;
        view.NavigationCompleted += Completed;
        try
        {
            view.Navigate(url);
            return await done.Task.WaitAsync(limit);
        }
        catch (TimeoutException) { view.Stop(); return 0; }
        finally
        {
            view.NavigationStarting -= Starting;
            view.NavigationCompleted -= Completed;
        }
    }

    private async Task<string> DomAsync()
    {
        try { return JsonSerializer.Deserialize<string>(await _web.CoreWebView2.ExecuteScriptAsync(ReadDom).WaitAsync(TimeSpan.FromSeconds(5))) ?? ""; }
        catch (Exception e) when (e is TimeoutException or JsonException) { return ""; }
    }

    /// <summary>All at once, within one limit; a page that did not come in time is not opened.</summary>
    private async Task<IReadOnlyList<(string Url, string Text)>> FetchAsync(IReadOnlyList<string> urls)
    {
        using var limit = new CancellationTokenSource(PagesLimit);
        var all = await Task.WhenAll(urls.Select(url => Task.Run(async () =>
        {
            try { return (Url: url, Text: await _fetcher.HtmlAsync(url, limit.Token) is { } html ? ArticleText.From(html).Text : null); }
            catch (Exception) { return (Url: url, Text: null); }   // late or broken: not opened
        })));
        return [.. all.Where(p => p.Text is not null).Select(p => (p.Url, p.Text!))];
    }

    private async Task<(string Text, bool Wall)> RenderAsync(string url)
    {
        await GoAsync("about:blank", RenderLimit);   // so the last page is never read as this one
        var clock = Stopwatch.StartNew();
        _web.CoreWebView2.Navigate(url);
        var text = "";
        var wall = false;
        while (clock.Elapsed < RenderLimit)
        {
            await Task.Delay(300);
            var html = await DomAsync();
            text = await Task.Run(() => ArticleText.From(html).Text);
            if (ProbeParts.UsefulChars(text) >= ProbeParts.EnoughChars) break;
            wall = ProbeParts.Challenge(html);   // left at once: not waited for, not answered
            if (wall) break;
        }
        _web.CoreWebView2.Stop();
        return (text, wall);
    }

    private void Report()
    {
        var sum = ProbeParts.Count(_rows, 20);
        Console.WriteLine($"probe: mode={_mode} stopped={_stopped} asked={sum.Asked}/20 answered={sum.Answered}/20 (ar={sum.AnsweredAr}/12 en={sum.AnsweredEn}/8) status={string.Join(',', sum.Status.Select(p => p.Key + ":" + p.Value))} run_s={_run.Elapsed.TotalSeconds:0}");
        Console.WriteLine($"GATE mode={_mode}: answered {sum.Answered} >= 16 and median(search+pages) {sum.MedianMs} ms <= 12000 ms and all 20 asked => {(sum.Pass ? "PASS" : "FAIL")}");
        if (Path.GetDirectoryName(Path.GetFullPath(_out)) is { } dir) Directory.CreateDirectory(dir);
        File.WriteAllText(_out, JsonSerializer.Serialize(new { mode = _mode, stopped = _stopped, summary = sum, rows = _rows }, new JsonSerializerOptions { WriteIndented = true }));
        ExitCode = _stopped.StartsWith("fault", StringComparison.Ordinal) ? 3 : sum.Pass ? 0 : 1;
    }
}
