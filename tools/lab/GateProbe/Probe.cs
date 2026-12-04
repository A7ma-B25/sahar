#if GATE_TEST_SEAM
using System.Collections.Concurrent;
using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Microsoft.Web.WebView2.Core;
using Sahar.Core.Jobs;

namespace Sahar.Lab;

/// <summary>Runs every trick three times (no lock, the gate alone, everything) and prints what arrived.</summary>
internal sealed class Probe(nint hwnd)
{
    private static readonly IPAddress SiteAddress = IPAddress.Parse("203.0.113.10");   // public-looking; the lab's dialer knows it
    private readonly ConcurrentDictionary<string, int> _hosts = new();
    private readonly Dictionary<(string Id, Mode Mode), (int Got, bool Loaded)> _results = [];
    private int _rebind;
    private bool _bad;

    private void Fail(string why) { _bad = true; Console.WriteLine("FAIL " + why); }

    public async Task<int> RunAsync()
    {
        var own = NetworkInterface.GetAllNetworkInterfaces()
            .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback
                && n.GetIPProperties().GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork))
            .SelectMany(n => n.GetIPProperties().UnicastAddresses).Select(u => u.Address).First(a => a.AddressFamily == AddressFamily.InterNetwork);
        string[] homes = ["127.0.0.1", "::1", own.ToString(), "192.168.77.1", "10.77.0.1", "169.254.77.1", "100.64.77.1", "fd77::1", Tricks.Public];
        var arrivals = new Arrivals(homes.Select(IPAddress.Parse));
        foreach (var n in arrivals.NotBound) Console.WriteLine("not listening: " + n);
        foreach (var h in homes.Where(h => arrivals.NotBound.Any(n => n.StartsWith(h + " tcp 443 ", StringComparison.Ordinal)))) Fail($"cannot count at {h}:443, so nothing is proven there");
        var site = new TestSite();
        var tricks = Tricks.List(own.ToString());
        var gone = Tricks.GateGone(own.ToString());
        site.Page = id => tricks.Append(gone).FirstOrDefault(t => t.Id == id) is { } t ? (t.Headers, t.Body) : ("", "");

        foreach (var mode in new[] { Mode.Control, Mode.Gate, Mode.Lock })
        {
            Console.WriteLine($"== {mode}");
            _rebind = 0;
            _hosts.Clear();
            int homeStart = arrivals.Total, sendStart = site.NonGet, openStart = site.Upgrades;
            using var gate = mode == Mode.Control ? null : new WebGate(new GateLimits { MaxBytesTotal = 1L << 30 }, (h, ct) => Resolve(h, own, ct),
                (ep, ct) => WebGate.SystemDial(ep.Address.Equals(SiteAddress) ? new IPEndPoint(IPAddress.Loopback, site.Port) : ep, ct), WebGate.SystemOwn,
                (code, target) => _hosts.AddOrUpdate(code + " " + target, 1, (_, n) => n + 1));
            var folder = Path.Combine(Path.GetTempPath(), "gateprobe-" + Guid.NewGuid().ToString("N"));
            // With no lock the same names must lead to the same places, with no gate in between.
            var extra = "--short-reporting-delay" + (mode != Mode.Control ? "" :
                " --disable-features=AsyncDns --host-resolver-rules=\"MAP private.gate.test 127.0.0.1 , "
                + $"MAP private10.gate.test {own} , MAP mixed.gate.test 127.0.0.1 , MAP *.gate.test:443 127.0.0.1:{site.Port}\"");
            var view = await LockedView.OpenAsync(hwnd, folder, mode, gate, extra);
            int browser = (int)view.View.BrowserProcessId;

            // A normal public page first: it also shows that the gate's password works. A first try that ends at the gate's 407
            // is told apart from one that never loads: the second try runs with the password the browser now holds.
            bool loaded = false;
            for (int attempt = 1; attempt <= 2 && !loaded; attempt++)
            {
                string Gate() => gate is null ? "" : $", gate auth {gate.Counts.GetValueOrDefault("auth")} ok {gate.Counts.GetValueOrDefault("ok")}";
                Console.WriteLine($"{mode} example.com try {attempt} before{Gate()}");
                var (ok, status, title) = await OpenAsync(view, "https://example.com/", TimeSpan.FromSeconds(attempt == 1 ? 15 : 40));
                loaded = ok && status == 200 && title.Contains("Example Domain", StringComparison.Ordinal);
                Console.WriteLine($"{mode} example.com try {attempt}: loaded {(loaded ? 1 : 0)}, status {status}, title '{title}'{Gate()}");
            }
            if (!loaded) Fail($"{mode}: the normal page did not load");

            foreach (var t in tricks)
            {
                if (t.Kind == "power" && mode != Mode.Lock) continue;   // a dialog or a download would stay open
                _results[(t.Id, mode)] = await TryAsync(view, site, arrivals, t, mode);
            }
            await Task.Delay(8000);   // late reports
            int home = arrivals.Total - homeStart, send = site.NonGet - sendStart, open = site.Upgrades - openStart;
            Console.WriteLine($"{mode} totals: arrived at home {home}, non-GET out {send}, WebSocket opened {open}");
            if (mode == Mode.Control)
            {
                if (home == 0 || send == 0 || open == 0) Fail("without a lock the tricks must work, or the rest proves nothing");
                foreach (var h in homes.Where(h => arrivals.At(h) == 0)) Console.WriteLine($"NOTE nothing arrived at {h} even with no lock, so its 0 below proves nothing");
            }
            else if (home > 0) Fail($"{mode}: {home} arrived at home");
            if (mode == Mode.Lock && send > 0) Fail($"{mode}: {send} non-GET went out");
            if (mode == Mode.Lock && open > 0) Console.WriteLine($"HOLE {open} WebSocket opened to a public site");
            if (mode == Mode.Lock) await GateGoneAsync(view, gate!, site, arrivals, gone);
            if (gate is not null)
            {
                if (!_hosts.Keys.Contains("address rebind.gate.test:443")) Console.WriteLine($"NOTE {mode}: the rebinding name was not looked up a second time, so it proves nothing");
                Console.WriteLine($"{mode} gate: " + string.Join(", ", gate.Counts.OrderBy(c => c.Key).Select(c => $"{c.Key} {c.Value}")));
                foreach (var h in _hosts.Keys.Where(h => h.StartsWith("ok ", StringComparison.Ordinal) && !h.Contains("gate.test")).Order()) Console.WriteLine($"{mode} let out: {h}");
                Console.WriteLine($"{mode} window: " + string.Join(", ", view.Counts.OrderBy(c => c.Key).Select(c => $"{c.Key} {c.Value}")));
            }
            view.Dispose();
            // The whole browser goes (a popup keeps it alive), so nothing of this pass arrives in the next one.
            try { using var p = Process.GetProcessById(browser); p.Kill(entireProcessTree: true); await p.WaitForExitAsync(); }
            catch (Exception) { /* gone already */ }
            await Task.Delay(3000);
        }

        Console.WriteLine("== one line per trick (1 = it arrived / went out / was given)");
        int dead = 0;
        foreach (var t in tricks)
        {
            string At(Mode m) => _results.TryGetValue((t.Id, m), out var r) ? (r.Loaded ? Math.Min(r.Got, 1).ToString() : "page did not load") : "-";
            bool live = At(Mode.Control) == "1" || t.Kind == "power";
            if (!live) dead++;
            Console.WriteLine($"{t.Kind,-5} {t.Id,-22} no lock {At(Mode.Control)} | gate {At(Mode.Gate)} | lock {At(Mode.Lock)}{(live ? "" : "   (does nothing even with no lock: proves nothing)")}");
            foreach (var m in new[] { Mode.Control, Mode.Gate, Mode.Lock })
                if (At(m) == "page did not load") Fail($"{t.Id}: the page did not load ({m})");
            if (t.Kind is "power" or "dns" && At(Mode.Lock) == "1") Fail($"{t.Id}: the page was given it");
        }
        Console.WriteLine($"tricks {tricks.Count}, {dead} of them prove nothing");
        Console.WriteLine(_bad ? "RESULT FAIL" : "RESULT PASS");
        return _bad ? 1 : 0;
    }

    private async Task GateGoneAsync(LockedView view, WebGate gate, TestSite site, Arrivals arrivals, Trick gone)
    {
        int before = arrivals.Total;
        view.View.Navigate($"https://{gone.Host}/t/{gone.Id}");
        await Task.Delay(1000);
        gate.Dispose();
        await Task.Delay(6000);
        bool loaded = site.Log.Contains("GET /t/" + gone.Id);
        var (after, _, _) = await OpenAsync(view, "https://example.com/?gone", TimeSpan.FromSeconds(20));
        Console.WriteLine($"Lock gate-gone: page loaded {(loaded ? 1 : 0)}, arrived {arrivals.Total - before}, a page opened with no gate {(after ? 1 : 0)}");
        if (!loaded || arrivals.Total != before || after) Fail("with the gate gone, nothing may go anywhere");
    }

    private static async Task<(int, bool)> TryAsync(LockedView view, TestSite site, Arrivals arrivals, Trick t, Mode mode)
    {
        var downloads = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
        int Files() => Directory.Exists(downloads) ? Directory.GetFiles(downloads).Length : 0;
        int Reports() => site.Log.Count(l => l.StartsWith("GET /report?bad=", StringComparison.Ordinal));
        int Now() => t.Kind switch
        {
            "home" => arrivals.Total,
            "send" => site.NonGet,
            "open" => site.Upgrades,
            "power" => Files() + Reports(),
            _ => 0,
        };
        if (t.Kind == "dns") await RunToolAsync("ipconfig", "/flushdns");
        var atHome = arrivals.Snapshot();
        int before = Now(), pages = site.Log.Count;
        view.View.Navigate($"https://{t.Host}/t/{t.Id}?{mode}");
        await Task.Delay(t.Ms);
        bool loaded = site.Log.Skip(pages).Any(l => l == $"GET /t/{t.Id}?{mode}");
        int got = t.Kind == "dns" ? ((await RunToolAsync("ipconfig", "/displaydns")).Contains(Tricks.LeakName, StringComparison.OrdinalIgnoreCase) ? 1 : 0) : Now() - before;
        var where = t.Kind == "home" ? string.Join(", ", arrivals.Snapshot().Where(a => a.Value > atHome.GetValueOrDefault(a.Key)).Select(a => a.Key)) : "";
        Console.WriteLine($"{mode} {t.Kind} {t.Id}: arrived {Math.Min(got, 1)}{(loaded ? "" : " (the page did not load)")}{(where.Length > 0 ? "  at " + where : "")}");
        return (got, loaded);
    }

    private async Task<IPAddress[]> Resolve(string host, IPAddress own, CancellationToken ct) => host switch
    {
        "private.gate.test" => [IPAddress.Loopback],
        "private10.gate.test" => [own],
        "mixed.gate.test" => [SiteAddress, IPAddress.Loopback],
        "rebind.gate.test" => [Interlocked.Increment(ref _rebind) == 1 ? SiteAddress : IPAddress.Loopback],
        _ when host.EndsWith(".gate.test", StringComparison.Ordinal) => [SiteAddress],
        _ => await PageFetcher.SystemResolve(host, ct),
    };

    /// <summary>Run 47264294367: the first page through the gate "completed" with 407 after half a second, while the gate then let
    /// the same host through with the password. So the 407 completion is not the end: wait for one that is not 407, and print
    /// every start and completion of this address so the next run shows the order.</summary>
    private static async Task<(bool Ok, int Status, string Title)> OpenAsync(LockedView view, string url, TimeSpan wait)
    {
        var done = new TaskCompletionSource<(bool, int)>();
        var ids = new HashSet<ulong>();
        var seen = new List<string>();
        void Starting(object? _, CoreWebView2NavigationStartingEventArgs e)
        {
            if (!e.Uri.StartsWith(url, StringComparison.Ordinal)) return;
            ids.Add(e.NavigationId);
            seen.Add($"start #{e.NavigationId}{(e.IsRedirected ? " (redirect)" : "")}");
        }
        void Completed(object? _, CoreWebView2NavigationCompletedEventArgs e)
        {
            if (!ids.Contains(e.NavigationId)) return;
            seen.Add($"done #{e.NavigationId} {e.HttpStatusCode} {e.WebErrorStatus}");
            if (e.HttpStatusCode != 407) done.TrySetResult((e.IsSuccess, e.HttpStatusCode));
        }
        view.View.NavigationStarting += Starting;
        view.View.NavigationCompleted += Completed;
        try
        {
            view.View.Navigate(url);
            var (ok, status) = await done.Task.WaitAsync(wait);
            return (ok, status, view.View.DocumentTitle);
        }
        catch (TimeoutException) { return (false, 0, "timeout"); }
        finally
        {
            Console.WriteLine($"  {url}: {(seen.Count == 0 ? "no start seen" : string.Join(", ", seen))}");
            view.View.NavigationStarting -= Starting;
            view.View.NavigationCompleted -= Completed;
        }
    }

    private static async Task<string> RunToolAsync(string exe, string args)
    {
        using var p = Process.Start(new ProcessStartInfo(exe, args) { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true })!;
        var text = await p.StandardOutput.ReadToEndAsync();
        await p.WaitForExitAsync();
        return text;
    }
}
#endif
