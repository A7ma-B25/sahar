namespace Sahar.Core.Tests.Review;

/// <summary>Audit 2026-12-12: fixes in projects this suite cannot reference (the Mind process, the engine) are pinned by their
/// source, as SmartRouteTests does. Each fact names the failure it keeps away.</summary>
public class AuditFixTests
{
    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Sahar.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("repo root (Sahar.slnx) not found");
    }

    internal static string RootFolder() => Root();
    private static string Src(params string[] parts) => File.ReadAllText(Path.Combine([Root(), "src", .. parts]));

    /// <summary>A body from <paramref name="start"/> to the next blank-line-separated member (enough to pin one method).</summary>
    private static string Body(string text, string start)
    {
        text = text.Replace("\r\n", "\n");   // a working copy may be CRLF
        int i = text.IndexOf(start, StringComparison.Ordinal);
        Assert.True(i >= 0, $"not found: {start}");
        int end = text.IndexOf("\n    }\n", i, StringComparison.Ordinal);
        return text[i..(end < 0 ? text.Length : end)];
    }

    [Fact]
    public void Watch_APageOfShortLinesIsOpened_NotFailed()
    {
        var look = Src("Sahar.Mind", "Learn", "StudyHost.cs");
        Assert.Contains("Ok = marks is not null", look);   // empty marks: the page opened, nothing long on it
        Assert.DoesNotContain("Ok = marks is { Length: > 0 }", look);
    }

    [Fact]
    public void Browser_AStoppedJobHidesItsWindowWhenItEnds()
    {
        // Stop() hides only once no job runs, but the cancelled job ends later: the job's own end must hide it.
        var host = Src("Sahar.Settings", "Browser", "BrowserHost.cs");
        Assert.Contains("Hide(reply.Code == FindCode.Stopped ? TimeSpan.Zero : HideAfter);", host);
    }

    [Fact]
    public void Browser_IdleQuitNeverThrowsOutOfItsAsyncVoid()
    {
        var quit = Body(Src("Sahar.Engine", "Browser", "BrowserClient.cs"), "private async void QuitWhenIdle()");
        Assert.Contains("catch (Exception e)", quit);   // a process that went meanwhile (WaitForExit) must not end her
    }

    [Theory]
    [InlineData("Sahar.Engine", "Mind", "MindEngine.Chat.cs")]
    [InlineData("Sahar.Engine", "Mind", "MindEngine.Team.cs")]
    [InlineData("Sahar.Engine", "Host", "OverlayStage.cs")]
    [InlineData("Sahar.Engine", "Host", "QuitRunning.cs")]
    public void NoSilentCatch_InTheAuditedFiles(params string[] file)
    {
        // A failure there says its type in the log (never a text, a path or a name): a silent one cannot be found later.
        Assert.DoesNotMatch(@"catch \(Exception\) \{ \}\s*(\r?\n\s*(return|finally|\}))", Src(file));
    }

    [Fact]
    public void SettingsLauncher_LetsGoOfEveryProcessHandle()
    {
        var open = Src("Sahar.Engine", "Host", "SettingsLauncher.cs");
        Assert.Contains("finally { p.Dispose(); }", open);   // after its exit is read
        Assert.Contains("else p.Dispose();", open);          // nobody waits for its exit
    }

    [Fact]
    public void MindHost_AReplyWaitLeavesNothingBehind()
    {
        var wait = Body(Src("Sahar.Mind", "MindHost.cs"), "public async Task<MindMsg> ReplyAsync(");
        Assert.Contains("using (ct.Register(", wait);          // the cancel hook goes with the wait
        Assert.Contains("_replies.TryRemove(key, out _)", wait);   // so does the waiting slot
    }

    [Fact]
    public void Whisper_ReadyOnlyOnceItAnswers_ACancelledStartKillsIt()
    {
        var ear = Src("Sahar.Mind", "Voice", "Whisper.cs");
        var ensure = Body(ear, "private async Task<bool> EnsureAsync(");
        Assert.DoesNotContain("if (_server is { HasExited: false }) return true;", ensure);   // started is not ready
        Assert.Contains("if (_up is { HasExited: false }) return true;", ensure);
        Assert.Contains("_up = p;", ensure);
        Assert.Contains("catch (OperationCanceledException)", ensure);   // a start he cancelled never runs on alone
    }

    [Fact]
    public void Research_AReachThatThrowsStillSaysFailed()
    {
        var reach = Body(Src("Sahar.Mind", "Hermes", "ResearchHost.cs"), "public void ReachOut(string text)");
        Assert.Contains("code = \"failed\";", reach);   // the page left at «sending» forever otherwise
    }

    [Theory]
    [InlineData("private async Task MemoryExamAsync(", "MemTold(\"failed\")")]
    [InlineData("private async Task SecurityExamAsync(", "SecTold(\"failed\")")]
    public void Exams_AlwaysEndWithAnOutcome(string start, string told)
    {
        // Cancelled (her brain quit for a move) or any other throw: he hears it ended, never waits on nothing.
        Assert.Contains(told, Body(Src("Sahar.Mind", "Hermes", "ResearchHost.cs"), start));
    }

    [Fact]
    public void BigWatch_AFileThatLandsDuringACheckIsCheckedNext_AndTheWatchCloses()
    {
        var watch = Src("Sahar.Mind", "BigWatch.cs");
        Assert.Contains("Volatile.Write(ref _again, 1)", watch);   // busy: remembered, not dropped
        Assert.Contains("Interlocked.Exchange(ref _again, 0) == 1", watch);
        Assert.Contains("_big?.Dispose();", Src("Sahar.Mind", "MindHost.cs"));   // its watchers and timer go with her brain
    }

    [Fact]
    public void KillWithMe_MakesOneJobOnly_EvenFromTwoThreads()
    {
        var kill = Body(Src("Sahar.Mind", "Native.cs"), "public static void KillWithMe(nint process)");
        Assert.Contains("lock (JobGate)", kill);   // two starts at once made two jobs, one of them lost
    }

    [Fact]
    public void Mind_HerWordsForHimAreSetAtHello_NotByAFind()
    {
        // Set by a find thread only, every other line of the Mind used the last find's gender (or none before the first).
        Assert.DoesNotContain("Address.You =", Src("Sahar.Mind", "Find", "FindHost.cs"));
        Assert.Contains("Address.You = m.Address?.Gender", Body(Src("Sahar.Mind", "MindHost.cs"), "private void Dispatch(MindMsg m)"));
    }

    [Theory]
    [InlineData("Sahar.Core", "Mind", "Approvals", "ApprovalBook.cs")]
    [InlineData("Sahar.Engine", "Mind", "MindEngine.Approvals.cs")]
    [InlineData("Sahar.Settings", "Surfaces", "SurfaceHost.cs")]
    public void AParsedDocumentIsDisposed(params string[] file)
    {
        // JsonDocument.Parse(...).RootElement keeps a pooled buffer that is never given back.
        Assert.DoesNotMatch(@"JsonDocument\.Parse\([^;]*\)\.RootElement", Src(file));
    }

    [Fact]
    public void Dance_HisAskedDanceIsNotEndedForNoMusic()
    {
        // «ارقصي» with no music ended after a second: only her own dance (to his music) waits on the music.
        var life = Src("Sahar.Engine", "Life", "LifeDirector.cs");
        Assert.Contains("_ownDance && (!_media.MusicPlaying || _media.VideoPlaying)", life);
        Assert.Contains("_ownDance = action == LifeAction.Dance;", life);
    }

    [Fact]
    public void Timer_EndingUnderHisFullscreen_Knocks()
    {
        var app = Src("Sahar.Engine", "App.cs");
        Assert.Contains("k == EventKind.TimerDone && director.Where == FullscreenWhere.Hers", app);
    }

    [Fact]
    public void Runtime_AWaitersCancel_StopsItsWait_NotTheLoad()
    {
        // 0.41.4 laptop trial: his chat cancelled her own turn mid-load and the half-done load (10 s) was thrown away.
        var rt = Src("Sahar.Mind", "RuntimeHost.cs");
        var warm = Body(rt, "public Task<RuntimeReady> WarmAsync(CancellationToken ct)");
        Assert.Contains("_loading ??= Task.Run(LoadAsync)", warm);
        Assert.Contains(".WaitAsync(ct)", warm);
        // Only the runtime's own cut ends a load (her eyes sit in): never a waiter's cancel.
        Assert.Contains("lock (_loadingGate) cut = _cut.Token;", Body(rt, "private async Task<RuntimeReady> LoadAsync()"));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(rt, @"old\.Cancel\(\)"));
    }

    [Fact]
    public void ChatWindow_HisTyping_WarmsHerLocalBrain()
    {
        // 0.41.4: the window's first keystroke loads her local model while he types (only when the chat would go local).
        Assert.Contains("kind: 'typed'", Src("Sahar.Settings", "web", "surfaces", "chat.js"));
        Assert.Contains("case \"typed\": Typed?.Invoke(); break;", Src("Sahar.Engine", "Surfaces", "ChatHub.cs"));
        var chat = Src("Sahar.Engine", "Mind", "MindEngine.Chat.cs");
        Assert.Contains("chatHub.Typed = () => Safe(() => { if (Ready() && ChatGoesLocal()) WarmUp(); });", chat);
    }

    [Fact]
    public void Hello_AlwaysCarriesHerTools_AChatOnlyModelIsMarked()
    {
        var body = Body(Src("Sahar.Engine", "Mind", "MindEngine.Chat.cs"), "public MindMsg Hello(bool toolCalls = true)");
        Assert.Contains("Tools = _registry.Announced,", body);
        Assert.Contains("LocalTalkOnly = toolCalls ? null : true,", body);
    }

    [Fact]
    public void Bench_IsOneAtATime_AndNeverUnderATurn()
    {
        var bench = Body(Src("Sahar.Mind", "MindHost.cs").Replace("\r\n", "\n"), "private async Task Bench(bool quick)");
        Assert.Contains("Interlocked.CompareExchange(ref _benching, 1, 0)", bench);
        Assert.Contains("!TurnsIdle()", bench);
        Assert.Contains("Volatile.Write(ref _benching, 0)", bench);
    }

    [Fact]
    public void Runtime_UnloadWaitsForTheLoad_AndACancelledLoadKillsTheServer()
    {
        var host = Src("Sahar.Mind", "RuntimeHost.cs").Replace("\r\n", "\n");
        var unload = Body(host, "public async Task UnloadAsync()");
        Assert.Contains("await _gate.WaitAsync()", unload);
        Assert.Contains("catch (OperationCanceledException) { Kill(); throw; }", host);
    }
}
