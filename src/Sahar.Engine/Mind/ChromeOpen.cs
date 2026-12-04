using System.Diagnostics;
using Microsoft.Win32;
using Sahar.Core.Find;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Hands;
using Sahar.Engine.Activities;
using Sahar.Engine.Browser;
using Sahar.Engine.Glances;

namespace Sahar.Engine.Mind;

/// <summary>
/// 0.32.1 E2: what a find asks of windows. Her own window: lane C's <see cref="BrowserClient"/> (its start check runs before
/// its first search). His Chrome: lane D's <see cref="UiaPage"/>, read the way a screen reader does. For «بكرومي» Chrome itself
/// is started through App Paths with the Google search link, never ShellExecute (his default browser may be another one). A
/// page of the results is opened only when it was one of those results. Logs nothing (the engine logs codes).
/// </summary>
internal sealed class FindWindows(BrowserClient browser, Func<IReadOnlyList<string>> blocked) : IFindWindow
{
    // The page in front of him: 12 s (its cap is 15 s). After she opens a link: 4 s to load + 5 s to read, inside the 10 s
    // search cap; each result page shares the 12 s read cap.
    private static readonly TimeSpan ReadLimit = TimeSpan.FromSeconds(12), OpenedRead = TimeSpan.FromSeconds(5),
        Load = TimeSpan.FromSeconds(4), Settled = TimeSpan.FromSeconds(1);
    private HashSet<string> _results = [];

    public Task<SearchReply> SearchAsync(string query, CancellationToken ct) => browser.SearchAsync(query, ct);
    public Task<string?> RenderAsync(string url, CancellationToken ct) => browser.RenderAsync(url, ct);
    public Task StopAsync() => browser.StopAsync();

    public async Task<SearchReply> ChromeSearchAsync(string query, CancellationToken ct)
    {
        if (await OpenAsync("https://www.google.com/search?q=" + Uri.EscapeDataString(query), ct) is var opened && opened != FindCode.Ok) return new(opened, []);
        var (page, results) = await ReadAsync(OpenedRead, ct);
        _results = new(results.Select(r => r.Url), StringComparer.Ordinal);
        // she just started it: no Chrome window yet means it is slow, not missing
        return new(page.Code == FindCode.NoChrome ? FindCode.Time : page.Code, page.Code == FindCode.Ok ? results : []);
    }

    /// <summary>Null: the page in front of him now. Else one of the last results, opened in his Chrome first.</summary>
    public async Task<ChromePage> ChromeReadAsync(string? url, CancellationToken ct)
    {
        if (url is not null && !_results.Contains(url)) return new(FindCode.Refused, "", "", "");
        if (url is null) return (await ReadAsync(ReadLimit, ct)).Page;
        if (await OpenAsync(url, ct) is var opened && opened != FindCode.Ok) return new(opened, "", "", "");
        return (await ReadAsync(OpenedRead, ct)).Page;
    }

    private Task<(ChromePage Page, IReadOnlyList<SearchHit> Results)> ReadAsync(TimeSpan limit, CancellationToken ct) =>
        Task.Run(() => UiaPage.Read(UiaPage.TopChrome(), limit, blocked()), ct);

    /// <summary>Opens <paramref name="url"/> in Chrome and waits until its title stays the same for a second (4 s at most).
    /// ok, chrome-missing (not installed), or no-chrome (not a safe link, or Chrome would not start).</summary>
    private static async Task<string> OpenAsync(string url, CancellationToken ct)
    {
        if (HandsRules.HttpsUrl(url) is not { } safe || !UrlGuard.PublicHost(safe)) return FindCode.NoChrome;
        if (ChromePath() is not { } exe) return FindCode.ChromeMissing;
        try
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false };
            start.ArgumentList.Add(safe);
            using var _ = Process.Start(start);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return FindCode.NoChrome; }
        var all = Stopwatch.StartNew();
        var same = Stopwatch.StartNew();
        string last = "";
        while (all.Elapsed < Load)
        {
            await Task.Delay(250, ct);
            var title = ActNative.TitleOf(UiaPage.TopChrome());
            if (title != last) { last = title; same.Restart(); }
            else if (title.Length > 0 && same.Elapsed >= Settled) break;
        }
        return FindCode.Ok;
    }

    /// <summary>chrome.exe as Windows registered it (App Paths), or null: Chrome is not installed.</summary>
    private static string? ChromePath()
    {
        const string key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\chrome.exe";
        foreach (var root in new[] { Registry.CurrentUser, Registry.LocalMachine })
        {
            using var k = root.OpenSubKey(key);
            if (k?.GetValue(null) is string path && path.Trim('"') is { Length: > 0 } exe && File.Exists(exe)) return exe;
        }
        return null;
    }
}
