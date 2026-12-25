using Sahar.Core.Mind;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Settings;
using Sahar.Core.Tests.Mind.Online;
using static Sahar.Core.Tests.Mind.Turn.TurnRunnerTests;

namespace Sahar.Core.Tests.Mind.Turn;

/// <summary>Owner 24/12 («شو دخل هاد بالمؤقت»): his timer stops only when he asks. Her brain sometimes decided for him
/// («رايح اعمل قهوة» → stop it): before she stops it, it answers one question about his line alone.</summary>
public sealed class HisTimerTests
{
    private readonly FakeLlm _llm = new();
    private readonly FakeIO _io = new();
    private static readonly MindMsg Hello = new() { T = "hello", Address = new MindAddress(Gender.Male, null), Tools = ToolCatalog.All, Caps = new MindCaps(true, true, MindVoice.Complementary) };

    private Task Run(string line, string source = "chat") => new TurnRunner(_llm, new FakePrompts(), new FakeStore())
        .RunAsync(new MindMsg { T = "turn", Id = "t", Source = source, Text = line }, Hello, _io, default);

    private void SheStopsIt(string say) => _llm.Reply(Decision("""[{"tool":"timer.cancel","args":{},"why":"x"}]""", say: say));

    [Fact]
    public async Task HeDidNotAsk_TheTimerRuns_AndSheAnswersHim()
    {
        SheStopsIt("بالعافية عالقهوة ☕");
        _llm.Reply("""{"asks":"other"}""");
        await Run("رايح اعمل قهوة");
        Assert.Empty(_io.Of("call"));
        Assert.Equal("بالعافية عالقهوة ☕", _io.Final.Text);
        // the question is about his line alone: none of her long instructions, no history
        Assert.Equal("رايح اعمل قهوة", _llm.Requests[1].Messages[^1].Content);
        Assert.DoesNotContain(_llm.Requests[1].Messages, m => m.Content.Contains("PERSONA"));
    }

    [Fact]
    public async Task HeDidNotAsk_SheNeverSaysSheStoppedIt()
    {
        SheStopsIt("وقفت المؤقت، بالعافية");
        _llm.Reply("""{"asks":"other"}""");
        await Run("رايح اعمل قهوة");
        Assert.Empty(_io.Of("call"));
        Assert.DoesNotContain(_io.Sent, m => m.Text?.Contains("وقفت") == true);
    }

    [Fact]
    public async Task HeAsked_ItStops()
    {
        SheStopsIt("تكرم، وقفتو");
        _llm.Reply("""{"asks":"stop"}""");
        await Run("بلا المؤقت");
        Assert.Equal("timer.cancel", Assert.Single(_io.Of("call")).Tool);
        Assert.Equal("تكرم، وقفتو", _io.Final.Text);
    }

    /// <summary>The question could not be answered: almost always he did ask, so he is obeyed as before.</summary>
    [Fact]
    public async Task NoAnswerToTheQuestion_HeIsObeyed()
    {
        SheStopsIt("تكرم");
        _llm.Throw("load-failed");
        await Run("بلا المؤقت");
        Assert.Single(_io.Of("call"));
    }

    /// <summary>Only stopping is asked about: any other act goes out as before, with no second request.</summary>
    [Fact]
    public async Task OtherActs_AreNotQuestioned()
    {
        _llm.Reply(Decision("""[{"tool":"timer.start","args":{"minutes":5},"why":"x"}]""", say: "تكرم"));
        await Run("حطيلي مؤقت 5 دقايق");
        Assert.Single(_io.Of("call"));
        Assert.Single(_llm.Requests);
    }

    /// <summary>A line that runs a skill he taught her.</summary>
    private Task RunSkill(string line, params string[] steps) =>
        new TurnRunner(_llm, new FakePrompts(), new FakeStore()) { Skill = Sahar.Core.Mind.Learn.Skill.Start("جو الراحة", "", Sahar.Core.Mind.Learn.SkillOrigin.Taught, steps, [], false) }
            .RunAsync(new MindMsg { T = "turn", Id = "t", Source = "chat", Text = line }, Hello, _io, default);

    /// <summary>0.42.1: the steps of a skill he taught her are his own words: the question is about them, his line («جو الراحة») only names it.</summary>
    [Fact]
    public async Task ASkillHeTaught_ThatStopsIt_StopsIt()
    {
        SheStopsIt("تكرم");
        _llm.Reply("""{"asks":"other"}""");
        _llm.Reply("""{"asks":"stop"}""");
        await RunSkill("مزاج لعب", "شغلي لعبة النجوم", "ما بقى بدي العد", "شغلي موسيقى هادية");
        Assert.Equal("timer.cancel", Assert.Single(_io.Of("call")).Tool);
        Assert.Equal(["شغلي لعبة النجوم", "ما بقى بدي العد"], _llm.Requests.Skip(1).Select(r => r.Messages[^1].Content));   // each step alone, and no more once found
    }

    [Fact]
    public async Task ASkillWithThePlainCommand_StopsItWithNoQuestion()
    {
        SheStopsIt("تكرم");
        await RunSkill("جو الراحة", "وقفي المؤقت", "شغلي موسيقى هادية");
        Assert.Equal("timer.cancel", Assert.Single(_io.Of("call")).Tool);
        Assert.Single(_llm.Requests);
    }

    /// <summary>A skill with no such step: her brain added the stop itself, and his timer runs.</summary>
    [Fact]
    public async Task ASkillHeTaught_WithNoStop_LeavesItRunning()
    {
        _llm.Reply(Decision(StopAndPlay, say: "يلا"));
        _llm.Reply("""{"asks":"other"}""");
        _llm.Reply("""{"asks":"other"}""");
        await RunSkill("جو الراحة", "شغلي موسيقى هادية");
        Assert.Equal("music.control", Assert.Single(_io.Of("call")).Tool);
    }

    /// <summary>…unless his line itself asks for it beside the skill.</summary>
    [Fact]
    public async Task ASkillWithNoStop_AndHeAsksInHisLine_ItStops()
    {
        SheStopsIt("تكرم");
        _llm.Reply("""{"asks":"other"}""");
        _llm.Reply("""{"asks":"stop"}""");
        await RunSkill("جو الراحة وبلا المؤقت", "شغلي موسيقى هادية");
        Assert.Single(_io.Of("call"));
        Assert.Equal("جو الراحة وبلا المؤقت", _llm.Requests[2].Messages[^1].Content);
    }

    /// <summary>0.42.1: her local brain does one thing at a time: asked while it was still writing her answer, the question waited in
    /// line until its limit passed, and the timer stopped unasked.</summary>
    [Fact]
    public async Task TheQuestion_WaitsUntilHerAnswerIsWritten()
    {
        bool writing = false, during = false;
        _llm.Script.Enqueue(async (_, partial, _) =>
        {
            var json = Decision("""[{"tool":"timer.cancel","args":{},"why":"x"}]""", say: "بالعافية");
            writing = true;
            foreach (var c in json) partial!(c.ToString());
            await Task.Yield();
            writing = false;
            return json;
        });
        _llm.Script.Enqueue((_, _, _) => { during = writing; return Task.FromResult("""{"asks":"other"}"""); });
        await Run("رايح اعمل قهوة");
        Assert.Equal(2, _llm.Requests.Count);
        Assert.False(during);
        Assert.Empty(_io.Of("call"));
        Assert.Equal("بالعافية", _io.Final.Text);
    }

    /// <summary>0.42.1: a plain request, the one her own reader of commands knows: it stops at once, with no question, while she is still
    /// writing her answer.</summary>
    [Theory]
    [InlineData("وقفي المؤقت")]
    [InlineData("يلا الغي المؤقت!")]
    [InlineData("stop the timer")]
    public async Task HeAskedPlainly_ItStopsAtOnce(string line)
    {
        bool sent = false;
        _llm.Script.Enqueue(async (_, partial, _) =>
        {
            var json = Decision("""[{"tool":"timer.cancel","args":{},"why":"x"}]""", say: "تكرم");
            foreach (var c in json) partial!(c.ToString());
            await Task.Yield();
            sent = _io.Of("call").Any();
            return json;
        });
        await Run(line);
        Assert.True(sent);
        Assert.Single(_io.Of("call"));
        Assert.Single(_llm.Requests);
    }

    /// <summary>The same two words inside another line are read by her brain first: they may ask, or tell.</summary>
    [Theory]
    [InlineData("وقف المؤقت؟")]
    [InlineData("وقف المؤقت لحالو")]
    [InlineData("وقفي المؤقت بس يخلص الدرس")]
    [InlineData("لا توقفي المؤقت")]
    public async Task NotAPlainRequest_IsAskedAbout(string line)
    {
        SheStopsIt("تمام");
        _llm.Reply("""{"asks":"other"}""");
        await Run(line);
        Assert.Empty(_io.Of("call"));
        Assert.Equal(2, _llm.Requests.Count);
    }

    /// <summary>…and his own request is not lost when her answer is cut off after it, or her brain fails or runs out of time there.</summary>
    [Theory]
    [InlineData("cut")]
    [InlineData("error")]
    [InlineData("slow")]
    public async Task HeAsked_HerAnswerNeverEnds_ItStillStops(string how)
    {
        _llm.Script.Enqueue(async (_, partial, ct) =>
        {
            const string json = """{"actions":[{"tool":"timer.cancel","args":{},"why":"x"}],"next":"done","say":"تكر""";
            partial!(json);
            if (how == "error") throw new Sahar.Core.Mind.Runtime.MindRuntimeException("load-failed");
            if (how == "slow") await Task.Delay(Timeout.Infinite, ct);
            return json;
        });
        _llm.Reply("""{"asks":"stop"}""");
        await new TurnRunner(_llm, new FakePrompts(), new FakeStore()) { ChatBudget = TimeSpan.FromMilliseconds(200) }
            .RunAsync(new MindMsg { T = "turn", Id = "t", Source = "chat", Text = "خلص بلا المؤقت" }, Hello, _io, default);
        Assert.Equal(2, _llm.Requests.Count);
        Assert.Equal("timer.cancel", Assert.Single(_io.Of("call")).Tool);
        Assert.Equal("تمام", _io.Final.Text);
    }

    private const string StopAndPlay = """[{"tool":"timer.cancel","args":{},"why":"x"},{"tool":"music.control","args":{"op":"toggle"},"why":"y"}]""";

    /// <summary>0.42.1: the stop he did not ask for never ran, the music did: her line says the music alone.</summary>
    [Theory]
    [InlineData("وقفت المؤقت وشغلت الموسيقى", "شغلتلك الموسيقى")]
    [InlineData("يلا، استمتع", "يلا، استمتع")]   // nothing claimed: her own words stay
    public async Task StopRefused_AnotherActDone_SheSaysOnlyWhatHappened(string say, string want)
    {
        _io.Engine = c => new MindMsg { T = "tool-result", Id = c.Id, Call = c.Call, Ok = true, Text = "شغلتلك الموسيقى" };
        _llm.Reply(Decision(StopAndPlay, say: say));
        _llm.Reply("""{"asks":"other"}""");
        await Run("شغليلي غنية");
        Assert.Equal("music.control", Assert.Single(_io.Of("call")).Tool);
        Assert.Equal(want, _io.Final.Text);
        Assert.DoesNotContain(_io.Sent, m => m.Text?.Contains("وقفت") == true);
    }

    /// <summary>0.42.1: whatever words she says it with, a part of her line that speaks of his timer goes out (it runs), a question stays.</summary>
    [Theory]
    [InlineData("تم إيقاف المؤقت", ToolTemplates.TimerRuns)]
    [InlineData("المؤقت وقف ✅", ToolTemplates.TimerRuns)]
    [InlineData("خلص، ألغيتو.", "خلص")]
    [InlineData("المؤقت وقف، بالعافية عالقهوة ☕", "بالعافية عالقهوة ☕")]
    [InlineData("بالعافية! المؤقت صار واقف.", "بالعافية!")]
    [InlineData("تم إيقاف المؤقت، بدك شي تاني؟", "بدك شي تاني؟")]
    [InlineData("Timer cancelled. Enjoy!", "Enjoy!")]
    [InlineData("", ToolTemplates.TimerRuns)]
    [InlineData("بدك وقفلك المؤقت؟", "بدك وقفلك المؤقت؟")]
    [InlineData("بالعافية، القهوة بـ 3.5 دقايق بتجهز", "بالعافية، القهوة بـ 3.5 دقايق بتجهز")]
    public async Task StopRefused_NothingOfHisTimerInHerWords(string say, string want)
    {
        SheStopsIt(say);
        _llm.Reply("""{"asks":"other"}""");
        await Run("رايح اعمل قهوة");
        Assert.Empty(_io.Of("call"));
        Assert.Equal(want, _io.Final.Text);
        Assert.All(_io.Of("partial"), p => Assert.Contains(p.Text!, want));
    }

    /// <summary>A page read in the same turn: she is told the timer runs, and what she says of the page stays.</summary>
    [Theory]
    [InlineData("تم إيقاف المؤقت. الصفحة عن الزعفران.", "الصفحة عن الزعفران.")]
    [InlineData("وقفت المؤقت، والصفحة عن الزعفران", "والصفحة عن الزعفران")]
    [InlineData("المؤقت وقف", ToolTemplates.TimerRuns)]
    public async Task StopRefused_APageRead_HerAnswerStays(string say, string want)
    {
        _io.Engine = c => new MindMsg { T = "tool-result", Id = c.Id, Call = c.Call, Ok = true, Text = "قريتها", Data = "الزعفران غالي" };
        _llm.Reply(Decision("""[{"tool":"timer.cancel","args":{},"why":"x"},{"tool":"page.read","args":{},"why":"y"}]""", "need-results", ""));
        _llm.Reply("""{"asks":"other"}""");
        _llm.Reply(Decision(say: say));
        await Run("شو بهالصفحة؟");
        Assert.Equal("page.read", Assert.Single(_io.Of("call")).Tool);
        Assert.Contains("المؤقت لسا ماشي", _llm.Requests[2].Messages[^1].Content);
        Assert.Equal(want, _io.Final.Text);
        Assert.DoesNotContain(_io.Of("partial"), p => p.Text!.Contains("المؤقت"));
    }

    /// <summary>Her answer was cut off or failed after a stop he did not ask for: not «ما فهمت عليك», and not a failure of hers.</summary>
    [Fact]
    public async Task StopRefused_HerBrainFails_SheSaysItRuns()
    {
        _llm.Script.Enqueue((_, partial, _) =>
        {
            partial!("""{"actions":[{"tool":"timer.cancel","args":{},"why":"x"}],"next":"done","say":"بال""");
            throw new Sahar.Core.Mind.Runtime.MindRuntimeException("load-failed");
        });
        _llm.Reply("""{"asks":"other"}""");
        await Run("رايح اعمل قهوة");
        Assert.Empty(_io.Of("call"));
        Assert.Equal(ToolTemplates.TimerRuns, _io.Final.Text);
    }

    [Theory]
    [InlineData("وقفت المؤقت، والجو 17", "والجو 17")]
    [InlineData("تم إيقاف المؤقت", "17 درجة وغيوم")]
    public async Task StopRefused_ARead_SheSaysWhatSheRead(string say, string want)
    {
        _io.Engine = c => new MindMsg { T = "tool-result", Id = c.Id, Call = c.Call, Ok = true, Text = "17 درجة وغيوم" };
        _llm.Reply(Decision("""[{"tool":"timer.cancel","args":{},"why":"x"},{"tool":"weather.now","args":{},"why":"y"}]""", "need-results", ""));
        _llm.Reply("""{"asks":"other"}""");
        _llm.Reply(Decision(say: say));
        await Run("كيف الجو؟");
        Assert.Equal(want, _io.Final.Text);
    }

    /// <summary>She said <paramref name="her"/>, then he says <paramref name="line"/> and her brain stops the timer.</summary>
    private async Task Answers(string her, string line, bool outside = false, bool his = false)
    {
        var history = new TurnHistory(new MemBox(), () => DateTimeOffset.Now, () => 30);
        history.Add("سؤال قديم", "بدك شي تاني؟", "local");
        history.Add("كم باقي للمؤقت؟", her, "online", his: his);
        await new TurnRunner(_llm, new FakePrompts(), new FakeStore()) { History = history }
            .RunAsync(new MindMsg { T = "turn", Id = "t", Source = "chat", Text = line, Outside = outside ? true : null }, Hello, _io, default);
    }

    /// <summary>0.42.1: she asked «بدك وقفلك المؤقت؟», he said «إي»: alone it asks for nothing, beside her question it does.</summary>
    [Theory]
    [InlineData("timer", "stop", 1)]
    [InlineData("timer", "other", 0)]   // «لا، خليه»
    [InlineData("other", "stop", 0)]   // he stops something else, or agrees to something else of hers
    public async Task HeAnswersHerQuestion_SheReadsItBesideIt(string she, string asks, int stops)
    {
        SheStopsIt("تكرم");
        _llm.Reply("""{"asks":"other"}""");
        _llm.Reply("{\"she\":\"" + she + "\",\"asks\":\"" + asks + "\"}");
        await Answers("باقي دقيقتين. بدك وقفلك المؤقت؟", "إي");
        Assert.Equal(stops, _io.Of("call").Count());
        Assert.Equal("إي", _llm.Requests[1].Messages[^1].Content);   // first his line alone, as before
        Assert.Equal("هي: باقي دقيقتين. بدك وقفلك المؤقت؟\nهو: إي", _llm.Requests[2].Messages[^1].Content);
    }

    /// <summary>A plain request needs nothing of hers beside it: her line only confused the small brain there.</summary>
    [Fact]
    public async Task HeAskedPlainly_HerLineIsNotRead()
    {
        SheStopsIt("تكرم");
        _llm.Reply("""{"asks":"stop"}""");
        await Answers("الحمدلله منيحة، كيف كان يومك؟", "بلا المؤقت");
        Assert.Single(_io.Of("call"));
        Assert.Equal(2, _llm.Requests.Count);
    }

    /// <summary>His line alone was no request and the second question got no answer: nothing says he asked, the timer runs.</summary>
    [Fact]
    public async Task NoAnswerBesideHerLine_TheTimerRuns()
    {
        SheStopsIt("بالعافية");
        _llm.Reply("""{"asks":"other"}""");
        _llm.Throw("load-failed");
        await Answers("كيف يومك؟", "رايح اعمل قهوة");
        Assert.Empty(_io.Of("call"));
        Assert.Equal("بالعافية", _io.Final.Text);
    }

    /// <summary>0.42.1: a slow first question left the second only what remained of its time, and his «إي» was lost.</summary>
    [Fact]
    public async Task TheSecondQuestion_HasItsOwnTime()
    {
        CancellationToken first = default, second = default;
        SheStopsIt("تكرم");
        _llm.Script.Enqueue((_, _, ct) => { first = ct; return Task.FromResult("""{"asks":"other"}"""); });
        _llm.Script.Enqueue((_, _, ct) => { second = ct; return Task.FromResult("""{"she":"timer","asks":"stop"}"""); });
        await Answers("بدك وقفلك المؤقت؟", "إي");
        Assert.Single(_io.Of("call"));
        Assert.NotEqual(first, second);
    }

    /// <summary>What she said of his content is not read in his line from outside, and no older line of hers in its place.</summary>
    [Fact]
    public async Task HerLineOfHisContent_IsNotReadFromOutside()
    {
        SheStopsIt("تمام");
        _llm.Reply("""{"asks":"other"}""");
        await Answers("عندك زعفران. بدك وقف المؤقت؟", "إي", outside: true, his: true);
        Assert.Equal(2, _llm.Requests.Count);
        Assert.Empty(_io.Of("call"));
    }

    /// <summary>A long answer is cut from its start, never inside a face: her question is at its end.</summary>
    [Theory]
    [InlineData("كلام ")]
    [InlineData("😀")]
    public async Task ALongLineOfHers_IsReadFromItsEnd(string much)
    {
        SheStopsIt("تكرم");
        _llm.Reply("""{"asks":"other"}""");
        _llm.Reply("""{"she":"timer","asks":"stop"}""");
        await Answers(string.Concat(Enumerable.Repeat(much, 200)) + "بدك وقفلك المؤقت؟", "إي");
        Assert.Single(_io.Of("call"));
        var asked = _llm.Requests[2].Messages[^1].Content;
        Assert.EndsWith("بدك وقفلك المؤقت؟\nهو: إي", asked);
        Assert.True(asked.Length < 260);
        Assert.False(char.IsLowSurrogate(asked["هي: ".Length]));
    }
}
