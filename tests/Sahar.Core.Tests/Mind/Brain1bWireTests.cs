using Sahar.Core.Chat;

namespace Sahar.Core.Tests.Mind;

/// <summary>1ب: she never goes silent on an error, and wiring in the programs that have no unit tests of their own, read from their source.</summary>
public sealed class Brain1bWireTests
{
    private static string Src(params string[] path) =>
        File.ReadAllText(Path.Combine([Sahar.Core.Tests.Review.AuditFixTests.RootFolder(), "src", .. path])).ReplaceLineEndings("\n");
    private static string Part(string text, string from, string to)
    {
        int a = text.IndexOf(from, StringComparison.Ordinal);
        Assert.True(a >= 0, from);
        int b = text.IndexOf(to, a, StringComparison.Ordinal);
        Assert.True(b > a, to);
        return text[a..b];
    }

    [Theory]
    [InlineData("bad-output")]
    [InlineData("gone")]
    [InlineData("thinking")]
    [InlineData("something-new")]
    [InlineData(null)]
    public void AnyError_HasALine(string? code) => Assert.Equal(ChatReply.WentWrong, ChatReply.ForError(code));

    [Theory]
    [InlineData("cancelled")]   // he stopped it himself
    [InlineData("timeout")]     // its own line follows
    public void HisStop_AndATimeout_SayNothingHere(string code) => Assert.Null(ChatReply.ForError(code));

    [Theory]
    [InlineData("model-missing")]
    [InlineData("busy")]
    [InlineData("too-big")]
    [InlineData("big-failed")]
    public void AKnownError_KeepsItsOwnLine(string code)
    {
        Assert.NotNull(ChatReply.KnownError(code));
        Assert.Equal(ChatReply.KnownError(code), ChatReply.ForError(code));
        Assert.Null(ChatReply.KnownError("bad-output"));   // «باب Claude» still gets the code
    }

    /// <summary>The engine waits for a line after «timeout»: the Mind's own 3 minute net sends it too.</summary>
    [Fact]
    public void TheMindsOwnNet_SendsTheTimeoutLine() =>
        Assert.Matches("if \\(code == \"timeout\"\\) Send\\(new MindMsg \\{ T = \"say\", Id = id, Text = [\\w.]*ToolTemplates\\.Timeout, Final = true \\}\\)", Src("Sahar.Mind", "MindHost.cs"));

    /// <summary>The runner ends quietly when its turn is cut; the host must still see the cut, or no line comes and he waits for ever.</summary>
    [Fact]
    public void ATurnCutInsideTheRunner_StillReachesTheNet()
    {
        var turn = Part(Src("Sahar.Mind", "MindHost.cs"), "private void StartTurn(MindMsg turn)", "private bool TurnBusy");
        Assert.Matches("await tr\\.RunAsync\\([^\n]*\n\\s*Cut\\(\\);", turn);
        Assert.Matches("\\.AnswerFromAsync\\([^\n]*\n\\s*Cut\\(\\);", turn);
        Assert.Contains("+ Primer.Longest", turn);
    }

    /// <summary>He picks another model while one is examined: the exam ends on its own model or saves nothing.</summary>
    [Fact]
    public void AnotherModelDuringTheExam_NeverGetsItsMarks()
    {
        var mind = Src("Sahar.Mind", "MindHost.cs");
        Assert.Contains("if (_registry.Use(id)) Switched();", mind);
        Assert.Contains("TurnsIdle(except) && Volatile.Read(ref _benching) == 0", mind);
        var bench = Part(mind, "private async Task Bench(bool quick)", "private int _benching;");
        Assert.Matches("ready = await _runtime\\.WarmAsync[^\n]*\n\\s*if \\(_runtime is RuntimeHost \\{ Serving: var on \\} && on\\?\\.ModelId != id\\) throw", bench);
        Assert.Contains("SwitchIfFree();", bench);
    }

    /// <summary>The small one standing in while the RAM was full: a local search waits for the big one, it does not fail till tomorrow.</summary>
    [Fact]
    public void AStandIn_MakesResearchWait() =>
        Assert.Contains("if (HerBrainIsBig && _runtime is RuntimeHost { Loaded: true, SteppedIn: true }) return (true, false);", Src("Sahar.Mind", "Hermes", "ResearchHost.cs"));

    /// <summary>Her eyes sit in for a brain that has none: a local search waits too, an exam and the idle rest leave them alone, his
    /// turns pass the door before they look for a brain, and typing never loads his brain under the look.</summary>
    [Fact]
    public void HerEyesSittingIn_AreLeftAlone()
    {
        Assert.Contains("if (HerBrainIsBig && _runtime is RuntimeHost { StandingIn: true }) return (true, false);", Src("Sahar.Mind", "Hermes", "ResearchHost.cs"));
        var mind = Src("Sahar.Mind", "MindHost.cs");
        Assert.Contains("if (!TurnsIdle() || _swap.Active ||", Part(mind, "private async Task Bench(bool quick)", "private int _benching;"));
        Assert.Contains("|| _swap.Active) continue;", Part(mind, "private async Task IdleLoop()", "private async Task WatchParent"));
        Assert.Contains("&& !_swap.Active && Interlocked.Exchange(ref _switchAfterTurn", mind);
        var turn = Part(mind, "private void StartTurn(MindMsg turn)", "private bool TurnBusy");
        Assert.True(turn.IndexOf("await _swap.PassAsync(ct);", StringComparison.Ordinal) is var at and > 0 && at < turn.IndexOf("_find.RunAsync(", StringComparison.Ordinal));
        Assert.Contains("await _swap.PassAsync(ct);", Part(mind, "private void StartLife(MindMsg req)", "private const int LocalLineMax"));
        // her «opening» line goes to the chat window only: elsewhere the engine takes a «say» for her last line
        Assert.Contains("if (id == _windowTurn) Send(new MindMsg { T = \"say\"", Part(mind, "private Task<string?> OpenEyesAsync(", "private static SaharSettings Settings()"));
        Assert.StartsWith("private async Task Warm()\n    {\n        _swap.Asleep = false;   // he is back\n        if (_swap.Active) return;", Part(mind, "private async Task Warm()", "private async Task ReadPrefixAsync"));
    }

    /// <summary>The one that sits in is loaded with eyes and never swapped for another; what ran before it is gone first.</summary>
    [Fact]
    public void WhoSitsIn_LoadsAloneAndSees()
    {
        var rt = Src("Sahar.Mind", "RuntimeHost.cs");
        var sit = Part(rt, "public async Task SitAsync(string? modelId)", "private async Task<RuntimeReady> LoadCoreAsync");
        Assert.True(sit.IndexOf("old.Cancel();", StringComparison.Ordinal) < sit.IndexOf("await loading", StringComparison.Ordinal)
            && sit.IndexOf("await loading", StringComparison.Ordinal) < sit.IndexOf("Kill();", StringComparison.Ordinal));
        Assert.Matches("if \\(sits is not null\\) SteppedIn = sits != registry\\.Active\\?\\.Id;[^\n]*\n\\s*else if \\(Model is null && !Exact\\)", rt);
        var eyes = Src("Sahar.Mind", "Eyes", "EyesHost.cs");
        Assert.Contains("runtime is RuntimeHost { StandingIn: true }) && !testMode && Ready(ProjectorPath", eyes);
        // the picture first, then the change of brains
        var look = Part(eyes, "private async Task LookAsync(MindMsg m, ", "public const string Asker");
        Assert.True(look.IndexOf("WindowShot.Take(", StringComparison.Ordinal) is var shot and > 0 && shot < look.IndexOf("_one.WaitAsync(", StringComparison.Ordinal)
            && look.IndexOf("_one.WaitAsync(", StringComparison.Ordinal) < look.IndexOf("await OpenAsync(Asker", StringComparison.Ordinal));
    }

    [Fact]
    public void ADigThatFails_HasALineToo()
    {
        Assert.Contains("if (dug is { } lost && ChatReply.ForError(m.Error) is { } digLine)", Src("Sahar.Engine", "Mind", "MindEngine.Chat.cs"));
        Assert.Contains("if (_dig is { } dig) Raise(new MindMsg { T = \"error\", Id = dig.Id, Error = \"gone\" });", Src("Sahar.Engine", "Mind", "MindEngine.Reach.cs"));
    }

    /// <summary>Her brain fell: her ear, her voice, a glance and a look end with the chat turn, not only the chat turn.</summary>
    [Fact]
    public void WhenHerBrainFalls_NothingStaysHanging()
    {
        var gone = Part(Src("Sahar.Engine", "Mind", "MindEngine.Reach.cs"), "private void TurnsGone()", "private void OutsideSay");
        Assert.Contains("T = \"ear-state\", Phase = EarPhase.Off", gone);
        Assert.Contains("T = \"speaking\", Phase = \"off\"", gone);
        Assert.Contains("foreach (var look in new[] { _glanceId, _deepId })", gone);
        // his voice turn ends without a spoken line: speaking would start her brain again at once, in a loop if it falls each time
        Assert.True(gone.IndexOf("_voiceTurn = null", StringComparison.Ordinal) < gone.IndexOf("T = \"error\"", StringComparison.Ordinal));
    }

    [Fact]
    public void OneBadMessage_NeverEndsHerBrain()
    {
        var run = Part(Src("Sahar.Mind", "MindHost.cs"), "public async Task<int> RunAsync(int parentPid)", "private void Dispatch(MindMsg m)");
        Assert.Matches("try \\{ Dispatch\\(msg\\); \\}\\s*catch \\(Exception e\\)", run);
        Assert.Contains("if (msg.T == \"turn\") Send(new MindMsg { T = \"error\", Id = msg.Id", run);
    }

    [Fact]
    public void ACancelledDownload_EndsBeforeItsFileGoes()
    {
        var cancel = Part(Src("Sahar.Mind", "MindHost.cs"), "case \"cancel\":\n", "break;");
        Assert.True(cancel.IndexOf("await _download.StopAsync()", StringComparison.Ordinal) < cancel.IndexOf("Downloader.Discard(file)", StringComparison.Ordinal));
        Assert.DoesNotContain("_download = null", Src("Sahar.Mind", "MindHost.cs"));
    }

    [Fact]
    public void TheExam_IsHerRealTurn_OnTheModelHeAskedAbout()
    {
        var bench = Part(Src("Sahar.Mind", "MindHost.cs"), "private async Task Bench(bool quick)", "private int _benching;");
        Assert.Contains("Runner.Exam(_hello)", bench);
        Assert.Contains("n : null, system, tools);", bench);
        Assert.True(bench.IndexOf("exact.Exact = true", StringComparison.Ordinal) < bench.IndexOf("UnloadAsync()", StringComparison.Ordinal));
        Assert.Matches("finally \\{ if \\(_runtime is RuntimeHost exact\\) exact\\.Exact = false;", bench);
    }

    /// <summary>A small model stands in for one load only: his choice in the registry is never written there, the research-only runtime
    /// never swaps, and a failure to look at the RAM never keeps her from loading.</summary>
    [Fact]
    public void AFullRam_ChangesThisLoadOnly()
    {
        var step = Part(Src("Sahar.Mind", "RuntimeHost.cs"), "SteppedIn = false;", "// 0.18: bigger than the GPU");
        Assert.Contains("if (Model is null && !Exact)", step);
        Assert.Contains("Tiers.ForNow(model, registry.List()", step);
        Assert.DoesNotContain("registry.Use", step);
        Assert.Contains("FreeRamMB()", Src("Sahar.Mind", "RuntimeHost.cs"));
        Assert.Contains("return (true, Tiers.FitsNow(", Src("Sahar.Mind", "Hermes", "ResearchHost.cs"));
    }

    /// <summary>Her instructions are read when he starts typing, and before his question on a cold brain.</summary>
    [Fact]
    public void HerInstructions_AreReadAheadOfHisQuestion()
    {
        var mind = Src("Sahar.Mind", "MindHost.cs");
        Assert.Contains("_primer.ReadyAsync(", Part(mind, "private async Task Warm()", "private async Task ReadPrefixAsync"));
        var turn = Part(mind, "private void StartTurn(MindMsg turn)", "private bool TurnBusy");
        Assert.True(turn.IndexOf("_primer.ReadyAsync(Runner.Prefix(turn, Hello, lib.Any), ct)", StringComparison.Ordinal) is var at and > 0
            && at < turn.IndexOf("await tr.RunAsync(", StringComparison.Ordinal));
        Assert.Contains("if (!direct && Primer.First(source) && ", turn);   // 28/12: a line of her own too
    }

    [Fact]
    public void TheLargerEar_Rests_NeverUnderHisWords()
    {
        var ear = Src("Sahar.Mind", "Voice", "Whisper.cs");
        Assert.Contains("if (big) _rest = new Timer(", ear);
        Assert.Contains("Volatile.Read(ref _hearing) > 0", Part(ear, "private void Rest()", "finally"));
        Assert.Contains("Interlocked.Decrement(ref _hearing)", Part(ear, "public async Task<string?> TranscribeAsync", "internal static Multi"));
    }
}
