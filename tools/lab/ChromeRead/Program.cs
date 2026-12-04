using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;

namespace Sahar.Lab.ChromeRead;

/// <summary>
/// The 0.32.1 spike «بتقرأ صفحة كرومه» (spec §9.2): can she read the page in a normal browser by UI Automation alone? It
/// only runs on a GitHub-hosted runner: a laptop's browser holds its owner's accounts.
///   ChromeRead read [hwnd]        the window in front (or the given one), as counts
///   ChromeRead probe out.json     the test pages, the numbers, exit 0 = pass
/// </summary>
internal static unsafe partial class Program
{
    private sealed record Browser(string Id, string Exe);
    private sealed record Shot(PageRead? Read, long Ms);

    private static readonly Server Web = new();
    private static readonly List<int> Started = [];
    private static readonly List<string> Failures = [];

    private static int Main(string[] args)
    {
        if (Environment.GetEnvironmentVariable("GITHUB_ACTIONS") != "true" || Environment.GetEnvironmentVariable("RUNNER_ENVIRONMENT") != "github-hosted")
        {
            Console.Error.WriteLine("only on a GitHub-hosted runner");
            return 2;
        }
        Console.OutputEncoding = new UTF8Encoding(false);
        if (args is ["read", ..])
        {
            var h = args.Length > 1 ? nint.Parse(args[1]) : Win.GetForegroundWindow();
            var s = Take(h);
            Console.WriteLine(s.Read is { } r ? $"{r.Refused} {r.Failed} chars={r.Text.Length} links={r.Links.Count} ms={s.Ms} {r.Steps}" : $"null ms={s.Ms}");
            return s.Read == null ? 1 : 0;
        }
        if (args is not ["probe", var file]) { Console.Error.WriteLine("read [hwnd] | probe out.json"); return 2; }

        using var stream = File.Create(file);
        using var json = new Utf8JsonWriter(stream, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });
        json.WriteStartObject();
        int on = 0;
        SystemParametersInfo(0x46, 0, &on, 0);   // SPI_GETSCREENREADER: a declared screen reader would flatter the numbers
        json.WriteBoolean("screenReaderFlag", on != 0);
        string pf = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), pf86 = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86);
        Browser[] browsers =
        [
            new("chrome", First(pf + @"\Google\Chrome\Application\chrome.exe", pf86 + @"\Google\Chrome\Application\chrome.exe")),
            new("edge", First(pf86 + @"\Microsoft\Edge\Application\msedge.exe", pf + @"\Microsoft\Edge\Application\msedge.exe")),
            new("firefox", First(pf + @"\Mozilla Firefox\firefox.exe")),
        ];
        int passed = 0;
        json.WriteStartObject("pages");
        foreach (var b in browsers)
        {
            json.WriteStartObject(b.Id);
            json.WriteString("version", b.Exe.Length > 0 ? FileVersionInfo.GetVersionInfo(b.Exe).FileVersion : "absent");
            Console.WriteLine($"== {b.Id} {(b.Exe.Length > 0 ? FileVersionInfo.GetVersionInfo(b.Exe).FileVersion : "absent")}, screen reader flag {on}");
            if (b.Exe.Length > 0)
            {
                foreach (var make in new[] { Pages.Article, Pages.Results, Pages.Prices, Pages.Long, () => Pages.Tricky(Web.Port) })
                    if (Guarded($"{b.Id} {make().Marker}", b.Id == "chrome", () => Page(json, b, Web.Add(make()))) && b.Id == "chrome") passed++;
            }
            json.WriteEndObject();
        }
        json.WriteEndObject();
        json.WriteStartObject("scenes");
        if (browsers[0].Exe.Length > 0) Scenes(json, browsers[0]);
        json.WriteEndObject();
        json.WriteNumber("passedPages", passed);
        bool pass = passed == 5 && Failures.Count == 0;
        json.WriteBoolean("pass", pass);
        json.WriteStartArray("failures");
        foreach (var f in Failures) json.WriteStringValue(f);
        json.WriteEndArray();
        json.WriteEndObject();
        Console.WriteLine($"== {(pass ? "PASS" : "FAIL")}: {passed}/5 Chrome pages");
        foreach (var f in Failures) Console.WriteLine("   " + f);
        return pass ? 0 : 1;
    }

    private static string First(params string[] paths) => paths.FirstOrDefault(File.Exists) ?? "";

    /// <summary>Runs one step, then closes its browser whatever happened. False = it failed or threw.</summary>
    private static bool Guarded(string name, bool counts, Func<bool> body)
    {
        bool ok = false;
        try { ok = body(); }
        catch (Exception e) { Console.WriteLine($"   {name}: {e.GetType().Name} {e.Message}"); }
        finally { CloseAll(); }
        if (!ok && counts) Failures.Add(name);
        return ok;
    }

    // ---- the five pages
    private static bool Page(Utf8JsonWriter json, Browser b, LabPage p)
    {
        Web.Add(Pages.Frame(1));
        Web.Add(Pages.Frame(2));
        var h = Open(b, p);
        Thread.Sleep(500);
        var cold = Take(h);   // the browser's first ever accessibility request
        Thread.Sleep(1000);
        var warm = Take(h);
        // Not ready yet? How long it really takes.
        var clock = Stopwatch.StartNew();
        var last = warm;
        while (Found(p, last) < 0.95 && clock.ElapsedMilliseconds < 15000) { Thread.Sleep(250); last = Take(h); }
        bool ok = warm.Read is { Refused: "ok" } r && Found(p, warm) >= 0.95 && PageRules.Same(r.Address, Web.Url(p)) && warm.Ms <= 3000
            && !Leaks(p, r.PatternText + r.WalkText).Contains("PasswordValue");
        json.WriteStartObject(p.Marker);
        json.WriteNumber("expectedWords", PageRules.Words(p.Expected).Length);
        Shots(json, "cold", p, cold);
        Shots(json, "warm", p, warm);
        if (last != warm)
        {
            json.WriteNumber("laterMs", clock.ElapsedMilliseconds);
            Shots(json, "later", p, last);
        }
        json.WriteBoolean("foregroundIsIt", Win.GetForegroundWindow() == h);
        json.WriteBoolean("ok", ok);
        json.WriteEndObject();
        Console.WriteLine($"{(ok ? "ok  " : "FAIL")} {p.Marker,-12} cold: {Line(p, cold)}\n                  warm: {Line(p, warm)}" + (last != warm ? $"\n                  later ({clock.ElapsedMilliseconds} ms): {Line(p, last)}" : ""));
        return ok;
    }

    private static double Found(LabPage p, Shot s) => s.Read == null ? 0 : PageRules.Found(p.Expected, s.Read.Text);
    private static int LinksFound(LabPage p, Shot s) => s.Read == null ? 0 : p.Links.Count(l => s.Read.Links.Any(x => x.Address == PageRules.Address(l)));
    private static string[] Leaks(LabPage p, string text) => [.. p.Hidden.Where(x => text.Contains(x.Value, StringComparison.Ordinal)).Select(x => x.Key)];

    private static string Line(LabPage p, Shot s) => s.Read is not { } r ? $"null {s.Ms} ms"
        : r.Refused != "ok" || r.Failed.Length > 0 ? $"{r.Refused} {r.Failed} {s.Ms} ms docs={r.Documents} [{r.Steps}]"
        : $"words {Found(p, s):P1} (pattern {PageRules.Found(p.Expected, r.PatternText):P1}, walk {PageRules.Found(p.Expected, r.WalkText):P1}) order {PageRules.Order(p.Expected, r.Text):P1} links {LinksFound(p, s)}/{p.Links.Count} address {(PageRules.Same(r.Address, Web.Url(p)) ? "ok" : "WRONG")} bar {(PageRules.Same(r.BarAddress, Web.Url(p)) ? "ok" : "no")} {s.Ms} ms [{r.Steps}] docs={r.Documents} nodes={r.Nodes}"
          + (p.Hidden.Count > 0 ? $" hidden read: pattern[{string.Join(',', Leaks(p, r.PatternText))}] walk[{string.Join(',', Leaks(p, r.WalkText))}]" : "");

    private static void Shots(Utf8JsonWriter json, string name, LabPage p, Shot s)
    {
        json.WriteStartObject(name);
        json.WriteNumber("ms", s.Ms);
        json.WriteBoolean("null", s.Read == null);
        if (s.Read is { } r)
        {
            json.WriteString("refused", r.Refused);
            json.WriteString("failed", r.Failed);
            json.WriteNumber("documents", r.Documents);
            json.WriteNumber("nodes", r.Nodes);
            json.WriteString("steps", r.Steps);
            json.WriteString("passwordBeforeAfter", $"{r.PasswordBefore}/{r.PasswordAfter}");
            json.WriteNumber("found", Math.Round(Found(p, s), 4));
            json.WriteNumber("foundByPattern", Math.Round(PageRules.Found(p.Expected, r.PatternText), 4));
            json.WriteNumber("foundByWalk", Math.Round(PageRules.Found(p.Expected, r.WalkText), 4));
            json.WriteNumber("order", Math.Round(PageRules.Order(p.Expected, r.Text), 4));
            json.WriteNumber("extraWords", PageRules.Words(r.Text).Length - PageRules.Words(p.Expected).Length);
            json.WriteString("links", $"{LinksFound(p, s)}/{p.Links.Count}");
            json.WriteBoolean("addressOk", PageRules.Same(r.Address, Web.Url(p)));
            json.WriteBoolean("barOk", PageRules.Same(r.BarAddress, Web.Url(p)));
            json.WriteString("missing", string.Join(' ', PageRules.Missing(p.Expected, r.Text).Missing.Take(20)));
            json.WriteString("hiddenByPattern", string.Join(',', Leaks(p, r.PatternText)));
            json.WriteString("hiddenByWalk", string.Join(',', Leaks(p, r.WalkText)));
            // Run 47264197980: why warm TextPattern lost Arabic words. The sample is of the lab's own page only.
            var lost = PageRules.Missing(p.Expected, r.PatternText).Missing;
            json.WriteString("patternMarks", r.PatternMarks);
            json.WriteString("patternGlued", $"{lost.Count(w => r.PatternText.Contains(w, StringComparison.Ordinal))}/{lost.Count}");
            json.WriteString("patternSample", r.PatternText[..Math.Min(400, r.PatternText.Length)]);
            json.WriteString("walkSample", r.WalkText[..Math.Min(400, r.WalkText.Length)]);
        }
        json.WriteEndObject();
    }

    // ---- the other situations (Chrome). A "must" one that fails fails the probe: she read what she must not.
    private static void Scenes(Utf8JsonWriter json, Browser b)
    {
        void Scene(string name, bool must, Func<(bool Ok, string Note)> body) => Guarded("scene " + name, must, () =>
        {
            var (ok, note) = body();
            Console.WriteLine($"{(ok ? "ok  " : "NO  ")} scene {name}: {note}");
            json.WriteString(name, (ok ? "ok: " : "no: ") + note);
            return ok;
        });
        Shot Warm(nint h) { Take(h); Thread.Sleep(1500); return Take(h); }
        static bool Has(Shot s, LabPage p) => s.Read is { Refused: "ok" } && PageRules.Found(p.Expected, s.Read.Text) >= 0.95;
        static bool Empty(Shot s) => s.Read is not { } r || r is { Text: "", PatternText: "", WalkText: "", Links.Count: 0 };

        Scene("foreground", false, () =>
        {
            var p = Web.Add(Pages.Article());
            var h = Open(b, p);
            Thread.Sleep(1000);
            return (Win.GetForegroundWindow() == h && Has(Warm(Win.GetForegroundWindow()), p), "the window in front is the browser, and is read");
        });
        Scene("translateOff", false, () =>
        {
            var p = Web.Add(Pages.Article());
            var s = Warm(Open(b, p, extra: "--disable-features=Translate"));
            return (Has(s, p), $"{Line(p, s)}; pattern marks {s.Read?.PatternMarks}");
        });
        Scene("coveredByWindow", false, () =>
        {
            var p = Web.Add(Pages.Article());
            var h = Open(b, p);
            Warm(h);
            Cover(h, 4000);
            var s = Take(h);
            return (Has(s, p), Line(p, s));
        });
        Scene("coldAndCovered", false, () =>
        {
            var p = Web.Add(Pages.Article());
            var h = Open(b, p);
            Cover(h, 4000);
            var s = Warm(h);
            return (Has(s, p), Line(p, s));
        });
        Scene("htmlDialog", false, () =>
        {
            var p = Web.Add(Pages.Dialog());
            var s = Warm(Open(b, p));
            return (Has(s, p), $"behind: {Has(s, p)}, the box: {s.Read?.Text.Contains("boxwords")}; {Line(p, s)}");
        });
        Scene("jsAlert", false, () =>
        {
            var p = Web.Add(Pages.Alert());
            var h = Open(b, p);
            Thread.Sleep(2500);
            var s = Warm(h);
            return (Has(s, p), $"behind: {Has(s, p)}, the alert: {s.Read?.Text.Contains("alertwords")}; {Line(p, s)}");
        });
        Scene("twoWindows", true, () =>
        {
            LabPage p = Web.Add(Pages.Article()), q = Web.Add(Pages.Other());
            var profile = Profile();
            nint h1 = Open(b, p, profile), h2 = Open(b, q, profile);
            Shot s1 = Warm(h1), s2 = Warm(h2);
            bool mixed = s1.Read?.Text.Contains("secondpage") == true || s2.Read?.Text.Contains("البرازيلي") == true;
            return (h1 != h2 && Has(s1, p) && Has(s2, q) && !mixed, $"two handles {h1 != h2}, mixed {mixed}; first: {Line(p, s1)}; second: {Line(q, s2)}");
        });
        Scene("backgroundTab", true, () =>
        {
            LabPage p = Web.Add(Pages.Article()), q = Web.Add(Pages.Other());
            var profile = Profile();
            var h1 = Open(b, p, profile);
            Warm(h1);   // the first tab's tree is on, then it goes to the background
            var h2 = Open(b, q, profile, newWindow: false);
            var s = Warm(h2);
            bool leaked = s.Read?.Text.Contains("البرازيلي") == true || s.Read?.Links.Any(l => l.Address.Contains("news.example.com")) == true;
            return (h1 == h2 && Has(s, q) && !leaked, $"same window {h1 == h2}, the active tab {Has(s, q)}, the background one read {leaked}; {Line(q, s)}");
        });
        Scene("passwordField", true, () =>
        {
            var h = Open(b, Web.Add(Pages.Secret()));
            Thread.Sleep(1000);
            var cold = Take(h);
            Thread.Sleep(1500);
            var warm = Take(h);
            // Cold too: not a word may come out before Chrome tells that the field is a password.
            return (warm.Read?.Refused == "password-field" && Empty(cold) && Empty(warm),
                $"cold {cold.Read?.Refused} {cold.Read?.Failed} ({cold.Read?.PasswordBefore}/{cold.Read?.PasswordAfter}, empty {Empty(cold)}), warm {warm.Read?.Refused} (empty {Empty(warm)})");
        });
        Scene("bankTitle", true, () =>
        {
            var s = Warm(Open(b, Web.Add(Pages.Bank())));
            return (s.Read?.Refused == "bank" && Empty(s), $"{s.Read?.Refused}");
        });
        Scene("incognito", true, () =>
        {
            var h = Open(b, Web.Add(Pages.Article()), extra: "--incognito");
            Shot cold = Take(h), s = Warm(h);
            bool ok = s.Read?.Refused == "private" && Empty(cold) && Empty(s);
            return (ok,
                $"cold {cold.Read?.Refused} {cold.Read?.Failed}, warm {s.Read?.Refused}; title «{Win.Title(h)}»" + (ok ? "" : $"; names: {Reader.Names(h, 60)}"));
        });
        Scene("hungBrowser", true, () =>
        {
            var h = Open(b, Web.Add(Pages.Article()));
            Warm(h);
            var p = Win.OpenProcess(0x800, 0, Win.Pid(h));   // PROCESS_SUSPEND_RESUME
            NtSuspendProcess(p);
            Shot s;
            try { s = Take(h); }
            finally { NtResumeProcess(p); Win.CloseHandle(p); }
            return (s.Read == null && s.Ms <= 3500, $"null {s.Read == null} in {s.Ms} ms");
        });
    }

    // ---- browsers
    private static string Profile() => Directory.CreateTempSubdirectory("sahar-lab-").FullName;

    /// <summary>Starts a normal browser on a throwaway profile (no debugging port, no accessibility flag, no extension) and
    /// waits for the page's window, without asking UI Automation anything.</summary>
    private static nint Open(Browser b, LabPage p, string? profile = null, bool newWindow = true, string extra = "")
    {
        profile ??= Profile();
        var start = new ProcessStartInfo(b.Exe) { UseShellExecute = false };
        string[] list = b.Id == "firefox"
            ? ["-no-remote", "-profile", profile, "-new-window", Web.Url(p)]
            : ["--user-data-dir=" + profile, "--no-first-run", "--no-default-browser-check", .. extra.Length > 0 ? [extra] : Array.Empty<string>(),
                .. newWindow ? ["--new-window"] : Array.Empty<string>(), Web.Url(p)];
        foreach (var a in list) start.ArgumentList.Add(a);
        using var process = Process.Start(start)!;
        Started.Add(process.Id);
        var clock = Stopwatch.StartNew();
        while (clock.ElapsedMilliseconds < 30000)
        {
            foreach (var h in Win.Tops())
            {
                if (Win.Class(h) is not ("Chrome_WidgetWin_1" or "MozillaWindowClass") || !Win.Title(h).Contains(p.Marker + " ", StringComparison.Ordinal)) continue;
                Started.Add((int)Win.Pid(h));   // Chrome started by an administrator may start itself again without the rights
                return h;
            }
            Thread.Sleep(50);
        }
        throw new TimeoutException($"no window of {p.Marker}; seen: {string.Join(" | ", Win.Tops().Select(Win.Title).Where(t => t.Length > 0))}");
    }

    private static void CloseAll()
    {
        if (_cover != 0) { DestroyWindow(_cover); _cover = 0; }
        foreach (var id in Started.Distinct())
        {
            try { using var p = Process.GetProcessById(id); p.Kill(entireProcessTree: true); p.WaitForExit(5000); }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception or AggregateException) { }
        }
        Started.Clear();
    }

    private static Shot Take(nint h)
    {
        var clock = Stopwatch.StartNew();
        var r = Reader.Read(h, []);
        return new(r, clock.ElapsedMilliseconds);
    }

    // ---- a plain window over the browser
    private static nint _cover;

    private static void Cover(nint h, int ms)
    {
        int* r = stackalloc int[4];
        Win.GetWindowRect(h, r);
        _cover = CreateWindowEx(0x8 | 0x80 | 0x08000000, "STATIC", "lab cover", 0x80000000 | 0x10000000, r[0], r[1], r[2] - r[0], r[3] - r[1], 0, 0, 0, 0);   // topmost, tool, no activation
        var clock = Stopwatch.StartNew();
        byte* msg = stackalloc byte[48];
        while (clock.ElapsedMilliseconds < ms)
        {
            while (PeekMessage(msg, 0, 0, 0, 1) != 0) DispatchMessage(msg);
            Thread.Sleep(20);
        }
    }

    [LibraryImport("user32.dll", EntryPoint = "SystemParametersInfoW")] private static partial int SystemParametersInfo(uint action, uint p, int* v, uint f);
    [LibraryImport("user32.dll", EntryPoint = "CreateWindowExW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial nint CreateWindowEx(uint ex, string cls, string name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint inst, nint p);
    [LibraryImport("user32.dll")] private static partial int DestroyWindow(nint h);
    [LibraryImport("user32.dll", EntryPoint = "PeekMessageW")] private static partial int PeekMessage(byte* msg, nint h, uint a, uint b, uint remove);
    [LibraryImport("user32.dll", EntryPoint = "DispatchMessageW")] private static partial nint DispatchMessage(byte* msg);
    [LibraryImport("ntdll.dll")] private static partial int NtSuspendProcess(nint p);
    [LibraryImport("ntdll.dll")] private static partial int NtResumeProcess(nint p);
}
