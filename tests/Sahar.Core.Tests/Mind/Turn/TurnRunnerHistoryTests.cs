using Sahar.Core.Mind;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Settings;
using Sahar.Core.Tests.Mind.Online;
using static Sahar.Core.Tests.Mind.Turn.TurnRunnerTests;

namespace Sahar.Core.Tests.Mind.Turn;

/// <summary>0.17 spec §4: she remembers the last turns after a restart (persisted, encrypted); the local brain still
/// reads only its small budget, and a long online answer never pushes its short history out.</summary>
public sealed class TurnRunnerHistoryTests
{
    private readonly MemBox _box = new();
    private readonly DateTimeOffset _now = new(2026, 11, 27, 20, 0, 0, TimeSpan.FromHours(3));
    private TurnHistory History() => new(_box, () => _now, () => 30);
    private static readonly MindMsg Hello = new() { T = "hello", Address = new MindAddress(Gender.Male, null), Tools = ToolCatalog.All, Caps = new MindCaps(true, true, MindVoice.Complementary) };
    private static MindMsg Chat(string t) => new() { T = "turn", Id = "t", Source = "chat", Text = t };

    [Fact]
    public async Task KeptLine_PersistsAndAReborn_RunnerSeesIt()
    {
        var llm = new FakeLlm();
        llm.Reply(Decision(say: "اسمك أحمد، بتذكر 😊"));
        await new TurnRunner(llm, new FakePrompts(), new FakeStore()) { History = History() }.RunAsync(Chat("اسمي أحمد"), Hello, new FakeIO(), default);
        Assert.Equal("local", History().Recent().Single().Brain);

        var llm2 = new FakeLlm();
        llm2.Reply(Decision(say: "أحمد"));
        await new TurnRunner(llm2, new FakePrompts(), new FakeStore()) { History = History() }.RunAsync(Chat("شو اسمي؟"), Hello, new FakeIO(), default);
        Assert.Contains(llm2.Requests[0].Messages, m => m.Role == "user" && m.Content == "اسمي أحمد");
    }

    private async Task<string> HerPastLine(string actions, Func<MindMsg, MindMsg>? engine = null)
    {
        var llm = new FakeLlm();
        llm.Reply(Decision(actions, say: "تكرم، خمس دقايق من هلق ⏳"));
        llm.Reply(Decision(say: "الجو حلو"));   // after a look at something she answers in one more step
        var io = new FakeIO();
        if (engine is not null) io.Engine = engine;
        await new TurnRunner(llm, new FakePrompts(), new FakeStore()) { History = History() }.RunAsync(Chat("حطيلي مؤقت 5 دقايق"), Hello, io, default);
        var next = new FakeLlm();
        next.Reply(Decision(say: "صباح النور!"));
        await new TurnRunner(next, new FakePrompts(), new FakeStore()) { History = History() }.RunAsync(Chat("صباح الخير"), Hello, new FakeIO(), default);
        return next.Requests[0].Messages.Single(m => m.Role == "assistant").Content;
    }

    /// <summary>24/12: her past turn said «actions: []» for a timer she had set, so on «صباح الخير» her brain touched the
    /// timer again (gemma stopped it 17 times in 40, Qwen set a new one 9 in 40). The past turn says what she did.</summary>
    [Fact]
    public async Task PastTurn_SaysWhatSheDid()
    {
        var past = await HerPastLine("""[{"tool":"timer.start","args":{"minutes":5},"why":"طلب مؤقت"}]""");
        Assert.StartsWith("""{"actions":[{"tool":"timer.start","args":{"minutes":5},"why":"طلب مؤقت"}],"next":"done","say":"تكرم،""", past);
    }

    /// <summary>Only what was really done: not what failed or he refused, and not a look at something (that answer needed the result).</summary>
    [Fact]
    public async Task PastTurn_NeverSaysWhatWasNotDone()
    {
        const string timer = """[{"tool":"timer.start","args":{"minutes":5},"why":"x"}]""";
        Assert.Contains("\"actions\":[]", await HerPastLine(timer, c => new MindMsg { T = "tool-result", Id = c.Id, Call = c.Call, Ok = false, Text = "ما زبطت" }));
        _box.Delete(TurnHistory.File);
        Assert.Contains("\"actions\":[]", await HerPastLine("""[{"tool":"weather.now","args":{},"why":"x"}]"""));
    }

    private static (ToolCall, CallOutcome) Ran(string tool, string args, bool read = false) =>
        (new ToolCall(tool, System.Text.Json.JsonDocument.Parse(args).RootElement, "سبب"), new CallOutcome(tool, true, "تمام", null, read));

    /// <summary>After a page, his screen or his clipboard was read, what she writes may be someone else's words: only an act
    /// without words of its own is kept, and without her reason.</summary>
    [Fact]
    public void Did_AfterAPageWasRead_KeepsNoWords()
    {
        var page = Ran("page.read", "{}", read: true);
        var note = Ran("note.save", """{"text":"كلام الصفحة"}""");
        var timer = Ran("timer.start", """{"minutes":5}""");
        Assert.Contains("كلام الصفحة", TurnHistory.Did([note, page]));   // written before it was read: his own request
        Assert.Null(TurnHistory.Did([page, note]));
        Assert.Equal("""[{"tool":"timer.start","args":{"minutes":5}}]""", TurnHistory.Did([page, note, timer]));
        Assert.Null(TurnHistory.Did([note], foreign: true));             // a studied page was in front of her all along
    }

    /// <summary>A long text she wrote for him never pushes the turn out of the local brain's small budget.</summary>
    [Fact]
    public async Task Did_LongTextIsCut_TheTurnStays()
    {
        var h = History();
        h.Add("اكتبيلي رسالة للشركة", "كتبتلك ياها", "online", TurnHistory.Did([Ran("clipboard.write", $$"""{"text":"{{new string('م', 1500)}}"}""")]));
        var llm = new FakeLlm();
        llm.Reply(Decision(say: "تمام"));
        await new TurnRunner(llm, new FakePrompts(), new FakeStore()) { History = h }.RunAsync(Chat("كيفك"), Hello, new FakeIO(), default);
        var past = llm.Requests[0].Messages.Single(m => m.Role == "assistant").Content;
        Assert.Contains("clipboard.write", past);
        Assert.Contains("ممم…\"", past);
    }

    [Fact]
    public async Task LongOnlineAnswer_SkippedForLocal_ShortOnesKept()
    {
        var h = History();
        h.Add("مرحبا", "هلا!", "local");
        h.Add("اكتبلي مقال", new string('م', 3000), "online");
        var llm = new FakeLlm();
        llm.Reply(Decision(say: "تمام"));
        await new TurnRunner(llm, new FakePrompts(), new FakeStore()) { History = h }.RunAsync(Chat("كيفك"), Hello, new FakeIO(), default);
        var msgs = llm.Requests[0].Messages;
        Assert.Contains(msgs, m => m.Content == "مرحبا");
        Assert.DoesNotContain(msgs, m => m.Content == "اكتبلي مقال");
    }
}
