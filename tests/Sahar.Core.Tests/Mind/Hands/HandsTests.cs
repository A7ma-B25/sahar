using System.Text.Json;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Hands;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Tests.Mind.Hands;

/// <summary>0.23 Mark I-a «الإيدين» (spec §5, §9, §10.5–6): each hand's level, every limit, and no delete anywhere.</summary>
public sealed class HandsTests
{
    private static ToolCall Call(string tool, string args) => new(tool, JsonDocument.Parse(args).RootElement.Clone());
    private static readonly IAutonomyPolicy Policy = MindParts.Policy();
    private static readonly IToolRegistry Registry = MindParts.ToolRegistry(ToolCatalog.All);

    public static TheoryData<string, ActionClass> Levels => new()
    {
        { "app.list", ActionClass.Read }, { "file.find", ActionClass.Read }, { "clipboard.read", ActionClass.Read },
        { "system.battery", ActionClass.Read }, { "system.network", ActionClass.Read },
        { "app.open", ActionClass.A }, { "web.search", ActionClass.A }, { "web.open", ActionClass.A }, { "file.open", ActionClass.A },
        { "system.volume", ActionClass.A }, { "system.brightness", ActionClass.A }, { "window.switch", ActionClass.A },
        { "window.minimize", ActionClass.A }, { "window.maximize", ActionClass.A }, { "clipboard.write", ActionClass.A },
        { "note.file", ActionClass.A },
        { "app.close", ActionClass.B }, { "text.type", ActionClass.B }, { "downloads.tidy", ActionClass.B },
        { "system.lock", ActionClass.B }, { "system.sleep", ActionClass.B },
    };

    [Theory]
    [MemberData(nameof(Levels))]
    public void EveryHand_HasItsLevel(string tool, ActionClass level)
    {
        var spec = ToolCatalog.Get(tool);
        Assert.NotNull(spec);
        Assert.Equal(level, spec!.Class);
        Assert.Equal(level == ActionClass.Read, spec.ReadOnly);
    }

    [Fact]
    public void TheCatalog_IsExactlyTheSpecsList()
    {
        Assert.Equal(Levels.Select(r => r.Data.Item1).Order(), HandsCatalog.All.Select(t => t.Name).Order());
        Assert.Equal(HandsCatalog.All.Select(t => t.Name).Order(), HandsCatalog.Kinds.Keys.Order());
    }

    [Fact]
    public void EveryKindThatAlwaysAsks_IsClassB()
    {
        foreach (var t in HandsCatalog.All)
            if (HandsCatalog.AlwaysAsk.Contains(HandsCatalog.Kinds[t.Name])) Assert.Equal(ActionClass.B, t.Class);
        // and the other way round: every class-B hand is one of those kinds
        foreach (var t in HandsCatalog.All.Where(t => t.Class == ActionClass.B))
            Assert.Contains(HandsCatalog.Kinds[t.Name], HandsCatalog.AlwaysAsk);
    }

    // ---- delete is forbidden (spec §10.6) ----

    private static readonly string[] DeleteWords = ["delete", "remove", "erase", "wipe", "purge", "trash", "unlink", "rmdir", "shred", "destroy"];
    private static readonly string[] DeleteArabic = ["حذف", "احذف", "امسح", "مسح", "شيل الملف"];

    [Fact]
    public void NoTool_CanDelete()
    {
        Assert.DoesNotContain(HandsCatalog.Kinds.Values, k => k == HandKind.Delete);
        foreach (var t in ToolCatalog.All.Concat([MediaTools.Image, MediaTools.Voice]))
        {
            Assert.DoesNotContain(DeleteWords, w => t.Name.Contains(w, StringComparison.OrdinalIgnoreCase));
            Assert.DoesNotContain(DeleteWords, w => t.DescriptionAr.Contains(w, StringComparison.OrdinalIgnoreCase));
            foreach (var a in DeleteArabic)
                Assert.False(t.DescriptionAr.Contains(a, StringComparison.Ordinal) && !t.DescriptionAr.Contains("ما بمسح", StringComparison.Ordinal),
                    $"{t.Name} speaks of deleting");
        }
    }

    /// <summary>The engine's hands call no delete API at all (a source check: File.Delete, Directory.Delete, the shell's
    /// delete operations, the recycle bin).</summary>
    [Fact]
    public void TheEnginesHands_CallNoDeleteApi()
    {
        var dir = Path.Combine(Repo(), "src", "Sahar.Engine", "Hands");
        Assert.True(Directory.Exists(dir), dir);
        string[] apis = ["File.Delete", "Directory.Delete", "FileInfo.Delete", ".Delete(", "DeleteFile", "RemoveDirectory", "SHFileOperation",
            "FO_DELETE", "IFileOperation", "SHEmptyRecycleBin", "FileSystem.Delete", "MoveFileEx", "RecycleBin"];
        foreach (var file in Directory.EnumerateFiles(dir, "*.cs", SearchOption.AllDirectories))
        {
            var text = File.ReadAllText(file);
            foreach (var api in apis) Assert.False(text.Contains(api, StringComparison.Ordinal), $"{Path.GetFileName(file)} uses {api}");
        }
    }

    internal static string Repo()
    {
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "Sahar.slnx"))) d = d.Parent;
        return d?.FullName ?? throw new DirectoryNotFoundException("Sahar.slnx");
    }

    // ---- the policy: his lines only; B always asks; A acts ----

    [Theory]
    [InlineData("app.open", """{"name":"كروم"}""", Verdict.Act)]
    [InlineData("web.search", """{"query":"x"}""", Verdict.Act)]
    [InlineData("system.volume", """{"op":"mute"}""", Verdict.Act)]
    [InlineData("file.find", """{"name":"cv"}""", Verdict.Act)]
    [InlineData("app.close", """{"app":"Word"}""", Verdict.Ask)]
    [InlineData("text.type", """{"app":"Word","text":"x"}""", Verdict.Ask)]
    [InlineData("downloads.tidy", """{}""", Verdict.Ask)]
    [InlineData("system.lock", """{}""", Verdict.Ask)]
    [InlineData("system.sleep", """{}""", Verdict.Ask)]
    public void HisLine_ALevelActs_BLevelAsks(string tool, string args, Verdict verdict)
    {
        var call = Call(tool, args);
        Assert.True(Registry.Validate(call).Ok);
        var d = Policy.Decide(ToolCatalog.Get(tool)!, call, Registry.ClassOf(call), ActSource.User, new AutonomyContext());
        Assert.Equal(verdict, d.Verdict);
    }

    [Theory]
    [InlineData("app.open", """{"name":"كروم"}""")]
    [InlineData("web.search", """{"query":"x"}""")]
    [InlineData("file.find", """{"name":"cv"}""")]
    [InlineData("clipboard.read", """{}""")]
    [InlineData("system.lock", """{}""")]
    public void HerOwnInitiative_NeverUsesHands(string tool, string args)
    {
        var call = Call(tool, args);
        var d = Policy.Decide(ToolCatalog.Get(tool)!, call, Registry.ClassOf(call), ActSource.Self, new AutonomyContext());
        Assert.Equal(Verdict.Refuse, d.Verdict);
        Assert.Equal("self-hands", d.Reason);
    }

    [Fact]
    public void HerOwnInitiative_MayReadTheBattery()
    {
        var call = Call("system.battery", "{}");
        Assert.Equal(Verdict.Act, Policy.Decide(ToolCatalog.Get("system.battery")!, call, ActionClass.Read, ActSource.Self, new AutonomyContext()).Verdict);
    }

    [Fact]
    public void ATaintedTurn_AsksEvenForAnALevelHand()
    {
        var call = Call("web.search", """{"query":"x"}""");
        Assert.Equal(Verdict.Ask, Policy.Decide(ToolCatalog.Get("web.search")!, call, ActionClass.A, ActSource.User, new AutonomyContext(Tainted: true)).Verdict);
    }

    // ---- files ----

    [Theory]
    [InlineData("setup.exe")]
    [InlineData("SETUP.EXE")]
    [InlineData("run.bat")]
    [InlineData("x.cmd")]
    [InlineData("tool.ps1")]
    [InlineData("a.vbs")]
    [InlineData("a.js")]
    [InlineData("a.msi")]
    [InlineData("shortcut.lnk")]
    [InlineData("site.url")]
    [InlineData("a.scr")]
    [InlineData("a.hta")]
    [InlineData("a.reg")]
    [InlineData("a.jar")]
    [InlineData("a.py")]
    [InlineData("disk.iso")]
    [InlineData("macro.docm")]
    [InlineData("invoice.pdf.exe")]
    [InlineData("invoice.exe.")]
    [InlineData("invoice.exe  ")]
    [InlineData("notes.txt:evil.exe")]
    [InlineData("README")]
    [InlineData("")]
    public void Executables_AndScripts_NeverOpen(string name) => Assert.True(HandsRules.IsExecutable(name));

    [Theory]
    [InlineData("السيرة الذاتية.pdf")]
    [InlineData("photo.JPG")]
    [InlineData("budget.xlsx")]
    [InlineData("song.mp3")]
    [InlineData("notes.txt")]
    [InlineData("exe.pdf")]
    public void Documents_MayOpen(string name) => Assert.False(HandsRules.IsExecutable(name));

    [Theory]
    [InlineData(@"C:\Users\a\Documents\cv.pdf", true)]
    [InlineData(@"C:\Users\a\documents\sub\cv.pdf", true)]
    [InlineData(@"C:\Users\a\Downloads\x.zip", true)]
    [InlineData(@"C:\Users\a\Documents", false)]
    [InlineData(@"C:\Users\a\DocumentsX\cv.pdf", false)]
    [InlineData(@"C:\Users\a\Documents\..\AppData\x.txt", false)]
    [InlineData(@"C:\Windows\System32\drivers\etc\hosts", false)]
    [InlineData(@"\\server\share\Documents\x.pdf", false)]
    [InlineData(@"D:\x.pdf", false)]
    public void Paths_OnlyUnderTheFourRoots(string path, bool inside)
    {
        string[] roots = [@"C:\Users\a\Desktop", @"C:\Users\a\Documents", @"C:\Users\a\Downloads", @"C:\Users\a\Pictures"];
        Assert.Equal(inside, HandsRules.UnderRoots(path, roots));
    }

    [Fact]
    public void FileOpen_OnlyAResultOfTheLastFind_AndOnlyWhileFresh()
    {
        var now = DateTimeOffset.Parse("2026-11-30T10:00:00Z");
        var tokens = new FindTokens(() => now);
        var issued = tokens.Issue(Enumerable.Range(1, 14).Select(i => $@"C:\Users\a\Documents\f{i}.pdf"));
        Assert.Equal(FindTokens.Max, issued.Count);
        Assert.Equal("f1", issued[0].Id);
        Assert.Equal(@"C:\Users\a\Documents\f3.pdf", tokens.Resolve("f3"));
        Assert.Null(tokens.Resolve("f11"));
        Assert.Null(tokens.Resolve(@"C:\Users\a\Documents\f3.pdf"));
        tokens.Issue([@"C:\Users\a\Pictures\p.png"]);
        Assert.Null(tokens.Resolve("f3"));   // the older search is gone
        Assert.Equal(@"C:\Users\a\Pictures\p.png", tokens.Resolve("f1"));
        now += FindTokens.Life + TimeSpan.FromSeconds(1);
        Assert.Null(tokens.Resolve("f1"));
    }

    [Theory]
    [InlineData("f1", true)]
    [InlineData("f10", true)]
    [InlineData("f0", false)]
    [InlineData("f01", false)]
    [InlineData("f11", false)]
    [InlineData("F1", false)]
    [InlineData("1", false)]
    public void FindIds(string id, bool ok) => Assert.Equal(ok, FindTokens.IsId(id));

    [Theory]
    [InlineData("السيرة الذاتية.pdf", "السيرة الذاتية", 3)]
    [InlineData("السيرة الذاتية 2026.pdf", "السيره", 2)]
    [InlineData("my cv final.docx", "cv final", 1)]
    [InlineData("budget.xlsx", "cv", null)]
    public void FindScore(string file, string query, int? score) => Assert.Equal(score, FindTokens.Score(file, query));

    // ---- links ----

    [Theory]
    [InlineData("https://example.com", "https://example.com/")]
    [InlineData("https://ar.wikipedia.org/wiki/حلب", "https://ar.wikipedia.org/wiki/%D8%AD%D9%84%D8%A8")]
    [InlineData("http://example.com", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("file:///C:/x.exe", null)]
    [InlineData("ftp://example.com", null)]
    [InlineData("https://user:pw@example.com", null)]
    [InlineData("https://exa mple.com", null)]
    [InlineData("example.com", null)]
    [InlineData("", null)]
    public void Links_HttpsOnly(string raw, string? expected) => Assert.Equal(expected, HandsRules.HttpsUrl(raw));

    [Fact]
    public void ALink_OpensWithoutAsking_OnlyWhenHeGaveIt()
    {
        var his = HandsRules.Links("افتحيلي https://example.com/page، وشكراً");
        Assert.Equal(["https://example.com/page"], his);
        Assert.True(HandsRules.FromHim("https://example.com/page", his, tainted: false));
        Assert.True(HandsRules.FromHim("https://example.com/page/", his, tainted: false));
        Assert.False(HandsRules.FromHim("https://evil.example/page", his, tainted: false));   // from a page or a file
        Assert.False(HandsRules.FromHim("https://example.com/page", his, tainted: true));     // after untrusted text
        Assert.False(HandsRules.FromHim("https://example.com/page", [], tainted: false));
    }

    [Fact]
    public void Search_IsOneFixedAddress()
    {
        Assert.Equal("https://www.google.com/search?q=%D8%A3%D8%B3%D8%B9%D8%A7%D8%B1%20%D8%A7%D9%84%D9%84%D8%A7%D8%A8%D8%AA%D9%88%D8%A8%D8%A7%D8%AA",
            HandsRules.SearchUrl(" أسعار اللابتوبات "));
        Assert.StartsWith(HandsRules.SearchBase, HandsRules.SearchUrl("x&y=javascript:1"));
        Assert.DoesNotContain("&y=", HandsRules.SearchUrl("x&y=1"));
    }

    // ---- apps ----

    private static readonly string[] StartMenu = ["Google Chrome", "Microsoft Edge", "Word", "Excel", "Notepad", "Calculator", "Telegram Desktop",
        "Visual Studio Code", "Windows PowerShell", "Command Prompt", "Spotify", "Settings"];

    [Theory]
    [InlineData("كروم", "Google Chrome")]
    [InlineData("google chrome", "Google Chrome")]
    [InlineData("وورد", "Word")]
    [InlineData("اكسل", "Excel")]
    [InlineData("الحاسبة", "Calculator")]
    [InlineData("تلغرام", "Telegram Desktop")]
    [InlineData("vs code", "Visual Studio Code")]
    [InlineData("spot", "Spotify")]
    [InlineData("C:\\Windows\\System32\\cmd.exe", null)]
    [InlineData("cmd.exe /c del x", null)]
    [InlineData("powershell -c x", null)]
    [InlineData("فوتوشوب", null)]
    [InlineData("", null)]
    public void Apps_OnlyFromTheStartMenuList(string asked, string? expected) => Assert.Equal(expected, HandsRules.MatchApp(asked, StartMenu));

    [Fact]
    public void AnAmbiguousName_MatchesNothing() => Assert.Null(HandsRules.MatchApp("micro", ["Microsoft Edge", "Microsoft Teams"]));

    // ---- her note files ----

    [Theory]
    [InlineData("قائمة المشتريات", "قائمة المشتريات.txt")]
    [InlineData("..\\..\\Windows\\win.ini", "----Windowswin-ini.txt")]
    [InlineData("evil.exe", "evil-exe.txt")]
    [InlineData("a.txt", "a.txt")]
    [InlineData("CON", "ملاحظة-20261130-1000.txt")]
    [InlineData("", "ملاحظة-20261130-1000.txt")]
    [InlineData("a:b*c?", "abc.txt")]
    public void NoteFile_NamesAreSafe(string name, string expected) =>
        Assert.Equal(expected, HandsRules.NoteFileName(name, DateTimeOffset.Parse("2026-11-30T10:00:00+00:00")));

    [Fact]
    public void NoteFile_NeverOverwrites()
    {
        var have = new HashSet<string> { "x.txt", "x (2).txt" };
        Assert.Equal("x (3).txt", HandsRules.FreeName("x.txt", have.Contains));
        Assert.Equal("y.txt", HandsRules.FreeName("y.txt", have.Contains));
    }

    // ---- downloads.tidy: moves by type, never overwrites, skips running downloads ----

    [Fact]
    public void Tidy_MovesByType_NeverOverwrites_SkipsPartials()
    {
        var existing = new HashSet<string> { "صور\\a.png" };
        var plan = HandsRules.TidyPlan(["a.png", "b.pdf", "c.mp4", "d.zip", "e.exe", "f.crdownload", ".hidden", "g.xyz", "h.part"],
            (folder, name) => existing.Contains(folder + "\\" + name));
        Assert.Equal(
        [
            ("a.png", "صور", "a (2).png"), ("b.pdf", "مستندات", "b.pdf"), ("c.mp4", "فيديوهات", "c.mp4"), ("d.zip", "مضغوطات", "d.zip"),
            ("e.exe", "برامج", "e.exe"), ("g.xyz", "تانية", "g.xyz"),
        ], plan);
    }

    // ---- her lines ----

    [Fact]
    public void Lines_SayWhatHappened_AndTheQuestionsSayWhatWillHappen()
    {
        Assert.Equal("فتحتلك البحث 🔎", ToolTemplates.Done(Call("web.search", """{"query":"x"}""")));
        Assert.Equal("حطّيت الصوت على 40٪", ToolTemplates.Done(Call("system.volume", """{"op":"set","level":40}""")));
        Assert.Contains("ما بمسح شي", ToolTemplates.Question(Call("downloads.tidy", "{}")));
        Assert.Contains("بسكّر", ToolTemplates.Question(Call("app.close", """{"app":"Word"}""")));
        Assert.Equal("بقفل الجهاز؟", ToolTemplates.Question(Call("system.lock", "{}")));
        Assert.Contains("مو إنت يلي بعتّه", ToolTemplates.Question(Call("web.open", """{"url":"https://example.com"}""")));
    }

    [Fact]
    public void WorkFaces_ForHands()
    {
        Assert.Equal(Sahar.Core.Expressions.WorkState.Searching, HandsCatalog.Face("web.search"));
        Assert.Equal(Sahar.Core.Expressions.WorkState.Reading, HandsCatalog.Face("file.find"));
        Assert.Equal(Sahar.Core.Expressions.WorkState.Running, HandsCatalog.Face("app.open"));
    }
}

/// <summary>0.23 spec §7: a hand that worked gives her pride; one that failed, a small disappointment (the events the
/// engine posts for every non-read hand: task.done / task.failed).</summary>
public sealed class HandsHeartTests
{
    [Fact]
    public void Success_IsPride_Failure_IsDisappointment()
    {
        var a = Sahar.Core.Heart.Appraisal.Default;
        Assert.Contains(a.For("task.done"), d => d.Feeling == Sahar.Core.Heart.Feeling.Pride && d.Value > 0);
        Assert.Contains(a.For("task.failed"), d => d.Feeling == Sahar.Core.Heart.Feeling.Disappointment && d.Value > 0);
        Assert.DoesNotContain(a.For("task.done"), d => d.Feeling == Sahar.Core.Heart.Feeling.Disappointment);
    }
}
