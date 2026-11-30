using System.Collections.Concurrent;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Turn;
using static Sahar.Core.Tests.Mind.Turn.TurnRunnerTests;

namespace Sahar.Core.Tests.Mind.Turn;

/// <summary>0.23 bugs 18 and 19: no word of hers before his yes (the line comes after the approval), and a declined or
/// unanswered ask says «ما وافقت، تمام» — never «ما زبط».</summary>
public sealed class Mark1aTurnTests
{
    private readonly FakeLlm _llm = new();

    /// <summary>An engine that holds every call's reply until the test answers it; it remembers what was sent before.</summary>
    private sealed class HeldIO : ITurnIO
    {
        public readonly ConcurrentQueue<MindMsg> Sent = new();
        public readonly TaskCompletionSource<MindMsg> Reply = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int SentBeforeReply = -1;
        public void Send(MindMsg msg) => Sent.Enqueue(msg);
        public Task<MindMsg> ReplyAsync(string turnId, int call, CancellationToken ct)
        {
            ct.Register(() => Reply.TrySetCanceled(ct));
            return Reply.Task;
        }
        public void Answer(MindMsg m)
        {
            SentBeforeReply = Sent.Count;
            Reply.TrySetResult(m);
        }
        public IEnumerable<MindMsg> Of(string t) => Sent.Where(m => m.T == t);
        public MindMsg Final => Sent.Last(m => m.T == "say");
    }

    private static MindMsg Hello() => new()
    {
        T = "hello", Version = "1", Lang = "ar", Address = new MindAddress(Sahar.Core.Settings.Gender.Male, null), Tools = ToolCatalog.All,
        Caps = new MindCaps(true, true, Sahar.Core.Mind.Memory.MindVoice.Complementary),
    };

    private static MindMsg Chat(string text) => new() { T = "turn", Id = "t1", Source = "chat", Text = text };

    private void Streamed(string json) => _llm.Script.Enqueue((_, partial, _) =>
    {
        for (int i = 0; i < json.Length; i += 5) partial?.Invoke(json.Substring(i, Math.Min(5, json.Length - i)));
        return Task.FromResult(json);
    });

    private const string Promise = "تكرم، رح سكّرلك ياه هلق";

    [Fact]
    public async Task Bug19_NoWordShows_BeforeHisYes_ThenTheLineComes()
    {
        var io = new HeldIO();
        Streamed(Decision("""[{"tool":"app.close","args":{"app":"Spotify"},"why":"طلب"}]""", say: Promise));
        var run = new TurnRunner(_llm, new FakePrompts(), new FakeStore()).RunAsync(Chat("سكّري سبوتيفاي"), Hello(), io, default);
        await WaitFor(() => io.Of("call").Any());
        await Task.Delay(100);
        Assert.Empty(io.Of("partial"));   // the ask is open: nothing of «تكرم…» yet
        io.Answer(new MindMsg { T = "tool-result", Id = "t1", Call = 1, Ok = true, Text = "سكّرت Spotify" });
        await run;
        Assert.Equal(Promise, io.Final.Text);
        Assert.DoesNotContain(io.Sent.Take(io.SentBeforeReply), m => m.T is "partial" or "say");
    }

    [Fact]
    public async Task Bug18_HisNo_IsMaWafaqt_NotMaZabat()
    {
        var io = new HeldIO();
        Streamed(Decision("""[{"tool":"system.lock","args":{},"why":"طلب"}]""", say: "تكرم، رح اقفله"));
        var run = new TurnRunner(_llm, new FakePrompts(), new FakeStore()).RunAsync(Chat("اقفلي الجهاز"), Hello(), io, default);
        await WaitFor(() => io.Of("call").Any());
        io.Answer(new MindMsg { T = "answer", Id = "t1", Call = 1, Yes = false });
        await run;
        Assert.Equal("ما وافقت، تمام.", io.Final.Text);
        Assert.DoesNotContain("زبط", io.Final.Text);
        Assert.Empty(io.Of("partial"));
    }

    [Fact]
    public async Task Bug18_NoAnswerInTime_IsMaWafaqtToo()
    {
        var io = new HeldIO();
        Streamed(Decision("""[{"tool":"system.sleep","args":{},"why":"طلب"}]""", say: "تكرم"));
        await new TurnRunner(_llm, new FakePrompts(), new FakeStore()) { ReplyWait = TimeSpan.FromMilliseconds(200) }
            .RunAsync(Chat("نيّمي الجهاز"), Hello(), io, default);
        Assert.Equal("ما وافقت، تمام.", io.Final.Text);
        Assert.Equal(ToolTemplates.AskedNo, ToolTemplates.NoAnswer);
    }

    [Fact]
    public async Task Bug18_EngineRefusalLine_AsTheEngineSaysIt()
    {
        // The engine's own «لا» answer (an ask refused on screen) is a tool-result with asked-no: still the same line.
        var io = new HeldIO();
        Streamed(Decision("""[{"tool":"downloads.tidy","args":{},"why":"طلب"}]""", say: "تكرم"));
        var run = new TurnRunner(_llm, new FakePrompts(), new FakeStore()).RunAsync(Chat("رتبي التنزيلات"), Hello(), io, default);
        await WaitFor(() => io.Of("call").Any());
        io.Answer(new MindMsg { T = "tool-result", Id = "t1", Call = 1, Ok = false, Error = "asked-no", Text = ToolTemplates.AskedNo });
        await run;
        Assert.Equal("ما وافقت، تمام.", io.Final.Text);
    }

    [Fact]
    public async Task WordsWithoutActions_StillStream()
    {
        var io = new HeldIO();
        Streamed(Decision(say: "منيحة الحمدلله وإنت كيفك"));
        await new TurnRunner(_llm, new FakePrompts(), new FakeStore()).RunAsync(Chat("كيفك"), Hello(), io, default);
        Assert.NotEmpty(io.Of("partial"));
    }

    private static async Task WaitFor(Func<bool> cond)
    {
        for (int i = 0; i < 200 && !cond(); i++) await Task.Delay(10);
        Assert.True(cond());
    }
}
