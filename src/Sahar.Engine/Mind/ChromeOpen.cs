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
    private static readonly TimeSpan ReadLimit = TimeSpan.FromSeconds(12), Load = TimeSpan.FromSeconds(8), Settled = TimeSpan.FromSeconds(1);
    private HashSet<string> _results = [];

    public Task<SearchReply> SearchAsync(string query, CancellationToken ct) => browser.SearchAsync(query, ct);
    public Task<string?> RenderAsync(string url, CancellationToken ct) => browser.RenderAsync(url, ct);
    public Task StopAsync() => browser.StopAsync();

    public async Task<SearchReply> ChromeSearchAsync(string query, CancellationToken ct)
    {
        if (!await OpenAsync("https://www.google.com/search?q=" + Uri.EscapeDataString(query), ct)) return new(FindCode.NoChrome, []);
        var (page, results) = await ReadAsync(ct);
        _results = new(results.Select(r => r.Url), StringComparer.Ordinal);
        return new(page.Code, page.Code == FindCode.Ok ? results : []);
    }

    /// <summary>Null: the page in front of him now. Else one of the last results, opened in his Chrome first.</summary>
    public async Task<ChromePage> ChromeReadAsync(string? url, CancellationToken ct)
    {
        if (url is not null && !_results.Contains(url)) return new(FindCode.Refused, "", "", "");
        if (url is not null && !await OpenAsync(url, ct)) return new(FindCode.NoChrome, "", "", "");
        return (await ReadAsync(ct)).Page;
    }

    private Task<(ChromePage Page, IReadOnlyList<SearchHit> Results)> ReadAsync(CancellationToken ct) =>
        Task.Run(() => UiaPage.Read(UiaPage.TopChrome(), ReadLimit, blocked()), ct);

    /// <summary>Opens <paramref name="url"/> in Chrome and waits until its title stays the same for a second (8 s at most).</summary>
    private static async Task<bool> OpenAsync(string url, CancellationToken ct)
    {
        if (HandsRules.HttpsUrl(url) is not { } safe || !UrlGuard.PublicHost(safe) || ChromePath() is not { } exe) return false;
        try
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = false };
            start.ArgumentList.Add(safe);
            using var _ = Process.Start(start);
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return false; }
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
        return true;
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
