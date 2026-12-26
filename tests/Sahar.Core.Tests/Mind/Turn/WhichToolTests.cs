using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Turn;
using static Sahar.Core.Tests.Mind.Turn.TurnRunnerTests;

namespace Sahar.Core.Tests.Mind.Turn;

/// <summary>25/12 «تقوية العقل»: she answered from her head and used no tool: one short question about his line alone, and a tool it names is
/// put to her once.</summary>
public sealed class WhichToolTests
{
    private readonly FakeLlm _llm = new();
    private readonly FakeIO _io = new();
    private readonly List<string> _drops = [];

    private Task Run(string line, string source = "chat", IReadOnlyList<ToolSpec>? tools = null) =>
        new TurnRunner(_llm, new FakePrompts(), new FakeStore()) { Dropped = _drops.Add }
        .RunAsync(new MindMsg { T = "turn", Id = "t1", Source = source, Text = line }, new MindMsg
        {
            T = "hello", Version = "1", Lang = "ar", Address = new MindAddress(Sahar.Core.Settings.Gender.Male, null), Tools = tools ?? ToolCatalog.All,
            Caps = new MindCaps(true, true, Sahar.Core.Mind.Memory.MindVoice.Complementary),
        }, _io, default);

    [Fact]
    public async Task AnAnswerFromHerHead_IsPutToHer_AndSheLooks()
    {
        _llm.Which = () => """{"k":"ask-computer","t":"system.network"}""";
        _io.Engine = c => new MindMsg { T = "tool-result", Id = c.Id, Call = c.Call, Ok = true, Data = """{"online":false}""", Text = "ما في نت" };
        _llm.Reply(Decision(say: "إي، النت شغال منيح"));
        _llm.Reply(Decision("""[{"tool":"system.network","args":{},"why":"x"}]""", next: "need-results", say: "لحظة"));
        _llm.Reply(Decision(say: "لا، ما في نت هلق"));
        await Run("في نت عنا؟");
        Assert.Equal("system.network", _io.Of("call").Single().Tool);
        Assert.Equal("لا، ما في نت هلق", _io.Final.Text);
        Assert.Contains("system.network", _llm.Requests[1].Messages[^1].Content);
        Assert.Equal(1, _llm.WhichAsked);
        Assert.Contains("second-try", _drops);
    }

    [Fact]
    public async Task SheStillDecides_HerWordsStand()
    {
        _llm.Which = () => """{"k":"order","t":"memory.forget"}""";
        _llm.Reply(Decision(say: "ولا يهمك"));
        _llm.Reply(Decision(say: "ولا يهمك، نسينا"));
        await Run("انسي الموضوع");
        Assert.Empty(_io.Of("call"));
        Assert.Equal("ولا يهمك، نسينا", _io.Final.Text);
        Assert.Equal(2, _llm.Requests.Count);
    }

    [Theory]
    [InlineData("""{"k":"talk","t":"none"}""")]
    [InlineData("""{"k":"talk","t":"music.control"}""")]          // talk is talk, whatever stands beside it
    [InlineData("""{"k":"cannot","t":"file.find"}""")]
    [InlineData("""{"k":"order","t":"files.delete"}""")]          // not one of hers
    [InlineData("""{"k":"order","t":7}""")]
    [InlineData("[]")]
    [InlineData("no")]
    public async Task PlainTalk_AndAnythingUnclear_LeaveHerWordsAlone(string which)
    {
        _llm.Which = () => which;
        _llm.Reply(Decision(say: "حلو كتير"));
        await Run("بحب صوت المطر");
        Assert.Equal("حلو كتير", _io.Final.Text);
        Assert.Single(_llm.Requests);
        Assert.Equal(1, _llm.WhichAsked);
    }

    [Fact]
    public async Task HerBrainFailsThere_HerWordsStand()
    {
        _llm.Reply(Decision(say: "حلو كتير"));
        _llm.Which = () => throw new MindRuntimeException("server-error");
        await new TurnRunner(_llm, new FakePrompts(), new FakeStore()).RunAsync(new MindMsg { T = "turn", Id = "t1", Source = "chat", Text = "x" },
            new MindMsg { T = "hello", Version = "1", Lang = "ar", Address = new MindAddress(Sahar.Core.Settings.Gender.Male, null), Tools = ToolCatalog.All }, _io, default);
        Assert.Equal("حلو كتير", _io.Final.Text);
        Assert.Empty(_io.Of("error"));
    }

    [Fact]
    public async Task NotAsked_WhenSheActed_InADraft_OrWithNoTools()
    {
        _llm.Reply(Decision("""[{"tool":"note.open","args":{},"why":"x"}]""", say: "تكرم"));
        await Run("ملاحظاتي");
        _llm.Reply(Decision(say: "أهلين"));
        await Run("رد عليه", "draft");
        _llm.Reply(Decision(say: "أهلين"));
        await new TurnRunner(_llm, new FakePrompts(), new FakeStore()).RunAsync(new MindMsg { T = "turn", Id = "t3", Source = "chat", Text = "x" },
            new MindMsg { T = "hello", Version = "1", Lang = "ar", Address = new MindAddress(Sahar.Core.Settings.Gender.Male, null), Tools = ToolCatalog.All, LocalTalkOnly = true }, _io, default);
        Assert.Equal(0, _llm.WhichAsked);
    }

    /// <summary>The question names only the tools of this turn, teaches with none that is missing, and is the same for every line.</summary>
    [Fact]
    public void TheQuestion_FitsTheTurnsTools()
    {
        var few = new[] { ToolCatalog.Get("timer.start")!, ToolCatalog.Get("note.save")! };
        var q = WhichTool.Question(few);
        Assert.Contains("- note.save: ", q[0].Content);
        Assert.DoesNotContain("system.battery", string.Concat(q.Select(m => m.Content)));
        Assert.Contains("timer.start", q[^1].Content);
        Assert.Equal(q.Select(m => m.Content), WhichTool.Question(few).Select(m => m.Content));
        Assert.DoesNotContain("team.take", string.Concat(q.Select(m => m.Content)));
        Assert.Contains(WhichTool.Question([.. few, CoreTool.Spec]), m => m.Role == "assistant" && m.Content.Contains("team.take"));   // 26/12 «القلب»
    }

    /// <summary>Spoken words cannot be taken back: in a voice turn the question comes first, and an answer from her head is never streamed.</summary>
    [Fact]
    public async Task InAVoiceTurn_TheWrongAnswerIsNeverSaid()
    {
        _llm.Which = () => { Assert.Empty(_llm.Requests); return """{"k":"ask-computer","t":"system.network"}"""; };
        _io.Engine = c => new MindMsg { T = "tool-result", Id = c.Id, Call = c.Call, Ok = true, Data = """{"online":false}""", Text = "ما في نت" };
        _llm.Reply(Decision(say: "إي. النت شغال منيح اليوم"));
        _llm.Reply(Decision("""[{"tool":"system.network","args":{},"why":"x"}]""", next: "need-results", say: ""));
        _llm.Reply(Decision(say: "لا، ما في نت هلق"));
        await Run("في نت عنا؟", "voice");
        Assert.DoesNotContain(_io.Of("partial"), p => p.Text!.Contains("منيح") || p.Text.StartsWith("إي"));
        Assert.Equal("لا، ما في نت هلق", _io.Final.Text);
        Assert.Equal(1, _llm.WhichAsked);
    }

    [Fact]
    public async Task InAVoiceTurn_PlainTalkStreamsAsBefore()
    {
        _llm.Reply(Decision(say: "حلو كتير هالحكي منك"));
        await Run("بحب صوت المطر", "voice");
        Assert.NotEmpty(_io.Of("partial"));
        Assert.Equal("حلو كتير هالحكي منك", _io.Final.Text);
        Assert.Equal(1, _llm.WhichAsked);
    }

    /// <summary>A page or a file in front of her holds the answer, and may hold orders: nothing sends her to a tool. In a skill of his the steps say it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WithAPage_OrInHisSkill_ItIsNotAsked(bool page)
    {
        _llm.Which = () => """{"k":"order","t":"note.save"}""";
        _llm.Reply(Decision(say: "السعر تلاتين"));
        var runner = new TurnRunner(_llm, new FakePrompts(), new FakeStore())
        {
            Library = page ? new Sahar.Core.Mind.Learn.LibraryContext([new Sahar.Core.Mind.Learn.Found(Sahar.Core.Mind.Learn.Source.New(Sahar.Core.Mind.Learn.SourceKind.Text, "دفتر", "x", false, DateTimeOffset.Now), 0, "السعر تلاتين", "صفحة 1", 0.6)], null) : Sahar.Core.Mind.Learn.LibraryContext.None,
            Skill = page ? null : Sahar.Core.Mind.Learn.Skill.Start("جو الدراسة", "x", Sahar.Core.Mind.Learn.SkillOrigin.Taught, ["وطي الصوت"], [], false),
        };
        await runner.RunAsync(new MindMsg { T = "turn", Id = "t1", Source = "chat", Text = "قديش السعر؟" },
            new MindMsg { T = "hello", Version = "1", Lang = "ar", Address = new MindAddress(Sahar.Core.Settings.Gender.Male, null), Tools = ToolCatalog.All }, _io, default);
        Assert.Equal(0, _llm.WhichAsked);
        Assert.Single(_llm.Requests);
    }

    [Fact]
    public async Task WithLittleTimeLeft_ItIsNotAsked()
    {
        _llm.Reply(Decision(say: "حلو كتير"));
        await new TurnRunner(_llm, new FakePrompts(), new FakeStore()) { ChatBudget = WhichTool.NeedsLeft - TimeSpan.FromSeconds(1) }.RunAsync(
            new MindMsg { T = "turn", Id = "t1", Source = "chat", Text = "x" },
            new MindMsg { T = "hello", Version = "1", Lang = "ar", Address = new MindAddress(Sahar.Core.Settings.Gender.Male, null), Tools = ToolCatalog.All }, _io, default);
        Assert.Equal(0, _llm.WhichAsked);
        Assert.Equal("حلو كتير", _io.Final.Text);
    }

    /// <summary>The app is built ahead of time, where JSON by reflection throws: the schema is written by hand and is valid.</summary>
    [Fact]
    public async Task TheSchema_NamesEveryToolOnce_AndNone()
    {
        string? schema = null;
        await WhichTool.Asked(new Seen(r => schema = r.JsonSchema), "x", ToolCatalog.All, default);
        using var d = System.Text.Json.JsonDocument.Parse(schema!);
        var names = d.RootElement.GetProperty("properties").GetProperty("t").GetProperty("enum").EnumerateArray().Select(x => x.GetString()!).ToList();
        Assert.Equal([.. ToolCatalog.All.Select(t => t.Name), "none"], names);
        Assert.DoesNotContain("JsonSerializer", File.ReadAllText(Path.Combine(Sahar.Core.Tests.Review.AuditFixTests.RootFolder(), "src/Sahar.Core/Mind/Turn/WhichTool.cs")));
    }

    private sealed class Seen(Action<LlmRequest> see) : ILlm
    {
        public Task<LlmReply> CompleteAsync(LlmRequest r, Action<string>? partial, CancellationToken ct) { see(r); return Task.FromResult(new LlmReply("{}", 1, 1, default, default)); }
    }
}
