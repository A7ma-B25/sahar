using Sahar.Core.Mind;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Settings;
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
        await Run("وقفي المؤقت");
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

    /// <summary>0.42.1: the steps of a skill he taught her are his own request: «جو الراحة» stops the timer without the question.</summary>
    [Fact]
    public async Task ASkillHeTaught_StopsItWithoutTheQuestion()
    {
        SheStopsIt("تكرم");
        _llm.Reply("""{"asks":"other"}""");
        var skill = Sahar.Core.Mind.Learn.Skill.Start("جو الراحة", "", Sahar.Core.Mind.Learn.SkillOrigin.Taught, ["وقفي المؤقت"], [], false);
        await new TurnRunner(_llm, new FakePrompts(), new FakeStore()) { Skill = skill }
            .RunAsync(new MindMsg { T = "turn", Id = "t", Source = "chat", Text = "جو الراحة" }, Hello, _io, default);
        Assert.Equal("timer.cancel", Assert.Single(_io.Of("call")).Tool);
        Assert.Single(_llm.Requests);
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
            .RunAsync(new MindMsg { T = "turn", Id = "t", Source = "chat", Text = "وقفي المؤقت" }, Hello, _io, default);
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

    [Fact]
    public async Task StopRefused_ARead_SheSaysWhatSheRead()
    {
        _io.Engine = c => new MindMsg { T = "tool-result", Id = c.Id, Call = c.Call, Ok = true, Text = "17 درجة وغيوم" };
        _llm.Reply(Decision("""[{"tool":"timer.cancel","args":{},"why":"x"},{"tool":"weather.now","args":{},"why":"y"}]""", "need-results", ""));
        _llm.Reply("""{"asks":"other"}""");
        _llm.Reply(Decision(say: "وقفت المؤقت، والجو 17"));
        await Run("كيف الجو؟");
        Assert.Equal("17 درجة وغيوم", _io.Final.Text);
    }
}
