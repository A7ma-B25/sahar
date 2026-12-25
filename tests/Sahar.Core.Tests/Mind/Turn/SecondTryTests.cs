using Sahar.Core.Mind;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Turn;
using static Sahar.Core.Tests.Mind.Turn.TurnRunnerTests;

namespace Sahar.Core.Tests.Mind.Turn;

/// <summary>25/12 «تقوية العقل»: a call she wrote wrong, or words of something done with no call behind them, is told to her with
/// the reason and tried once more, before he sees a line about it.</summary>
public sealed class SecondTryTests
{
    private readonly FakeLlm _llm = new();
    private readonly FakeIO _io = new();
    private readonly FakeStore _store = new();
    private readonly List<string> _drops = [];

    private Task Run(string line, string source = "chat") => new TurnRunner(_llm, new FakePrompts(), _store) { Dropped = _drops.Add }
        .RunAsync(new MindMsg { T = "turn", Id = "t1", Source = source, Text = line }, new MindMsg
        {
            T = "hello", Version = "1", Lang = "ar", Address = new MindAddress(Sahar.Core.Settings.Gender.Male, null), Tools = ToolCatalog.All,
            Caps = new MindCaps(true, true, Sahar.Core.Mind.Memory.MindVoice.Complementary),
        }, _io, default);

    private const string Good = """[{"tool":"timer.start","args":{"minutes":20},"why":"x"}]""", TooLong = """[{"tool":"timer.start","args":{"minutes":9000},"why":"x"}]""";

    private string Told => _llm.Requests[1].Messages[^1].Content;

    [Fact]
    public async Task AWrongCall_IsToldWhy_AndTheSecondOneRuns()
    {
        _llm.Reply(Decision(TooLong, say: "تكرم"));
        _llm.Reply(Decision(Good, say: "تكرم، تلت ساعة"));
        await Run("ركّزني شي شوي");
        Assert.Equal("""{"minutes":20}""", _io.Of("call").Single().Data);
        Assert.Equal("تكرم، تلت ساعة", _io.Final.Text);
        Assert.Equal("user", _llm.Requests[1].Messages[^1].Role);
        Assert.Contains("timer.start", Told);
        Assert.Contains("minutes", Told);
        Assert.Contains("600", Told);
        Assert.Contains("second-try", _drops);
    }

    /// <summary>25/12: the length he named is put right before anything runs (<see cref="SpokenLength"/>): the engine's line says it, never the
    /// number her words carry, and no second try is spent on it.</summary>
    [Theory]
    [InlineData(9000)]
    [InlineData(180)]
    public async Task TheLengthHeNamed_IsPutRight_AndSaidByTheEngine(int hers)
    {
        _io.Engine = c => new MindMsg { T = "tool-result", Id = c.Id, Call = c.Call, Ok = true, Text = "شغّلت مؤقت 20 دقيقة" };
        _llm.Reply(Decision($$"""[{"tool":"timer.start","args":{"minutes":{{hers}}},"why":"x"}]""", say: "تكرم، تلات ساعات"));
        await Run("ركّزني شي تلت ساعة");
        Assert.Contains("\"minutes\":20", _io.Of("call").Single().Data);
        Assert.Equal("شغّلت مؤقت 20 دقيقة", _io.Final.Text);
        Assert.DoesNotContain(_io.Of("partial"), p => p.Text!.Contains("تلات ساعات"));
        Assert.Single(_llm.Requests);
    }

    [Fact]
    public async Task WordsOfSomethingDone_WithNoCall_GetASecondTry()
    {
        _llm.Reply(Decision(say: "تمام، حفظت الملاحظة"));
        _llm.Reply(Decision("""[{"tool":"note.save","args":{"text":"خبز"},"why":"x"}]""", say: "حفظتها 📝"));
        await Run("خلي عندك إنو بدي خبز");
        Assert.Equal("note.save", _io.Of("call").Single().Tool);
        Assert.Equal("حفظتها 📝", _io.Final.Text);
    }

    [Fact]
    public async Task ATrueAnswerThatOnlySoundedLikeIt_IsSaidAgainWithoutTheClaim()
    {
        _llm.Reply(Decision(say: "المحل سكرت بوابتو الساعة تسعة"));
        _llm.Reply(Decision(say: "المحل بيقفل الساعة تسعة"));
        await Run("إيمت بيسكر المحل؟");
        Assert.Empty(_io.Of("call"));
        Assert.Equal("المحل بيقفل الساعة تسعة", _io.Final.Text);
    }

    [Theory]
    [InlineData(TooLong, ToolTemplates.BadOutput)]
    [InlineData("[]", ToolTemplates.NothingDone)]
    public async Task WrongTwice_IsOnlyTriedTwice_AndSaidAsBefore(string actions, string final)
    {
        for (int i = 0; i < 3; i++) _llm.Reply(Decision(actions, say: "شغّلت المؤقت"));
        await Run("ركّزني");
        Assert.Equal(2, _llm.Requests.Count);
        Assert.Empty(_io.Of("call"));
        Assert.Equal(final, _io.Final.Text);
    }

    [Fact]
    public async Task ARightCallBesideAWrongOne_NeverRunsTwice()
    {
        _llm.Reply(Decision("""[{"tool":"timer.start","args":{"minutes":20},"why":"x"},{"tool":"timer.start","args":{"minutes":9000},"why":"x"}]""", say: "تكرم"));
        await Run("ركّزني");
        Assert.Single(_llm.Requests);
        Assert.Single(_io.Of("call"));
    }

    [Theory]
    [InlineData("شلونك", "منيحة، وإنت؟", "chat")]
    [InlineData("اكتبلي رد", "تمام، حفظت كلامك", "draft")]   // a draft is words for someone else: no tool, no second try
    public async Task PlainWords_AreNotAskedAgain(string line, string say, string source)
    {
        _llm.Reply(Decision(say: say));
        await Run(line, source);
        Assert.Single(_llm.Requests);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ASecondTryThatFails_SaysWhatTheFirstWouldHaveSaid(bool broken)
    {
        _llm.Reply(Decision(say: "تمام، حفظت الملاحظة"));
        if (broken) _llm.Script.Enqueue((_, _, _) => Task.FromResult("not json")); else _llm.Throw("server-error");
        await Run("خلي عندك إنو بدي خبز");
        Assert.Equal(ToolTemplates.NothingDone, _io.Final.Text);
        Assert.Empty(_io.Of("error"));
    }

    /// <summary>A wrong call and a second try that never came: her «تكرم» is not shown, nothing ran.</summary>
    [Fact]
    public async Task AWrongCall_ThenNoSecondTry_IsNeverCalledDone()
    {
        _llm.Reply(Decision(TooLong, say: "تكرم"));
        _llm.Throw("server-error");
        await Run("ركّزني شي شوي");
        Assert.Equal(ToolTemplates.BadOutput, _io.Final.Text);
    }

    /// <summary>What she learned of him in the first try is not lost with the second.</summary>
    [Fact]
    public async Task ASecondTryThatFails_StillKeepsWhatSheLearned()
    {
        _llm.Reply(Decision(say: "تمام، حفظت الملاحظة", remember: """[{"text":"بيحب الخبز","kind":"preference","sensitive":"none"}]"""));
        _llm.Throw("server-error");
        await Run("أنا بحب الخبز");
        Assert.Single(_store.Proposed);
    }

    [Fact]
    public async Task WhatSheWantedToKeep_IsKeptOnce()
    {
        const string keep = """{"text":"بيحب الخبز","kind":"preference","sensitive":"none"}""";
        _llm.Reply(Decision(say: "تمام، حفظت الملاحظة", remember: $"[{keep}]"));
        _llm.Reply(Decision(say: "تكرم", remember: $"[{keep}]"));
        await Run("أنا بحب الخبز");
        Assert.Single(_store.Proposed);
    }

    /// <summary>With a page in front of her she is never sent to a tool: its words may be asking for one.</summary>
    [Fact]
    public void WithAPage_TheReasonNamesNoTool()
    {
        var registry = MindParts.ToolRegistry(ToolCatalog.All);
        Assert.Equal(SecondTry.NoClaim, SecondTry.Reason([], "الشركة فتحت فرع جديد", registry, reading: true));
        Assert.Equal(SecondTry.NoCall, SecondTry.Reason([], "فتحت الملف", registry, reading: false));
        Assert.Null(SecondTry.Reason([], "منيحة", registry, reading: false));
    }

    /// <summary>Every tool's reason names its own fields, and never the model's text back to her.</summary>
    [Fact]
    public void TheReason_NamesTheFieldAndWhatFits()
    {
        var registry = MindParts.ToolRegistry(ToolCatalog.All);
        string? Why(string tool, string args) => SecondTry.Reason([new ToolCall(tool, System.Text.Json.JsonDocument.Parse(args).RootElement, null)], "", registry, false);
        Assert.Equal(SecondTry.NoSuchTool, Why("files.delete", "{}"));
        var goal = Why("goal.add", """{"text":"أمشي","checkEvery":"day","until":"10"}""")!;
        Assert.Contains("until", goal);
        Assert.Contains("2026-12-31", goal);
        Assert.DoesNotContain("أمشي", goal);
        Assert.DoesNotContain("evil", Why("timer.cancel", """{"evil":1}""")!);
        Assert.Contains("move ∈", Why("move.play", """{"move":"backflip"}""")!);
        foreach (var t in ToolCatalog.All) Assert.Contains(t.Name, Why(t.Name, """{"evil":1}""")!);
    }
}
