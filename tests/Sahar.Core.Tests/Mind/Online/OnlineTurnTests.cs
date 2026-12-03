using Sahar.Core.Mind;
using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Settings;
using static Sahar.Core.Tests.Mind.Turn.TurnRunnerTests;

namespace Sahar.Core.Tests.Mind.Online;

/// <summary>0.17 Task 4: one plain-text streamed request per provider in the chain (spec §4, §7).</summary>
public sealed class OnlineTurnTests
{
    private readonly DateTimeOffset _now = new(2026, 11, 27, 20, 0, 0, TimeSpan.FromHours(3));
    private readonly MemBox _box = new();
    private readonly Dictionary<string, Queue<Func<Action<string>?, LlmReply>>> _script = [];
    private readonly List<(string Provider, LlmRequest Req)> _asked = [];
    private readonly List<TimeSpan> _waits = [];

    private void Say(string provider, params string[] words) => Q(provider).Enqueue(p =>
    {
        foreach (var w in words) p?.Invoke(w);
        return new LlmReply(string.Concat(words), 10, words.Length, TimeSpan.FromMilliseconds(5), TimeSpan.FromMilliseconds(20));
    });
    private void Fail(string provider, string code, RateInfo? rate = null, params string[] wordsFirst) => Q(provider).Enqueue(p =>
    {
        foreach (var w in wordsFirst) p?.Invoke(w);
        var e = new MindRuntimeException(code, "x");
        if (rate is not null) e.Data["rate"] = rate;
        throw e;
    });
    private Queue<Func<Action<string>?, LlmReply>> Q(string p) => _script.TryGetValue(p, out var q) ? q : _script[p] = new();

    private sealed class Scripted(OnlineTurnTests t, string id) : ILlm
    {
        public Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct)
        {
            t._asked.Add((id, request));
            return Task.FromResult(t.Q(id).Dequeue()(partial));
        }
    }

    private OnlineState State => _state ??= new OnlineState(_box, () => _now);
    private OnlineState? _state;
    private TurnHistory History => _history ??= new TurnHistory(_box, () => _now, () => 30);
    private TurnHistory? _history;

    private OnlineTurn Turn(Sahar.Core.Mind.Learn.LibraryContext? lib = null) => new((p, _) => new Scripted(this, p.Id), new FakePrompts(), new FakeStore(), State, History)
    {
        Delay = (d, _) => { _waits.Add(d); return Task.CompletedTask; },
        Library = lib ?? Sahar.Core.Mind.Learn.LibraryContext.None,
    };

    private static readonly MindMsg Hello = new() { T = "hello", Address = new MindAddress(Gender.Male, null) };
    private static MindMsg Line(string text) => new() { T = "turn", Id = "c1", Source = "chat", Window = true, Text = text };
    private static IReadOnlyList<(ProviderProfile, string)> Chain(params string[] ids) =>
        ids.Select(i => (i == "groq" ? ProviderProfiles.Groq() : ProviderProfiles.OpenRouter(), "key-" + i)).ToList();

    [Fact]
    public async Task Answers_StreamsCumulativeWords_SaysOnline_KeepsHistory()
    {
        Say("groq", "أهلين ", "يا ", "غالي");
        var io = new FakeIO();
        var r = await Turn().RunAsync(Line("مرحبا"), Hello, Chain("groq", "openrouter"), io, default);
        Assert.True(r.Answered);
        Assert.Equal("groq", r.Provider);
        Assert.Equal(["أهلين", "أهلين يا", "أهلين يا غالي"], io.Of("partial").Select(m => m.Text!.Trim()));
        Assert.All(io.Of("partial"), m => Assert.Equal("online", m.Brain));
        Assert.Equal("أهلين يا غالي", io.Final.Text);
        Assert.Equal("online", io.Final.Brain);
        Assert.True(io.Final.Final);
        Assert.Equal("مرحبا", History.Recent().Single().User);
        Assert.Equal("online", History.Recent().Single().Brain);
        Assert.Equal(1, State.Usage("groq").Used);
        Assert.Null(_asked[0].Req.JsonSchema);
        Assert.Equal(1500, _asked[0].Req.Sampling!.MaxTokens);
        Assert.StartsWith("PERSONA", _asked[0].Req.Messages[0].Content);
    }

    [Fact]
    public async Task Groq429Twice_ThenOpenRouter_AttemptsCounted_RetryAfterCapped()
    {
        Fail("groq", "quota", new RateInfo(null, null, 30));
        Fail("groq", "quota");
        Say("openrouter", "تمام");
        var io = new FakeIO();
        var r = await Turn().RunAsync(Line("سؤال"), Hello, Chain("groq", "openrouter"), io, default);
        Assert.Equal("openrouter", r.Provider);
        Assert.Equal(2, State.Usage("groq").Used);
        Assert.False(State.Exhausted("groq"));   // review C1: a 429 is a cooldown, not the day's end
        Assert.True(State.Cooling("groq"));
        Assert.Equal([TimeSpan.FromSeconds(3)], _waits);   // Retry-After 30 s capped at 3 s
    }

    [Fact]
    public async Task Groq403_RestsItAndIsToldOnce_OtherProviderAnswers()
    {
        Fail("groq", "blocked");
        Say("openrouter", "تمام");
        Say("openrouter", "تاني");
        var io = new FakeIO();
        var r = await Turn().RunAsync(Line("سؤال"), Hello, Chain("groq", "openrouter"), io, default);
        Assert.Equal("openrouter", r.Provider);
        var says = io.Of("say").ToList();   // the note comes BEFORE the final say (the engine drops one after its turn ended)
        Assert.Equal(2, says.Count);
        Assert.Equal((OnlineTurn.BlockedLine, "note", false), (says[0].Text, says[0].Kind, says[0].Final));
        Assert.True(says[1].Final);
        Assert.Equal("Groq محجوب من عندك بلا VPN، عم كمّل بغيره", OnlineTurn.BlockedLine);
        Assert.False(State.Usable("groq"));
        var again = await Turn().RunAsync(Line("سؤال"), Hello, Chain("groq", "openrouter"), new FakeIO(), default);
        Assert.Equal("openrouter", again.Provider);
        Assert.Single(again.Provider is null ? [] : new[] { again.Provider });
        Assert.Null(again.Note);   // told once; groq is not even asked
        Assert.Equal(1, State.Usage("groq").Used);
    }

    [Fact]
    public async Task OpenRouter429Daily_RestsUntilUtcMidnight_ToldOnce_LocalAnswers()
    {
        Fail("openrouter", "quota");
        Fail("openrouter", "quota");
        var r = await Turn().RunAsync(Line("سؤال"), Hello, Chain("openrouter"), new FakeIO(), default);
        Assert.False(r.Answered);
        Assert.Equal(OnlineTurn.QuotaLine, r.Note);
        Assert.Equal("خلصت حصة اليوم المجانية، عم كمّل من راسي", OnlineTurn.QuotaLine);
        Assert.False(State.Usable("openrouter"));
        var again = await Turn().RunAsync(Line("سؤال"), Hello, Chain("openrouter"), new FakeIO(), default);
        Assert.False(again.Answered);
        Assert.Null(again.Note);
    }

    [Fact]
    public async Task ExhaustedGroq_OpenRouterAnswers_QuotaLineToldOnce_BeforeTheAnswer()
    {
        State.Exhaust("groq");
        Say("openrouter", "تمام");
        Say("openrouter", "تاني");
        var io = new FakeIO();
        await Turn().RunAsync(Line("سؤال"), Hello, Chain("groq", "openrouter"), io, default);
        var says = io.Of("say").ToList();
        Assert.Equal(OnlineTurn.QuotaLine, says[0].Text);
        Assert.True(says[^1].Final);
        var io2 = new FakeIO();
        await Turn().RunAsync(Line("سؤال"), Hello, Chain("groq", "openrouter"), io2, default);
        Assert.Single(io2.Of("say"));   // told once a day
    }

    [Fact]
    public async Task Blocked_NotGroq_RestsSilently()
    {
        Fail("openrouter", "blocked");
        var io = new FakeIO();
        var r = await Turn().RunAsync(Line("سؤال"), Hello, Chain("openrouter"), io, default);
        Assert.Null(r.Note);
        Assert.False(State.Usable("openrouter"));
        Assert.True(State.TellOnce(OnlineErrors.Blocked));   // nothing was spent
    }

    [Fact]
    public async Task KeyBad_MarksOnlyThatProviderUnusable()
    {
        Fail("groq", "key-bad");
        Say("openrouter", "هلا");
        await Turn().RunAsync(Line("سؤال"), Hello, Chain("groq", "openrouter"), new FakeIO(), default);
        Assert.False(State.Usable("groq"));
        Assert.True(State.Usable("openrouter"));
    }

    [Fact]
    public async Task ServerError_RetriedOnceAfter800ms()
    {
        Fail("groq", "server");
        Say("groq", "هلا");
        var r = await Turn().RunAsync(Line("سؤال"), Hello, Chain("groq"), new FakeIO(), default);
        Assert.True(r.Answered);
        Assert.Equal([TimeSpan.FromMilliseconds(800)], _waits);
        Assert.Equal(2, State.Usage("groq").Used);
        Assert.False(State.Exhausted("groq"));
    }

    [Fact]
    public async Task KeyBad_NotRetried_NextProvider()
    {
        Fail("groq", "key-bad");
        Say("openrouter", "هلا");
        var r = await Turn().RunAsync(Line("سؤال"), Hello, Chain("groq", "openrouter"), new FakeIO(), default);
        Assert.Equal("openrouter", r.Provider);
        Assert.Empty(_waits);
    }

    [Fact]
    public async Task OnlineTurn_MidStreamError_FallsThroughAndRestartsWords()
    {
        Fail("groq", "stream-error", null, "نص ", "جواب");
        Say("openrouter", "جواب ", "كامل");
        var io = new FakeIO();
        await Turn().RunAsync(Line("سؤال"), Hello, Chain("groq", "openrouter"), io, default);
        var partials = io.Of("partial").Select(m => m.Text).ToList();
        Assert.Contains("", partials);   // the half answer is wiped before the next provider speaks
        Assert.Equal("جواب كامل", partials[^1]);
        Assert.Equal("جواب كامل", io.Final.Text);
        Assert.Single(io.Of("say"));
    }

    [Fact]
    public async Task OnlineTurn_AllOffline_FallsToLocal_NoSay()
    {
        Fail("groq", "offline");
        Fail("openrouter", "offline");
        var io = new FakeIO();
        var r = await Turn().RunAsync(Line("سؤال"), Hello, Chain("groq", "openrouter"), io, default);
        Assert.False(r.Answered);
        Assert.Equal(OnlineTurn.OfflineLine, r.Note);   // offline is not "the quota is out" (review I5: said once)
        Assert.Empty(io.Of("say"));
        Assert.Empty(History.Recent());
    }

    [Fact]
    public async Task AllExhausted_TellsOncePerDay()
    {
        State.Exhaust("groq");
        State.SetRemote("openrouter", 50, 50);
        var r1 = await Turn().RunAsync(Line("a"), Hello, Chain("groq", "openrouter"), new FakeIO(), default);
        Assert.Equal(OnlineTurn.ToldLine, r1.Note);
        var r2 = await Turn().RunAsync(Line("b"), Hello, Chain("groq", "openrouter"), new FakeIO(), default);
        Assert.Null(r2.Note);
        Assert.Empty(_asked);   // out providers are never asked
    }

    [Fact]
    public async Task Distress_FixedReply_NoRequest()
    {
        var io = new FakeIO();
        var r = await Turn().RunAsync(Line("CUE"), Hello, Chain("groq"), io, default);
        Assert.True(r.Answered);
        Assert.Empty(_asked);
        Assert.StartsWith("الرد الثابت", io.Final.Text);
        Assert.Equal("distress", io.Final.Mood);
    }

    [Fact]
    public async Task EmptyChain_NoRequest()
    {
        var r = await Turn().RunAsync(Line("x"), Hello, [], new FakeIO(), default);
        Assert.False(r.Answered);
        Assert.Empty(_asked);
    }

    [Fact]
    public async Task GroqHeaders_UpdateTheCount()
    {
        Q("groq").Enqueue(p => new LlmReply("x", 1, 1, TimeSpan.Zero, TimeSpan.Zero) { Rate = new RateInfo(900, 1000, null) });
        await Turn().RunAsync(Line("x"), Hello, Chain("groq"), new FakeIO(), default);
        Assert.Equal((100, (int?)1000), State.Usage("groq"));
    }

    [Fact]
    public async Task TransportErrorOutsideTheClient_IsOffline_NextProvider()
    {
        Q("groq").Enqueue(_ => throw new HttpRequestException(HttpRequestError.ConnectionError, "reset"));
        Q("openrouter").Enqueue(_ => throw new IOException("reset"));
        var io = new FakeIO();
        var r = await Turn().RunAsync(Line("x"), Hello, Chain("groq", "openrouter"), io, default);
        Assert.False(r.Answered);
        Assert.Equal("offline", r.LastError);
    }

    // 0.28 Task 7: a public source she studied, online — quoted, cited, its words never kept; his own file never sent.
    [Fact]
    public async Task Library_PublicCited_HisFileNeverSent()
    {
        var found = new Sahar.Core.Mind.Learn.Found(Sahar.Core.Mind.Learn.Source.New("web", "مقال القهوة", "https://a.test", false, _now), 0, "القهوة العربية بتنغلى خمس دقايق", null, 0.6);
        foreach (var his in new[] { false, true })
        {
            Say("openrouter", "القهوة العربية بتنغلى");
            var lib = new Sahar.Core.Mind.Learn.LibraryContext([found with { Source = found.Source with { His = his } }], null);
            var io = new FakeIO();
            await Turn(lib).RunAsync(Line("كيف القهوة"), Hello, Chain("openrouter"), io, default);
            Assert.Equal(!his, _asked[^1].Req.Messages[^1].Content.Contains("مقال القهوة"));
            Assert.Equal(!his, io.Final.Text!.Contains("📚 مقال القهوة"));
        }
        Assert.Contains(History.Recent(), h => h.Her == "جاوبتو من شي درستو: مقال القهوة");
    }
}
