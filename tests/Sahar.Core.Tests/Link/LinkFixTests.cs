using Sahar.Core.Link;
using Sahar.Core.Menu;

namespace Sahar.Core.Tests.Link;

/// <summary>0.21.1 (the owner's laptop): trust in her install folder too (the MCPB extension runs Sahar.Link from
/// Claude's folder), the client's dial and retry with truthful words, the newest client wins, sahar_menu presses its
/// leaf commands, and sahar_windows' rules.</summary>
public sealed class LinkFixTests
{
    private static readonly string App = Path.Combine(Path.GetTempPath(), "Programs", "Sahar");
    private static readonly string Ext = Path.Combine(Path.GetTempPath(), "Claude-Data", "Extensions", "sahar", "server");

    // ---- A: trust ----

    [Fact]
    public void Trust_TheEngineAtHerInstallLocation_FromClaudesExtensionFolder()
    {
        Assert.True(LinkTrust.Server(Path.Combine(App, "Sahar.Engine.exe"), Ext, App));
        Assert.True(LinkTrust.Server(Path.Combine(App, "sahar.engine.EXE"), Ext, App + Path.DirectorySeparatorChar));
    }

    [Fact]
    public void Trust_TheEngineBesideSaharLink_StillTrusted()
    {
        Assert.True(LinkTrust.Server(Path.Combine(Ext, "Sahar.Engine.exe"), Ext, App));
        Assert.True(LinkTrust.Server(Path.Combine(Ext, "Sahar.Engine.exe"), Ext, null));
    }

    [Fact]
    public void Trust_AnythingElse_Refused()
    {
        Assert.False(LinkTrust.Server(Path.Combine(App, "Other.exe"), Ext, App));
        Assert.False(LinkTrust.Server(Path.Combine(Path.GetTempPath(), "Elsewhere", "Sahar.Engine.exe"), Ext, App));
        Assert.False(LinkTrust.Server(Path.Combine(App, "sub", "Sahar.Engine.exe"), Ext, App));
        Assert.False(LinkTrust.Server(null, Ext, App));
        Assert.False(LinkTrust.Server("", Ext, App));
    }

    [Fact]
    public void Trust_InstallFolder_FromTheUninstallKey_ElseLocalAppDataPrograms()
    {
        var local = Path.Combine(Path.GetTempPath(), "Local");
        Assert.Equal(App, LinkTrust.InstallFolder(App, local));
        Assert.Equal(Path.Combine(local, "Programs", "Sahar"), LinkTrust.InstallFolder(null, local));
        Assert.Equal(Path.Combine(local, "Programs", "Sahar"), LinkTrust.InstallFolder("  ", local));
        Assert.Equal(@"Software\Microsoft\Windows\CurrentVersion\Uninstall\{B24750DD-9A27-4894-8A97-D099CBA9B19C}_is1", LinkTrust.UninstallKey);
    }

    // ---- B: dial, retry, words ----

    private static Func<CancellationToken, Task<LinkDial>> Script(params LinkDial[] answers)
    {
        int i = 0;
        return _ => Task.FromResult(answers[Math.Min(i++, answers.Length - 1)]);
    }

    [Fact]
    public async Task Retry_OkAtOnce_OneDial()
    {
        int n = 0;
        var r = await LinkRetry.RunAsync(_ => { n++; return Task.FromResult(LinkDial.Ok); }, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(10), default);
        Assert.Equal(LinkDial.Ok, r);
        Assert.Equal(1, n);
    }

    [Fact]
    public async Task Retry_BusyThenOk_Connects()
    {
        var r = await LinkRetry.RunAsync(Script(LinkDial.Busy, LinkDial.Missing, LinkDial.Ok), TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(5), default);
        Assert.Equal(LinkDial.Ok, r);
    }

    [Fact]
    public async Task Retry_MissingAllTheWay_IsMissing_AfterTheBudget()
    {
        int n = 0;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var r = await LinkRetry.RunAsync(_ => { n++; return Task.FromResult(LinkDial.Missing); }, TimeSpan.FromMilliseconds(200), TimeSpan.FromMilliseconds(20), default);
        Assert.Equal(LinkDial.Missing, r);
        Assert.True(n > 2, $"dials {n}");
        Assert.True(sw.ElapsedMilliseconds >= 180, $"{sw.ElapsedMilliseconds} ms");
    }

    [Fact]
    public async Task Retry_TheLastAnswerCounts_BusyAtTheEnd_IsBusy()
    {
        var r = await LinkRetry.RunAsync(Script(LinkDial.Missing, LinkDial.Busy), TimeSpan.FromMilliseconds(80), TimeSpan.FromMilliseconds(10), default);
        Assert.Equal(LinkDial.Busy, r);
    }

    [Fact]
    public async Task Retry_Untrusted_StopsAtOnce()
    {
        int n = 0;
        var r = await LinkRetry.RunAsync(_ => { n++; return Task.FromResult(LinkDial.Untrusted); }, TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(10), default);
        Assert.Equal(LinkDial.Untrusted, r);
        Assert.Equal(1, n);
    }

    [Fact]
    public async Task Retry_ADialThatThrows_IsMissing_NeverAnException()
    {
        var r = await LinkRetry.RunAsync(_ => throw new IOException("x"), TimeSpan.FromMilliseconds(50), TimeSpan.FromMilliseconds(10), default);
        Assert.Equal(LinkDial.Missing, r);
    }

    [Fact]
    public void Words_TruthfulPerCause()
    {
        Assert.Equal("الباب مسكّر — افتحو من إعدادات سحر ← باب Claude", LinkWords.For(LinkDial.Missing));
        Assert.Equal("في اتصال تاني ماسك الباب، عم جرّب…", LinkWords.For(LinkDial.Busy));
        Assert.Contains("Sahar.Engine.exe", LinkWords.For(LinkDial.Untrusted));
        Assert.DoesNotContain("مسكّر", LinkWords.For(LinkDial.Untrusted));
        Assert.DoesNotContain("مسكّر", LinkWords.For(LinkDial.Busy));
        Assert.Equal("closed", LinkWords.Code(LinkDial.Missing));
        Assert.Equal("busy", LinkWords.Code(LinkDial.Busy));
        Assert.Equal("untrusted", LinkWords.Code(LinkDial.Untrusted));
    }

    // ---- B: the newest client wins ----

    private sealed class C(string n) { public override string ToString() => n; }

    [Fact]
    public void Clients_TheNewestWins_TheOldIsDropped()
    {
        var clients = new LinkClients<C>();
        C a = new("a"), b = new("b");
        Assert.Null(clients.Arrived(a));
        Assert.Same(a, clients.Served);
        Assert.Same(a, clients.Arrived(b));   // the engine drops a
        Assert.Same(b, clients.Served);
    }

    [Fact]
    public void Clients_TheDroppedOnesEnd_IsNotALeave()
    {
        var clients = new LinkClients<C>();
        C a = new("a"), b = new("b");
        clients.Arrived(a);
        clients.Arrived(b);
        Assert.False(clients.Left(a));        // no «طلع», no sign off: b is served
        Assert.Same(b, clients.Served);
        Assert.True(clients.Left(b));
        Assert.Null(clients.Served);
        Assert.False(clients.Left(b));        // once
    }

    [Fact]
    public void Clients_NeverTwoServed_AndCloseHandsBackTheServed()
    {
        var clients = new LinkClients<C>();
        var all = Enumerable.Range(0, 5).Select(i => new C(i.ToString())).ToList();
        C? prev = null;
        foreach (var c in all) { Assert.Same(prev, clients.Arrived(c)); prev = c; }
        Assert.Same(all[^1], clients.Served);
        Assert.Same(all[^1], clients.Clear());
        Assert.Null(clients.Served);
        Assert.Equal(TimeSpan.FromSeconds(2), LinkClients<C>.LeaveDebounce);
    }

    // ---- C: sahar_menu presses ----

    private static readonly IReadOnlySet<string> AllItems = MenuCatalog.Visible(null, _ => true);

    [Fact]
    public void Menu_Working_TimerOff_OffersTheLengths_NotCancel()
    {
        var w = LinkMenu.Working(new MenuState(false, false, false), AllItems, settingsAvailable: true);
        Assert.Contains("timer-5", w);
        Assert.Contains("timer-45", w);
        Assert.DoesNotContain("timer-cancel", w);
        Assert.DoesNotContain("timer", w);   // a drill head is not a command
        Assert.Contains("settings", w);
        Assert.Contains("hide", w);
    }

    [Fact]
    public void Menu_Working_TimerRunning_OnlyCancel()
    {
        var w = LinkMenu.Working(new MenuState(true, false, false), AllItems, settingsAvailable: false);
        Assert.Contains("timer-cancel", w);
        Assert.DoesNotContain("timer-5", w);
        Assert.DoesNotContain("settings", w);
    }

    [Fact]
    public void Menu_Working_HushOn_TheTileIsItsOwnCommand_QuranPlaying_Stop()
    {
        var w = LinkMenu.Working(new MenuState(false, true, true), AllItems, true);
        Assert.Contains("dnd", w);
        Assert.DoesNotContain("dnd-30", w);
        Assert.Contains("quran-stop", w);
        Assert.DoesNotContain("quran", w);
        Assert.Contains("music-toggle", w);
    }

    [Fact]
    public void Menu_Working_OnlyShownItems_AndNeverHisThings()
    {
        var w = LinkMenu.Working(new MenuState(false, false, false), MenuCatalog.Visible(["hide"], _ => true), false);
        Assert.Equal(["hide"], w);
        var all = LinkMenu.Working(new MenuState(false, false, false), AllItems, true);
        Assert.All(all, id => Assert.True(LinkMenu.IsAllowed(id), id));
        foreach (var never in new[] { "note", "clipboard", "chat", "send", "ask-yes", "timer-custom", "back" }) Assert.DoesNotContain(never, all);
    }

    [Fact]
    public void Menu_DrillHead_SaysItsOptions()
    {
        Assert.Equal(["timer-5", "timer-15", "timer-25", "timer-45"], LinkMenu.Options("timer", new MenuState(false, false, false)));
        Assert.Equal(["timer-cancel"], LinkMenu.Options("timer", new MenuState(true, false, false)));
        Assert.Null(LinkMenu.Options("hide", new MenuState(false, false, false)));
        Assert.Null(LinkMenu.Options("dnd", new MenuState(false, true, false)));   // hushed: the tile acts at once
    }

    // ---- D: sahar_windows ----

    [Fact]
    public void Windows_IsARead_Tool_AllowedAtSee()
    {
        Assert.Equal(LinkKind.Read, LinkCatalog.Find("sahar_windows")!.Kind);
        Assert.Equal(LinkVerdict.Ok, LinkGate.Check("sahar_windows", LinkLevel.See));
        Assert.Equal(LinkVerdict.Closed, LinkGate.Check("sahar_windows", LinkLevel.Off));
        Assert.Null(LinkArgs.Check("sahar_windows", default));
    }

    // ---- 0.22: sahar_heart ----

    [Fact]
    public void Heart_IsARead_Tool_AllowedAtSee_NoArgs()
    {
        Assert.Equal(LinkKind.Read, LinkCatalog.Find("sahar_heart")!.Kind);
        Assert.Equal(LinkVerdict.Ok, LinkGate.Check("sahar_heart", LinkLevel.See));
        Assert.Equal(LinkVerdict.Ok, LinkGate.Check("sahar_heart", LinkLevel.Try));
        Assert.Equal(LinkVerdict.Closed, LinkGate.Check("sahar_heart", LinkLevel.Off));
        Assert.Null(LinkArgs.Check("sahar_heart", default));
        Assert.Equal(LinkVerdict.Unknown, LinkGate.Check("sahar_heart_set", LinkLevel.Try));   // reading only: nothing changes her heart through the door
        Assert.Equal(LinkVerdict.Unknown, LinkGate.Check("Sahar_Heart", LinkLevel.See));
    }

    [Theory]
    [InlineData("engine", "Sahar", "Sahar.Engine", "overlay")]
    [InlineData("engine", "Sahar input", "Sahar.Engine", "input-body")]
    [InlineData("engine", "Sahar input bubble", "Sahar.Engine", "input-bubble")]
    [InlineData("engine", "Sahar input tag", "Sahar.Engine", "input-tag")]
    [InlineData("engine", "Sahar menu", "Sahar.Engine", "menu")]
    [InlineData("engine", "Sahar chat", "Sahar.Engine", "chat-field")]
    [InlineData("engine", "Sahar knock", "Sahar.Engine", "knock")]
    [InlineData("engine", "Sahar spare", "Sahar.Engine", "overlay-spare")]
    [InlineData("engine", "Something", "Odd Class!", "engine:OddClass")]
    [InlineData("settings", "سحورة", "SaharSurface", "surface")]
    [InlineData("settings", "x", "SaharSettingsWindow", "settings")]
    [InlineData("settings", "x", "Chrome_WidgetWin_1", "settings:Chrome_WidgetWin_1")]
    [InlineData("webview", "C:\\Users\\سامر\\file.txt", "Chrome_WidgetWin_0", "webview2:Chrome_WidgetWin_0")]
    public void Windows_Role_FromHerTitlesOnly_NeverAnotherTitle(string proc, string title, string cls, string role) =>
        Assert.Equal(role, LinkWindows.Role(proc, title, cls));

    [Fact]
    public void Windows_TakesMouse_NotTransparent_Visible_AlphaAboveZero()
    {
        LinkWindow W(bool visible, byte alpha, uint ex, int w = 10) => new("x", 0, 0, w, 10, visible, alpha, ex);
        Assert.True(LinkWindows.TakesMouse(W(true, 1, LinkWindows.Layered | LinkWindows.Topmost)));
        Assert.False(LinkWindows.TakesMouse(W(true, 255, LinkWindows.Layered | LinkWindows.Transparent)));
        Assert.False(LinkWindows.TakesMouse(W(false, 255, 0)));
        Assert.False(LinkWindows.TakesMouse(W(true, 0, LinkWindows.Layered)));
        Assert.False(LinkWindows.TakesMouse(W(true, 255, 0, w: 0)));
    }

    [Fact]
    public void Windows_Line_And_Text()
    {
        var a = new LinkWindow("input-body", -5, 10, 120, 200, true, 1, LinkWindows.Layered | LinkWindows.Topmost | LinkWindows.NoActivate);
        var b = new LinkWindow("overlay", 0, 0, 300, 300, true, 255, LinkWindows.Layered | LinkWindows.Transparent | LinkWindows.Topmost | LinkWindows.NoActivate);
        Assert.Equal("input-body rect=-5,10,120x200 visible=true alpha=1 flags=LAYERED|TOPMOST|NOACTIVATE mouse=true", LinkWindows.Line(a));
        Assert.Equal("overlay rect=0,0,300x300 visible=true alpha=255 flags=TRANSPARENT|LAYERED|TOPMOST|NOACTIVATE mouse=false", LinkWindows.Line(b));
        var text = LinkWindows.Text([b, a]);
        Assert.StartsWith("windows: 2 (take the mouse: 1)\n", text);
        Assert.Contains("input-body", text.Split('\n')[1]);   // the ones that take the mouse first
    }

    /// <summary>Bug 1: a visible surface whose hit area is bigger than its card (the transparent shadow margin takes clicks)
    /// is flagged; once its region is the card it is not.</summary>
    [Fact]
    public void Bug1_SurfaceOverhang_Flagged()
    {
        LinkWindow S(int w, int h, string role = "surface", bool visible = true) => new(role, 0, 0, w, h, visible, 255, 0);
        Assert.True(LinkWindows.SurfaceOverhang(S(448, 352), 400, 300));    // 48 x 52 larger than the card
        Assert.False(LinkWindows.SurfaceOverhang(S(400, 300), 400, 300));   // region = card
        Assert.False(LinkWindows.SurfaceOverhang(S(448, 352, visible: false), 400, 300));
        Assert.False(LinkWindows.SurfaceOverhang(S(448, 352, role: "overlay"), 400, 300));
        // the shared margin rule: 24/20/24/32 DIP, scaled by the window's DPI
        Assert.Equal((24, 20, 424, 320), Sahar.Core.Surfaces.SurfaceShadow.Card(448, 352, 1f));
        Assert.Equal((36, 30, 636, 960), Sahar.Core.Surfaces.SurfaceShadow.Card(672, 1008, 1.5f));
    }

    /// <summary>Final review 1: the hit region is the card plus the bubble's tail (10 DIP below, centred) and the panel's
    /// clasp (7 DIP + 3 DIP ring beside it); the rest of the margin stays click-through, and the overhang rule agrees.</summary>
    [Fact]
    public void Final1_Region_KeepsTheTailAndTheClasp()
    {
        const int W = 448, H = 352;   // card 24,20 .. 424,320 at 1x
        bool Hit(int x, int y, float dpi = 1f, int w = W, int h = H, int side = 0, float claspY = 0, bool tail = true) =>
            Sahar.Core.Surfaces.SurfaceShadow.Parts(w, h, dpi, tail, side, claspY).Any(r => x >= r.L && x < r.R && y >= r.T && y < r.B);
        Assert.True(Hit(224, 320 + 9));    // the tail's tip
        Assert.False(Hit(224, 320 + 9, tail: false));   // no bubble, no tail: the bottom margin is click-through (CI reach, 0.33.0)
        Assert.True(Hit(224, 100));        // the card
        Assert.False(Hit(24 - 9, 100));    // no clasp: the side margin is click-through (CI reach, 0.33.0)
        Assert.False(Hit(424 + 9, 100));
        Assert.True(Hit(24 - 9, 100, side: -1, claspY: 80));    // the clasp on the left, at its height (card y 80 = window y 100)
        Assert.False(Hit(24 - 9, 100 + 12, side: -1, claspY: 80));   // ... and only there
        Assert.False(Hit(424 + 9, 100, side: -1, claspY: 80));  // ... not on the other side
        Assert.True(Hit(424 + 9, 100, side: 1, claspY: 80));    // the clasp on the right
        Assert.True(Hit(636 + 14, 30 + 120 + 14, 1.5f, 672, 528, side: 1, claspY: 80));   // 1.5x: ring edge at 15 px
        Assert.False(Hit(224, 320 + 12));  // below the tail
        Assert.False(Hit(60, 320 + 5));    // the margin beside the tail
        Assert.False(Hit(24 - 11, 100, side: -1, claspY: 80));   // beyond the clasp
        Assert.False(Hit(5, 5));           // the corner
        Assert.True(Hit(336, 480 + 14, 1.5f, 672, 528));  // 1.5x: tail tip at card bottom + 15 px
        var b = Sahar.Core.Surfaces.SurfaceShadow.Bounds(W, H, 1f);
        Assert.Equal((14, 20, 434, 331), b);
        Assert.False(LinkWindows.SurfaceOverhang(new LinkWindow("surface", 0, 0, 420, 311, true, 255, 0), 420, 311));
    }

    /// <summary>0.23 bug 13 (diagnose with the owner): sahar_windows says where the pointer is, whose window is under it
    /// and in front (hers by role, «other» for anyone else), each of her windows' z-order place and whether it is under
    /// the pointer — so a blocked click on his laptop shows which window of hers (if any) took it.</summary>
    [Fact]
    public void Bug13_Windows_GiveTheDiagnosisData()
    {
        var input = new LinkWindow("input-body", 100, 100, 80, 80, true, 1, LinkWindows.Layered | LinkWindows.Topmost | LinkWindows.NoActivate, Z: 3, UnderCursor: true);
        var overlay = new LinkWindow("overlay", 0, 0, 300, 300, true, 255, LinkWindows.Layered | LinkWindows.Transparent | LinkWindows.Topmost, Z: 4, UnderCursor: true);
        var text = LinkWindows.Text([overlay, input], new LinkProbe(120, 130, "input-body", "other", 0, 57));
        Assert.Contains("cursor=120,130 under=input-body foreground=other others-above-her=0 top-level=57", text);
        Assert.Contains("hers-under-cursor=input-body", text);   // the transparent overlay never takes the click
        Assert.Contains("input-body rect=100,100,80x80 visible=true alpha=1 flags=LAYERED|TOPMOST|NOACTIVATE mouse=true z=3 cursor=inside", text);
        Assert.DoesNotContain("hers-under-cursor=overlay", text);
    }
}
