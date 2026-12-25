using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Sahar.Core.Mind.Hands;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Text;
using Sahar.Engine.Diagnostics;

namespace Sahar.Engine.Hands;

/// <summary>
/// 0.23 Mark I-a «الإيدين» in the engine: each hand of <see cref="HandsCatalog"/> mapped to Windows. Core decided before
/// anything here runs (the call is valid, his level allows it); these functions re-check what they touch (the path is
/// under the four roots and never an executable, the link is https, the app is one of the Start menu's) and report the
/// truth. In test mode every launch and system change is recorded (<see cref="Record"/>) instead of done. Logs: the
/// tool and a code only — never a name, a path, a link, a title or text. Nothing here deletes anything.
/// </summary>
internal sealed class Hands(bool testMode, Func<nint> herWindow, Senses.ClipboardSense clipboard)
{
    private readonly FindTokens _found = new(() => DateTimeOffset.Now);
    private readonly List<string> _record = [];

    /// <summary>Test mode: what her hands would have done (kind and target), for the UI stage only (never the log).</summary>
    public IReadOnlyList<string> Record => _record;

    private void Did(string what)
    {
        if (_record.Count > 50) _record.RemoveAt(0);
        _record.Add(what);
    }

    private static ToolOutcome Ok(ToolCall c, string? summary = null, string? data = null) => new(true, summary ?? ToolTemplates.Done(c), data);
    private static ToolOutcome No(string code, string line) => ToolOutcome.Fail(code, line);
    private static string? Str(ToolCall c, string k) =>
        c.Args.ValueKind == JsonValueKind.Object && c.Args.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    private static int? Int(ToolCall c, string k) =>
        c.Args.ValueKind == JsonValueKind.Object && c.Args.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : null;

    // ---- opening things ----

    /// <summary>ShellExecute «open» on a target she already checked (a Start-menu shortcut, an https link, a found file).</summary>
    private unsafe bool Launch(string kind, string target)
    {
        if (testMode) { Did(kind + ":" + target); return true; }
        fixed (char* verb = "open")
        fixed (char* file = target)
            return Native.ShellExecute(0, verb, file, null, null, 1 /* SW_SHOWNORMAL */) > 32;
    }

    public ToolOutcome WebSearch(ToolCall c) =>
        Launch("search", HandsRules.SearchUrl(Str(c, "query") ?? "")) ? Ok(c) : No("failed", "ما قدرت افتح المتصفح.");

    public ToolOutcome WebOpen(ToolCall c)
    {
        if (HandsRules.HttpsUrl(Str(c, "url")) is not { } url) return No("invalid", "بفتح روابط https بس.");
        return Launch("link", url) ? Ok(c) : No("failed", "ما قدرت افتح المتصفح.");
    }

    public async Task<ToolOutcome> AppOpenAsync(ToolCall c)
    {
        var apps = await StartMenu.ListAsync();
        if (HandsRules.MatchApp(Str(c, "name"), apps.Select(a => a.Name).ToList()) is not { } name)
            return No("unavailable", "ما لقيت هالبرنامج بقائمة ابدأ.");
        var app = apps.First(a => a.Name == name);
        bool ok = testMode ? Launch("app", app.Name) : await StartMenu.LaunchAsync(app);
        Log.Write($"hands: app.open {(ok ? "ok" : "failed")}");
        return ok ? Ok(c, $"فتحتلك {ToolTemplates.Iso(app.Name)}") : No("failed", "ما قدرت افتحه.");
    }

    // ---- 0.32.1 «افتحي»: no question, his own line only (MindEngine.Open) ----

    /// <summary>Lists the Start menu ahead, so his first «افتحي» does not wait for it.</summary>
    public static void Prewarm() => StartMenu.ListAsync().ContinueWith(_ => { }, TaskScheduler.Default);

    /// <summary>The Start menu within <paramref name="wait"/>: the fresh list, else the last one while a new one is made;
    /// null when none is ready yet.</summary>
    public static async Task<IReadOnlyList<StartApp>?> AppsAsync(TimeSpan wait)
    {
        var list = StartMenu.ListAsync();
        if (await Task.WhenAny(list, Task.Delay(wait)) == list && list.IsCompletedSuccessfully) return list.Result;
        return StartMenu.Last;
    }

    /// <summary>A site or his link in his browser: https to a public host only (checked again here). "ok", "no-browser"
    /// (Windows has nothing that opens links), "invalid" or "failed". Call on the UI thread (test mode records it).</summary>
    public async Task<string> OpenUrlAsync(string url)
    {
        if (HandsRules.HttpsUrl(url) is not { } u || !Sahar.Core.Jobs.UrlGuard.PublicHost(u)) return "invalid";
        if (testMode) { Did("link:" + u); return "ok"; }
        nint code = 0;
        if (await StartMenu.Sta(() => (code = StartMenu.Shell(u)) > 32)) return "ok";
        return code is 27 or 31 ? "no-browser" : "failed";   // SE_ERR_ASSOCINCOMPLETE, SE_ERR_NOASSOC
    }

    /// <summary>An app of the Start menu list. Call on the UI thread (test mode records it).</summary>
    public Task<bool> OpenAppAsync(StartApp app)
    {
        if (testMode) { Did("app:" + app.Name); return Task.FromResult(true); }
        return StartMenu.LaunchAsync(app);
    }

    // ---- his files ----

    public static IReadOnlyList<(string Label, string Path)> Roots()
    {
        var list = new List<(string, string)>();
        void Add(string label, string? path) { if (!string.IsNullOrEmpty(path) && Directory.Exists(path)) list.Add((label, path)); }
        Add("سطح المكتب", Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory));
        Add("المستندات", Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments));
        Add("التنزيلات", HandsNative.KnownFolder(HandsNative.FolderDownloads));
        Add("الصور", Environment.GetFolderPath(Environment.SpecialFolder.MyPictures));
        return list;
    }

    public Task<ToolOutcome> FileFindAsync(ToolCall c)
    {
        var query = Str(c, "name") ?? "";
        return Task.Run(() =>
        {
            var roots = Roots();
            var hits = new List<(int Score, DateTime At, string Path, string Label, string Rel)>();
            var opts = new EnumerationOptions
            {
                RecurseSubdirectories = true, MaxRecursionDepth = 4, IgnoreInaccessible = true, ReturnSpecialDirectories = false,
                AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
            };
            var clock = Stopwatch.StartNew();
            int seen = 0;
            foreach (var (label, root) in roots)
            {
                try
                {
                    foreach (var path in Directory.EnumerateFiles(root, "*", opts))
                    {
                        if (++seen > 40000 || clock.Elapsed > TimeSpan.FromSeconds(4)) break;
                        var name = Path.GetFileName(path);
                        if (FindTokens.Score(name, query) is not { } score) continue;
                        DateTime at;
                        try { at = File.GetLastWriteTimeUtc(path); } catch (IOException) { at = DateTime.MinValue; }
                        var rel = Path.GetRelativePath(root, Path.GetDirectoryName(path)!);
                        hits.Add((score, at, path, label, rel == "." ? label : label + "\\" + rel));
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            var best = hits.OrderByDescending(h => h.Score).ThenByDescending(h => h.At).Take(FindTokens.Max).ToList();
            Log.Write($"hands: file.find {best.Count} ({clock.ElapsedMilliseconds}ms)");
            return (best, roots);
        }).ContinueWith(t =>
        {
            var (best, _) = t.Result;
            var ids = _found.Issue(best.Select(b => b.Path));
            using var ms = new MemoryStream();
            using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
            {
                w.WriteStartObject();
                w.WriteStartArray("found");
                for (int i = 0; i < ids.Count; i++)
                {
                    w.WriteStartObject();
                    w.WriteString("id", ids[i].Id);
                    w.WriteString("name", ToolOutput.Sanitize(Path.GetFileName(best[i].Path)));
                    w.WriteString("folder", ToolOutput.Sanitize(best[i].Rel));
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteEndObject();
            }
            var data = Encoding.UTF8.GetString(ms.ToArray());
            var summary = ids.Count == 0 ? "ما لقيت ملف بهالاسم."
                : Digits.Shown($"لقيت {ids.Count}: ") + string.Join("، ", best.Take(3).Select(b => ToolTemplates.Iso(ToolOutput.Sanitize(Path.GetFileName(b.Path))) + " (" + b.Label + ")"));
            return new ToolOutcome(true, summary, data);
        }, TaskScheduler.Default);
    }

    public ToolOutcome FileOpen(ToolCall c)
    {
        if (_found.Resolve(Str(c, "id")) is not { } path) return No("invalid", "بفتح بس ملف لقيته قبل شوي، قلّي شو دوّر.");
        var roots = Roots().Select(r => r.Path).ToList();
        if (!HandsRules.UnderRoots(path, roots)) return No("refused", "هالملف برّا المجلدات يلي بفتح منها.");
        if (HandsRules.IsExecutable(path)) return No("refused", "ما بفتح برامج أو سكربتات أبداً، افتحه إنت إذا بدك.");
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || (info.Attributes & FileAttributes.ReparsePoint) != 0) return No("unavailable", "ما عاد موجود هالملف.");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return No("unavailable", "ما قدرت وصله."); }
        return Launch("file", path) ? Ok(c, "فتحتلك " + ToolTemplates.Iso(ToolOutput.Sanitize(Path.GetFileName(path)))) : No("failed", "ما قدرت افتحه.");
    }

    public ToolOutcome NoteFile(ToolCall c)
    {
        try
        {
            var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Sahar");
            Directory.CreateDirectory(dir);
            var name = HandsRules.FreeName(HandsRules.NoteFileName(Str(c, "name"), DateTimeOffset.Now), n => File.Exists(Path.Combine(dir, n)));
            using (var f = new FileStream(Path.Combine(dir, name), FileMode.CreateNew, FileAccess.Write))
            {
                var bytes = new UTF8Encoding(true).GetPreamble().Concat(Encoding.UTF8.GetBytes(Str(c, "text") ?? "")).ToArray();
                f.Write(bytes);
            }
            Log.Write("hands: note.file ok");
            return Ok(c, $"كتبتلك {ToolTemplates.Iso(name)} بمجلدي (المستندات\\Sahar)");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Write($"hands: note.file failed ({e.GetType().Name})");
            return No("failed", "ما قدرت اكتب الملف.");
        }
    }

    /// <summary>downloads.tidy (his yes came first): files directly in Downloads move into folders by type; nothing is
    /// overwritten or deleted; a file in use stays where it is.</summary>
    public Task<ToolOutcome> TidyAsync(ToolCall c) => Task.Run(() =>
    {
        var dir = HandsNative.KnownFolder(HandsNative.FolderDownloads);
        if (dir is null || !Directory.Exists(dir)) return No("unavailable", "ما لقيت مجلد التنزيلات.");
        var files = new DirectoryInfo(dir).EnumerateFiles()
            .Where(f => (f.Attributes & (FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint)) == 0)
            .Select(f => f.Name).ToList();
        var plan = HandsRules.TidyPlan(files, (folder, name) => File.Exists(Path.Combine(dir, folder, name)) || Directory.Exists(Path.Combine(dir, folder, name)));
        int moved = 0;
        foreach (var (file, folder, target) in plan)
        {
            if (testMode) { Did("tidy:" + folder); moved++; continue; }
            try
            {
                var to = Path.Combine(dir, folder);
                if (File.Exists(to)) continue;   // a file with the folder's name: never touched
                Directory.CreateDirectory(to);
                File.Move(Path.Combine(dir, file), Path.Combine(to, target), overwrite: false);
                moved++;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        Log.Write($"hands: downloads.tidy {moved}/{plan.Count}");
        return moved == 0 && plan.Count > 0 ? No("failed", "ما قدرت انقل ولا ملف (يمكن مفتوحين).")
            : Ok(c, moved == 0 ? "التنزيلات مرتّبة أصلاً." : Digits.Shown($"رتّبت التنزيلات: نقلت {moved} ملف لمجلدات حسب النوع."));
    });

    // ---- the clipboard ----

    public ToolOutcome ClipboardRead(ToolCall c)
    {
        var (text, why) = clipboard.ReadNow();
        if (text is null)
            return why == "private" ? No("refused", "هالنسخة خاصة (كلمة سر أو برنامج كلمات سر)، ما بقراها.")
                : why == "busy" ? No("failed", "الحافظة مشغولة هلق.") : Ok(c, "الحافظة فاضية.", """{"text":""}""");
        var clean = ToolOutput.Sanitize(text.Length > HandsCatalog.ClipMax ? text[..HandsCatalog.ClipMax] : text);
        return Ok(c, "قريت يلي منسوخ.", JsonSerializer.Serialize(new Dictionary<string, string> { ["text"] = clean }, HandsJson.Default.DictionaryStringString));
    }

    public ToolOutcome ClipboardWrite(ToolCall c)
    {
        var text = Str(c, "text") ?? "";
        if (testMode) { Did("clipboard:" + text.Length.ToString(CultureInfo.InvariantCulture)); return Ok(c); }
        return clipboard.PutBack(new Sahar.Core.Senses.ClipItem(Sahar.Core.Senses.ClipKind.Text, text, null, 0, 0, DateTimeOffset.Now)) ? Ok(c) : No("failed", "الحافظة مشغولة هلق.");
    }

    // ---- the PC ----

    public unsafe ToolOutcome Battery(ToolCall c)
    {
        SYSTEM_POWER_STATUS s;
        if (Native.GetSystemPowerStatus(&s) == 0 || (s.BatteryFlag & 128) != 0 || s.BatteryLifePercent == 255)
            return Ok(c, "ما في بطارية، الجهاز عالكهربا.", """{"battery":false}""");
        bool charging = s.ACLineStatus == 1;
        return Ok(c, Digits.Shown($"البطارية {s.BatteryLifePercent}%{(charging ? "، عم تشحن" : "")}"),
            FormattableString.Invariant($$"""{"battery":true,"percent":{{s.BatteryLifePercent}},"charging":{{(charging ? "true" : "false")}}}"""));
    }

    public ToolOutcome NetworkNow(ToolCall c)
    {
        try
        {
            var p = Windows.Networking.Connectivity.NetworkInformation.GetInternetConnectionProfile();
            bool online = p?.GetNetworkConnectivityLevel() == Windows.Networking.Connectivity.NetworkConnectivityLevel.InternetAccess;
            bool wifi = p?.IsWlanConnectionProfile == true;
            return Ok(c, online ? (wifi ? "النت شغّال عالواي فاي." : "النت شغّال.") : "النت مقطوع.",
                $$"""{"online":{{(online ? "true" : "false")}},"wifi":{{(wifi ? "true" : "false")}}}""");
        }
        catch (Exception) { return No("failed", "ما قدرت اعرف حالة النت."); }
    }

    public ToolOutcome Volume(ToolCall c)
    {
        var op = Str(c, "op") ?? "up";
        if (testMode) { Did("volume:" + op + (Int(c, "level") is { } l ? ":" + l.ToString(CultureInfo.InvariantCulture) : "")); return Ok(c); }
        var r = Speakers.Apply(op, Int(c, "level"));
        Log.Write($"hands: volume {op} {(r is null ? "failed" : "ok")}");
        return r is null ? No("failed", "ما قدرت وصل للسمّاعات.") : Ok(c);
    }

    public ToolOutcome Brightness(ToolCall c)
    {
        var op = Str(c, "op") ?? "up";
        if (testMode) { Did("brightness:" + op + (Int(c, "level") is { } l ? ":" + l.ToString(CultureInfo.InvariantCulture) : "")); return Ok(c); }
        bool ok = Screen.Brightness(op, Int(c, "level"), herWindow());
        Log.Write($"hands: brightness {op} {(ok ? "ok" : "unsupported")}");
        return ok ? Ok(c) : No("unavailable", "ما بقدر غيّر السطوع بهالشاشة.");
    }

    public ToolOutcome Lock(ToolCall c)
    {
        if (testMode) { Did("lock"); return Ok(c); }
        return HandsNative.LockWorkStation() != 0 ? Ok(c) : No("failed", "ما قدرت اقفله.");
    }

    public ToolOutcome Sleep(ToolCall c)
    {
        if (testMode) { Did("sleep"); return Ok(c); }
        // after her reply: the PC sleeps a moment later (her line reaches him first)
        _ = Task.Run(async () => { await Task.Delay(1500); HandsNative.SetSuspendState(0, 0, 0); });
        return Ok(c);
    }

    // ---- windows and apps ----

    public ToolOutcome AppList(ToolCall c)
    {
        var names = Apps.Running().Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).Take(30).ToList();
        if (names.Count == 0) return Ok(c, "ما في برامج مفتوحة.", """{"apps":[]}""");
        var data = JsonSerializer.Serialize(new Dictionary<string, List<string>> { ["apps"] = names.Select(ToolOutput.Sanitize).ToList() }, HandsJson.Default.DictionaryStringListString);
        return Ok(c, "مفتوح: " + string.Join("، ", names.Take(8).Select(n => ToolTemplates.Iso(ToolOutput.Sanitize(n)))), data);
    }

    /// <summary>25/12 his dictation, into the field he is in: only while <paramref name="window"/> is still in front, never into a password field, and
    /// not while he holds a key that would turn letters into commands. Null: written; else why not (moved | password | keys | failed) and what is
    /// left of it. Not on the UI thread. A field Windows cannot tell about is asked three times and then taken as any other: he chose it, and his
    /// own words are all that goes in. Windows says nothing when a program run as administrator refuses the keys.</summary>
    public (string? Why, string Left) TypeHere(nint window, string text, bool real = false)
    {
        if (testMode && !real) { Did("dictate:" + text.Length.ToString(CultureInfo.InvariantCulture)); return (null, ""); }
        static bool Held() => new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }.Any(vk => Native.GetAsyncKeyState(vk) < 0);   // Shift, Ctrl, Alt, Win
        for (int i = 0; i < 60 && Held(); i++) Thread.Sleep(50);
        if (Held()) return ("keys", text);
        if (window == 0 || Native.GetForegroundWindow() != window) return ("moved", text);
        bool? password = null;
        for (int i = 0; i < 3 && password is null; i++) password = Sahar.Engine.Glances.Uia.FocusedIsPassword(0, TimeSpan.FromMilliseconds(800));
        if (password == true) return ("password", text);
        int typed = Keyboard.Type(text, window);
        return typed == text.Length ? (null, "") : (Native.GetForegroundWindow() == window ? "failed" : "moved", text[typed..]);
    }

    /// <summary>window.switch / minimize / maximize, app.close, text.type: the app's main window by its running name.</summary>
    public unsafe ToolOutcome Window(ToolCall c)
    {
        var running = Apps.Running();
        if (HandsRules.MatchApp(Str(c, "app"), running.Select(a => a.Name).Distinct(StringComparer.OrdinalIgnoreCase).ToList()) is not { } name)
            return No("unavailable", "هالبرنامج مو مفتوح هلق.");
        var app = running.First(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase));
        var said = ToolTemplates.Iso(app.Name);
        switch (c.Tool)
        {
            case "window.switch":
                if (testMode) { Did("switch:" + app.Name); return Ok(c, $"جبتلك {said} لقدّام"); }
                return Apps.Front(app.Hwnd) ? Ok(c, $"جبتلك {said} لقدّام") : No("failed", "ويندوز ما خلّاني جيبه لقدّام.");
            case "window.minimize":
                if (testMode) { Did("minimize:" + app.Name); return Ok(c, $"صغّرت {said}"); }
                Native.ShowWindow(app.Hwnd, 6 /* SW_MINIMIZE */);
                return Ok(c, $"صغّرت {said}");
            case "window.maximize":
                if (testMode) { Did("maximize:" + app.Name); return Ok(c, $"كبّرت {said}"); }
                Native.ShowWindow(app.Hwnd, 3 /* SW_MAXIMIZE */);
                return Ok(c, $"كبّرت {said}");
            case "app.close":
                if (testMode) { Did("close:" + app.Name); return Ok(c, $"سكّرت {said}"); }
                foreach (var w in running.Where(a => a.Pid == app.Pid)) Native.PostMessage(w.Hwnd, 0x0010 /* WM_CLOSE */, 0, 0);
                Log.Write("hands: app.close sent");
                return Ok(c, $"طلبت من {said} يتسكّر (إذا في شي مو محفوظ رح يسألك)");
            case "text.type":
                var text = Str(c, "text") ?? "";
                if (testMode) { Did("type:" + app.Name + ":" + text.Length.ToString(CultureInfo.InvariantCulture)); return Ok(c, $"كتبت النص بـ {said}"); }
                if (!Apps.Front(app.Hwnd)) return No("failed", "ويندوز ما خلّاني جيبه لقدّام.");
                Thread.Sleep(200);
                uint pid;
                HandsNative.GetWindowThreadProcessId(Native.GetForegroundWindow(), &pid);
                if (pid != app.Pid) return No("failed", "ما قدرت كون جوّا هالشباك، ما كتبت شي.");
                bool typed = Keyboard.Type(text, Native.GetForegroundWindow()) == text.Length;
                Log.Write($"hands: text.type {(typed ? "ok" : "failed")} ({text.Length} chars)");
                return typed ? Ok(c, $"كتبت النص بـ {said}") : No("failed", "ما قدرت اكتب.");
        }
        return No("unavailable", ToolTemplates.Unavailable);
    }
}

[System.Text.Json.Serialization.JsonSerializable(typeof(Dictionary<string, string>))]
[System.Text.Json.Serialization.JsonSerializable(typeof(Dictionary<string, List<string>>))]
internal sealed partial class HandsJson : System.Text.Json.Serialization.JsonSerializerContext;
