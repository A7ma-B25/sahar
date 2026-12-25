using Sahar.Core.Mind;
using Sahar.Core.Mind.Eyes;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Settings;
using static Sahar.Core.Tests.Mind.Turn.TurnRunnerTests;

namespace Sahar.Core.Tests.Mind.Eyes;

/// <summary>His brain has no eyes (Qwen): Gemma sits in for a look he asked for and his brain comes back by itself. A fake runtime
/// stands for llama-server: it counts what is loaded, so two at once would show.</summary>
public sealed class EyeSwapTests
{
    private const string Qwen = "qwen", Gemma = "gemma", Look = "look";
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private sealed class Desk
    {
        public readonly Lock Gate = new();
        public string? Loaded = Qwen, Sits;
        public readonly List<string> Did = [];
        public readonly HashSet<string> Working = [];   // a look, his turns, a search…
        public string Why = "busy-turn";
        public TaskCompletionSource? HoldMove;          // the old brain takes its time to go
        public readonly TaskCompletionSource Home = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly EyeSwap Swap;

        public Desk() => Swap = new EyeSwap(Held, SitAsync, BackAsync, CancellationToken.None) { Every = TimeSpan.FromMilliseconds(10) };

        private string? Held(string? asker) { lock (Gate) return Working.Any(w => w != asker) ? Why : null; }

        private async Task SitAsync(string? model)
        {
            if (HoldMove is { } hold) await hold.Task;
            lock (Gate) { Loaded = null; Sits = model; Did.Add("sit " + (model ?? "his")); }
        }

        /// <summary>Whoever warms gets the one who sits (a line of his in the middle too).</summary>
        public string Warm() { lock (Gate) { Loaded ??= Sits ?? Qwen; return Loaded; } }

        private Task BackAsync(bool load) { if (load) Warm(); Home.TrySetResult(); return Task.CompletedTask; }

        public void Begin(string who) { lock (Gate) Working.Add(who); }
        public void End(string who) { lock (Gate) Working.Remove(who); }
        public string[] Log() { lock (Gate) return [.. Did]; }
    }

    [Fact]
    public async Task ALook_GemmaSitsIn_ThenHisBrainComesBackByItself()
    {
        var d = new Desk();
        d.Begin(Look);
        Assert.Null(await d.Swap.OpenAsync(Gemma, Look, Ct));
        Assert.True(d.Swap.Active);
        Assert.Equal(Gemma, d.Warm());
        await Task.Delay(100, Ct);
        Assert.Equal(["sit gemma"], d.Log());   // never pulled from under the look
        d.End(Look);
        await d.Home.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        Assert.Equal(["sit gemma", "sit his"], d.Log());
        Assert.False(d.Swap.Active);
        Assert.Equal(Qwen, d.Loaded);
    }

    [Theory]
    [InlineData("busy-research")]
    [InlineData("busy-exam")]
    [InlineData("busy-turn")]
    [InlineData("busy-learn")]
    [InlineData("busy-diary")]
    public async Task UnderOtherWork_NothingIsUnloaded_AndSheSaysWhy(string why)
    {
        var d = new Desk { Why = why };
        d.Begin(Look);
        d.Begin("work");
        Assert.Equal(why, await d.Swap.OpenAsync(Gemma, Look, Ct));
        Assert.False(d.Swap.Active);
        Assert.Empty(d.Log());
        Assert.Equal(Qwen, d.Loaded);
        var line = EyesWords.Failed(why);
        Assert.NotEqual(EyesWords.Failed("anything else"), line);   // its own words
        Assert.NotEqual(EyesWords.NoEyes, line);
        Assert.InRange(line.Length, 20, 130);
    }

    /// <summary>He writes while the brains change places: his line waits that moment, is answered by the one who sits, and his
    /// brain comes back only after it.</summary>
    [Fact]
    public async Task HisLineInTheMiddle_IsNeverLost_AndNothingIsPulledFromUnderIt()
    {
        var hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var d = new Desk { HoldMove = hold };
        d.Begin(Look);
        var open = d.Swap.OpenAsync(Gemma, Look, Ct);
        d.Begin("c7");
        var pass = d.Swap.PassAsync(Ct);
        await Task.Delay(50, Ct);
        Assert.False(pass.IsCompleted);   // not while the old one is going: she would be gone under his line
        d.HoldMove = null;
        hold.SetResult();
        Assert.Null(await open);
        await pass.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        Assert.Equal(Gemma, d.Warm());
        d.End(Look);
        await Task.Delay(100, Ct);
        Assert.Equal(["sit gemma"], d.Log());   // his line still runs
        d.End("c7");
        await d.Home.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        Assert.Equal(Qwen, d.Loaded);
    }

    /// <summary>His line came just before the look: the look gives up, his line keeps its brain.</summary>
    [Fact]
    public async Task HisLineFirst_TheLookGivesUp()
    {
        var d = new Desk();
        d.Begin("c7");
        d.Begin(Look);
        Assert.Equal("busy-turn", await d.Swap.OpenAsync(Gemma, Look, Ct));
        await d.Swap.PassAsync(Ct);
        Assert.Equal(Qwen, d.Warm());
    }

    /// <summary>Esc, or Gemma did not load: the look simply ends, and his brain comes back.</summary>
    [Fact]
    public async Task ACancelledOrFailedLook_BringsHisBrainBack()
    {
        var d = new Desk();
        d.Begin(Look);
        Assert.Null(await d.Swap.OpenAsync(Gemma, Look, Ct));
        d.End(Look);   // it never got a model
        await d.Home.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        Assert.Equal(Qwen, d.Loaded);
    }

    [Fact]
    public async Task ASecondLook_JoinsTheOneWhoSits()
    {
        var d = new Desk();
        d.Begin(Look);
        Assert.Null(await d.Swap.OpenAsync(Gemma, Look, Ct));
        d.Warm();
        d.Begin("c8");   // his line asks for a look with a tool of hers, while the first one still looks
        Assert.Null(await d.Swap.OpenAsync(Gemma, "c8", Ct));
        Assert.Equal(["sit gemma"], d.Log());
        Assert.Equal(Gemma, d.Loaded);
    }

    /// <summary>A look from inside his turn (the tool): that turn is the one asking, so it does not stop itself.</summary>
    [Fact]
    public async Task ATurnThatAsks_IsNotItsOwnObstacle()
    {
        var d = new Desk();
        d.Begin("c9");
        Assert.Null(await d.Swap.OpenAsync(Gemma, "c9", Ct));
        await Task.Delay(60, Ct);
        Assert.Equal(Gemma, d.Warm());
        d.End("c9");
        await d.Home.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        Assert.Equal(Qwen, d.Loaded);
    }

    /// <summary>He hides her while she looks: her memory goes at once, and his brain takes its place back without loading. His first line
    /// loads it, as always; hidden and shown again before the look ends, it loads by itself.</summary>
    [Fact]
    public async Task HiddenWhileSheLooks_HisBrainIsNotLoadedAgain()
    {
        var d = new Desk();
        d.Begin(Look);
        Assert.Null(await d.Swap.OpenAsync(Gemma, Look, Ct));
        d.Warm();
        d.Swap.Asleep = true;
        lock (d.Gate) d.Loaded = null;   // the unload
        d.End(Look);
        await d.Home.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        Assert.Equal(["sit gemma", "sit his"], d.Log());
        Assert.Null(d.Loaded);
        Assert.Equal(Qwen, d.Warm());
    }

    [Fact]
    public async Task HiddenAndTakenBack_HisBrainComesBack()
    {
        var d = new Desk();
        d.Begin(Look);
        Assert.Null(await d.Swap.OpenAsync(Gemma, Look, Ct));
        d.Swap.Asleep = true;
        d.Swap.Asleep = false;
        d.End(Look);
        await d.Home.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        Assert.Equal(Qwen, d.Loaded);
    }

    /// <summary>25/12: she is hidden, and a look begins after that (one already on its way, or one he asks for all the same): it is no word
    /// that he wants her brain back in memory. Only a «warm» is.</summary>
    [Fact]
    public async Task ALookThatBeganAfterHeHidHer_DoesNotLoadHisBrain()
    {
        var d = new Desk();
        d.Swap.Asleep = true;
        d.Begin(Look);
        Assert.Null(await d.Swap.OpenAsync(Gemma, Look, Ct));
        d.End(Look);
        await d.Home.Task.WaitAsync(TimeSpan.FromSeconds(5), Ct);
        Assert.Equal(["sit gemma", "sit his"], d.Log());
        Assert.Null(d.Loaded);
    }

    /// <summary>The Mind has no unit tests of its own: its wiring is read. The engine's «unload» is remembered, a «warm» takes it back.</summary>
    [Fact]
    public void TheEnginesUnload_IsRemembered()
    {
        var host = File.ReadAllText(Path.Combine(Sahar.Core.Tests.Review.AuditFixTests.RootFolder(), "src", "Sahar.Mind", "MindHost.cs"));
        // 25/12: first the looks end (a glance under way loaded her brain again right after), and only a «warm» wakes it
        Assert.Contains("if (source is \"chat\" or \"voice\" && turn.Outside != true) _swap.Asleep = false;", host);   // his next line, typed or said: he is back
        Assert.Contains("case \"unload\": _swap.Asleep = true; _eyes.StopAll(); _ = Unload(); break;", host);
        Assert.Matches(@"private async Task Warm\(\)\s*\{\s*_swap\.Asleep = false;[^\n]*\n\s*if \(_swap\.Active\) return;", host);
        Assert.Contains("load => { SwitchIfFree(); return load ? Warm() : Task.CompletedTask; }", host);
    }

    /// <summary>25/12: «خبّيني»: the look he asked for ends (while its window is still checked too), and no glance begins: one asked for
    /// between the check and the hiding is not sent. The engine has no unit tests: its wiring is read.</summary>
    [Fact]
    public void Hidden_HerEyesRest()
    {
        var eyes = File.ReadAllText(Path.Combine(Sahar.Core.Tests.Review.AuditFixTests.RootFolder(), "src", "Sahar.Engine", "Mind", "MindEngine.Eyes.cs")).ReplaceLineEndings("\n");
        Assert.Contains("Director.AskedHiddenChanged += asked => Safe(() => { if (asked) CancelLook(); });", eyes);
        Assert.Matches(@"private string EyesTick\(bool force\)\s*\{\s*if \(Director\.AskedHidden\) return _lastEyeStep = ""hidden"";", eyes);
        Assert.Matches(@"private string Glance\([^)]*\)\s*\{\s*if \(Director\.AskedHidden\) return _lastEyeStep = ""hidden"";", eyes);
    }

    // ---- her words ----

    [Fact]
    public void TurnOnMyEyes_IsSaidOnlyWhenTheyAreOff()
    {
        Assert.Equal(EyesWords.NoEyes, EyesWords.Failed("no-eyes"));
        foreach (var code in new[] { "eyes-coming", "model", "load-failed", "oom", "timeout", "busy", null })
            Assert.DoesNotContain("تشغّل", EyesWords.Failed(code));
        Assert.Contains("ملف الرؤية", EyesWords.Failed("eyes-coming"));
        Assert.InRange(EyesWords.Opening.Length, 10, 60);
    }

    // ---- «شوفي الشاشة» as a tool in his turn ----

    private static readonly MindMsg Hello = new() { T = "hello", Address = new MindAddress(Gender.Male, null), Tools = ToolCatalog.All, Caps = new MindCaps(true, true, MindVoice.Complementary) };
    private static readonly MindMsg Turn = new() { T = "turn", Id = "c1", Source = "chat", Text = "شو هالخطأ يلي قدامي؟", Window = true };

    private static (FakeLlm Llm, FakeIO Io) Looks()
    {
        var llm = new FakeLlm();
        llm.Reply(Decision(actions: "[{\"tool\":\"screen.look\",\"args\":{}}]", say: "خليني شوف"));
        llm.Reply(Decision(say: "ناقصك فاصلة منقوطة"));
        var io = new FakeIO { Engine = c => new MindMsg { T = "tool-result", Id = c.Id, Call = c.Call, Ok = true, Text = "شفت الشاشة", Data = "{\"hwnd\":5}" } };
        return (llm, io);
    }

    [Fact]
    public async Task TheTool_TakesThePictureFirst_ThenGemmaAnswersHisOwnQuestion()
    {
        var (llm, io) = Looks();
        var steps = new List<string>();
        byte[] png = [7];
        await new TurnRunner(llm, new FakePrompts(), new FakeStore())
        {
            Eyes = () => (true, false),
            Shot = _ => { steps.Add("picture"); return png; },
            OpenEyes = _ => { steps.Add("open"); return Task.FromResult<string?>(null); },
        }.RunAsync(Turn, Hello, io, Ct);
        Assert.Equal(["picture", "open"], steps);
        Assert.Same(png, llm.Requests[^1].Messages[^1].Png);
        Assert.Contains(llm.Requests[^1].Messages, m => m.Content.Contains("شو هالخطأ يلي قدامي؟"));
        Assert.Equal("ناقصك فاصلة منقوطة", io.Final.Text);
    }

    /// <summary>25/12: her step holds another action, and it may wait for his «إي»: the picture is of the window as it was checked, so it is
    /// taken the moment the engine names it, not after the rest of the step.</summary>
    [Fact]
    public async Task ThePicture_IsTakenBeforeTheRestOfTheStep()
    {
        var steps = new List<string>();
        var llm = new FakeLlm();
        llm.Reply(Decision(actions: "[{\"tool\":\"screen.look\",\"args\":{}},{\"tool\":\"note.open\",\"args\":{}}]", say: "خليني شوف"));
        llm.Reply(Decision(say: "ناقصك فاصلة منقوطة"));
        var io = new FakeIO
        {
            Engine = c =>
            {
                lock (steps) steps.Add(c.Tool ?? "?");
                return new MindMsg { T = "tool-result", Id = c.Id, Call = c.Call, Ok = true, Text = "تمام", Data = c.Tool == "screen.look" ? "{\"hwnd\":5}" : null };
            },
        };
        await new TurnRunner(llm, new FakePrompts(), new FakeStore())
        {
            Eyes = () => (true, true), Shot = d => { lock (steps) steps.Add(d == "{\"hwnd\":5}" ? "picture" : "?"); return [7]; },
        }.RunAsync(Turn, Hello, io, Ct);
        Assert.Equal(["screen.look", "picture", "note.open"], steps);
        Assert.Equal([7], llm.Requests[^1].Messages[^1].Png!);
    }

    /// <summary>25/12: Esc while a glance is under way: the look he asked for was known only after its turn came, so his Esc was lost, and its
    /// picture was taken up to half a minute after the check. Known from its message on; the picture first, then the wait, which Esc ends.
    /// The Mind has no unit tests of its own: its wiring is read.</summary>
    [Fact]
    public void ALook_IsKnownBeforeItsTurn_AndItsPictureIsTakenBeforeTheWait()
    {
        var host = File.ReadAllText(Path.Combine(Sahar.Core.Tests.Review.AuditFixTests.RootFolder(), "src", "Sahar.Mind", "Eyes", "EyesHost.cs")).ReplaceLineEndings("\n");
        Assert.Matches(@"case ""look"":\s*var open = _open\.Begin\(m\.Id, _quit\.Token\);[^\n]*\n\s*_ = Task\.Run\(\(\) => LookAsync\(m, open\)\);", host);
        Assert.Contains("case \"cancel\": _open.Cancel(m.Id); break;", host);
        var look = System.Text.RegularExpressions.Regex.Match(host, @"private async Task LookAsync\(.*?\n    \}", System.Text.RegularExpressions.RegexOptions.Singleline).Value;
        int esc = look.IndexOf("cts.Token.ThrowIfCancellationRequested();", StringComparison.Ordinal), picture = look.IndexOf("WindowShot.Take(", StringComparison.Ordinal),
            wait = look.IndexOf("_one.WaitAsync(TimeSpan.FromSeconds(30), cts.Token)", StringComparison.Ordinal), end = look.IndexOf("finally", StringComparison.Ordinal);
        Assert.True(esc > 0 && picture > esc && wait > picture && end > wait);
        Assert.Contains("Array.Clear(png)", look[end..]);
        Assert.Contains("Array.Clear(s0.Bgra)", look[end..]);
        Assert.Contains("if (mine) { _wantDeep = false; _one.Release(); }", look[end..]);   // only who got in lets the next one in
        Assert.Contains("_open.End(cts);", look[end..]);
    }

    [Theory]
    [InlineData("busy-research")]
    [InlineData("load-failed")]
    public async Task TheTool_WhenSheCannot_SaysWhy_NoSecondStep(string why)
    {
        var (llm, io) = Looks();
        await new TurnRunner(llm, new FakePrompts(), new FakeStore())
        {
            Eyes = () => (true, false), Shot = _ => [7], OpenEyes = _ => Task.FromResult<string?>(why),
        }.RunAsync(Turn, Hello, io, Ct);
        Assert.Single(llm.Requests);
        Assert.Equal(EyesWords.Failed(why), io.Final.Text);
    }

    [Theory]
    [InlineData("no-eyes", true)]
    [InlineData("eyes-coming", false)]
    [InlineData("model", false)]
    public async Task TheTool_WithNoEyesAtAll_SaysTheRealReason(string blind, bool turnOn)
    {
        var (llm, io) = Looks();
        await new TurnRunner(llm, new FakePrompts(), new FakeStore()) { Eyes = () => (false, false), Blind = () => blind, Shot = _ => [7] }
            .RunAsync(Turn, Hello, io, Ct);
        Assert.Single(llm.Requests);
        Assert.Equal(EyesWords.Failed(blind), io.Final.Text);
        Assert.Equal(turnOn, io.Final.Text == EyesWords.NoEyes);
    }

    [Fact]
    public async Task HisScreenForTheOnlineBrain_IsReadByGemmaToo_PictureFirst()
    {
        var llm = new FakeLlm();
        var steps = new List<string>();
        var runner = new TurnRunner(llm, new FakePrompts(), new FakeStore())
        {
            Eyes = () => (true, false), Shot = _ => { steps.Add("picture"); return [7]; },
            OpenEyes = _ => { steps.Add("open"); return Task.FromResult<string?>(steps.Count > 2 ? "busy-exam" : null); },
        };
        var io = new FakeIO();
        await runner.AnswerFromAsync(Turn, Hello, new HisContent("screen.look", "{\"hwnd\":5}", null), io, Ct);
        Assert.Equal(["picture", "open"], steps);
        Assert.NotNull(llm.Requests.Single().Messages[^1].Png);
        io = new FakeIO();
        await runner.AnswerFromAsync(Turn, Hello, new HisContent("screen.look", "{\"hwnd\":5}", null), io, Ct);
        Assert.Single(llm.Requests);
        Assert.Equal(EyesWords.Failed("busy-exam"), io.Final.Text);
    }
}
