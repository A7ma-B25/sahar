using System.Reflection;
using System.Text.Json;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Life;
using Sahar.Core.Mind.Log;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Mind.Life;

/// <summary>0.26 «دفتري» (spec §4.1–§4.2; Review Focus 2, 3): the Mind's life job, on her local brain only.</summary>
public sealed class LifeJobTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-lifejob-").FullName;
    private static readonly DateTimeOffset T = new(2026, 12, 10, 21, 30, 0, TimeSpan.FromHours(3));
    private static readonly DateOnly Day = new(2026, 12, 10);
    private DateTimeOffset _now = T;
    private readonly List<string> _log = [];
    private readonly List<string> _gistsAsked = [];
    private bool _learn = true;

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private static readonly string Entry = string.Join(' ', Enumerable.Repeat("كان نهاري حلو وهادي", 50));   // 200 words
    private static string JournalJson(string entry) => JsonSerializer.Serialize(new { entry });
    private const string ReviewJson = "{\"summary\":\"نهار هادي ومليان موسيقا\",\"ideas\":[\"اسألو عن الغنية الجديدة\",\"ذكّرو يشرب مي\"]}";

    /// <summary>Answers in order; each answer moves the fake clock by <paramref name="step"/>; a null answer waits for
    /// the token (a chat arriving mid-call).</summary>
    private sealed class Fake(LifeJobTests t, TimeSpan step, params string?[] answers) : ILlm
    {
        public int Calls;
        public List<LlmRequest> Asked = [];
        public async Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct)
        {
            Asked.Add(request);
            var a = answers[Calls++];
            t._now += step;
            if (a == "THROW") throw new MindRuntimeException("load-failed", "x");
            if (a is null) { await Task.Delay(Timeout.Infinite, ct); }
            return new LlmReply(a!, 10, 10, TimeSpan.Zero, step);
        }
    }

    private JournalStore Journal() => JournalStore.Open(Path.Combine(_dir, "life"), new TestKeyWrap());

    private int _warmed;

    private LifeRunner Runner(ILlm llm, int limit = 20, IReadOnlyList<ActionEntry>? actions = null) => new(
        llm, Journal(),
        day => actions ?? [new("1", T, "music.play", "شغّلت فيروز", ActSource.User, null, ActionOutcome.Done)],
        day => { _gistsAsked.Add(day.ToString()); return ["حكينا عن امتحان الرياضيات"]; },
        () => new LifeContext(limit, _learn, English: false, new MindAddress(Gender.Male, "Sami")),
        () => _now, () => 1, _log.Add)
    {
        // The model's load: 100 s on the fake clock, never charged (she was not thinking yet).
        Warm = _ => { _warmed++; _now += TimeSpan.FromSeconds(100); return Task.CompletedTask; },
    };

    private static MindMsg Req(string op = "journal", string? day = "2026-12-10", bool catchUp = false) => new()
    {
        T = "life", Id = "life-1", Op = op,
        Data = op == "note"
            ? "{\"day\":\"2026-12-10\",\"note\":{\"f\":\"pride\",\"ev\":\"task.done\"}}"
            : "{\"day\":\"" + day + "\",\"catchUp\":" + (catchUp ? "true" : "false") + ",\"heart\":[{\"at\":\"09:00:00\",\"f\":\"joy\",\"v\":0.8,\"ev\":\"talked\"}]}",
    };

    private static (int Used, int Limit) Usage(MindMsg r)
    {
        using var d = JsonDocument.Parse(r.Data!);
        return (d.RootElement.GetProperty("usedSeconds").GetInt32(), d.RootElement.GetProperty("limit").GetInt32());
    }

    /// <summary>0.31 review I7: her own words are not «what you did» when she writes her diary.</summary>
    [Fact]
    public async Task HerOwnDecisions_AreNotInTheDiarysDay()
    {
        var llm = new Fake(this, TimeSpan.FromSeconds(1), JournalJson(Entry), ReviewJson);
        await Runner(llm, actions:
        [
            new("1", T, "timer.start", "مؤقت", ActSource.Self, null, ActionOutcome.Done),
            new("2", T, "own.line", "حكيتلك", ActSource.Self, "x", ActionOutcome.Done),
            new("3", T, "own.diary", "كتبت", ActSource.Self, "x", ActionOutcome.Done),
        ]).RunAsync(Req(), CancellationToken.None);
        var prompt = string.Join('\n', llm.Asked.SelectMany(a => a.Messages).Select(m => m.Content));
        Assert.Contains("timer.start", prompt);
        Assert.DoesNotContain("own.", prompt);
    }

    [Fact]
    public async Task LifeJob_Writes()
    {
        var llm = new Fake(this, TimeSpan.FromSeconds(40), JournalJson(Entry), ReviewJson);
        var r = await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.Equal("life-done", r.T);
        Assert.Equal("life-1", r.Id);
        Assert.Equal("journal", r.Op);
        Assert.True(r.Ok);
        Assert.Null(r.Error);
        Assert.Equal(["اسألو عن الغنية الجديدة", "ذكّرو يشرب مي"], JsonSerializer.Deserialize<string[]>(r.Text!)!);
        Assert.Equal((80, 20), Usage(r));
        var day = Journal().Day(Day)!;
        Assert.Equal(Entry, day.Entry);
        Assert.False(day.CatchUp);
        Assert.Equal("نهار هادي ومليان موسيقا", Journal().Summary(Day));
        Assert.Equal(80, Journal().UsedOn(Day));
        Assert.Equal(2, llm.Calls);
        Assert.NotNull(llm.Asked[0].JsonSchema);
        var prompt = string.Join('\n', llm.Asked[0].Messages.Select(m => m.Content));
        Assert.Contains("music.play: 1", prompt);
        Assert.Contains("فرح", prompt);
        Assert.Contains("امتحان الرياضيات", prompt);
    }

    [Fact]
    public async Task LifeJob_CatchUp_DatedItsDay_ChargedToday()
    {
        _now = new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.FromHours(3));
        var llm = new Fake(this, TimeSpan.FromSeconds(30), JournalJson(Entry), ReviewJson);
        var r = await Runner(llm).RunAsync(Req(catchUp: true), CancellationToken.None);
        Assert.True(r.Ok);
        Assert.True(Journal().Day(Day)!.CatchUp);
        Assert.Equal(60, Journal().UsedOn(new DateOnly(2026, 12, 11)));
    }

    [Fact]
    public async Task LifeJob_BudgetRefuses()
    {
        Journal().AddUsed(Day, 1200);
        var llm = new Fake(this, TimeSpan.FromSeconds(1), JournalJson(Entry), ReviewJson);
        var r = await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.False(r.Ok);
        Assert.Equal("budget", r.Error);
        Assert.Equal(0, llm.Calls);
        Assert.Equal((1200, 20), Usage(r));
        var off = await Runner(llm, limit: 0).RunAsync(Req(), CancellationToken.None);
        Assert.Equal("budget", off.Error);
        Assert.Equal(0, llm.Calls);
    }

    [Fact]
    public async Task LifeJob_BadOutput_StoresNothingCountsTime()
    {
        var llm = new Fake(this, TimeSpan.FromSeconds(50), "{\"entry\": \"broken", ReviewJson);
        var r = await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.False(r.Ok);
        Assert.Equal("bad-output", r.Error);
        Assert.Null(Journal().Day(Day));
        Assert.Equal(50, Journal().UsedOn(Day));
        Assert.Equal(1, llm.Calls);   // no review for a page that was not kept
    }

    [Fact]
    public async Task LifeJob_BadReview_KeepsThePage()
    {
        var llm = new Fake(this, TimeSpan.FromSeconds(10), JournalJson(Entry), "not json");
        var r = await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.True(r.Ok);
        Assert.Equal("[]", r.Text);
        Assert.Equal(Entry, Journal().Day(Day)!.Entry);
        Assert.Null(Journal().Summary(Day));
        Assert.Equal(20, Journal().UsedOn(Day));
    }

    [Fact]
    public async Task LifeJob_BudgetRefusesBeforeTheModelLoads()
    {
        Journal().AddUsed(Day, 1200);
        await Runner(new Fake(this, TimeSpan.FromSeconds(1), JournalJson(Entry), ReviewJson)).RunAsync(Req(), CancellationToken.None);
        Assert.Equal(0, _warmed);   // a refused job never loads her brain
    }

    [Fact]
    public async Task LifeJob_LoadTimeIsNotCharged()
    {
        await Runner(new Fake(this, TimeSpan.FromSeconds(30), JournalJson(Entry), ReviewJson)).RunAsync(Req(), CancellationToken.None);
        Assert.Equal(1, _warmed);
        Assert.Equal(60, Journal().UsedOn(Day));
    }

    [Fact]
    public async Task LifeJob_CancelledDuringReview_KeepsThePage()
    {
        var llm = new Fake(this, TimeSpan.FromSeconds(20), [JournalJson(Entry), null]);
        using var cts = new CancellationTokenSource();
        var run = Runner(llm).RunAsync(Req(), cts.Token);
        cts.Cancel();
        var r = await run;
        Assert.True(r.Ok);              // her good page is not thrown away for a summary
        Assert.Equal("[]", r.Text);
        Assert.Equal(Entry, Journal().Day(Day)!.Entry);
        Assert.Equal(40, Journal().UsedOn(Day));
    }

    [Fact]
    public async Task LifeJob_CancelledByChat()
    {
        var llm = new Fake(this, TimeSpan.FromSeconds(25), [null]);
        using var cts = new CancellationTokenSource();
        var run = Runner(llm).RunAsync(Req(), cts.Token);
        cts.Cancel();
        var r = await run;
        Assert.False(r.Ok);
        Assert.Equal("cancelled", r.Error);
        Assert.Null(Journal().Day(Day));
        Assert.Equal(25, Journal().UsedOn(Day));
    }

    [Fact]
    public void LifeJob_NeverOnline()
    {
        var ctor = Assert.Single(typeof(LifeRunner).GetConstructors());
        Assert.Single(ctor.GetParameters(), p => p.ParameterType == typeof(ILlm));
        foreach (var f in typeof(LifeRunner).GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static))
        {
            Assert.DoesNotContain("Online", f.FieldType.FullName!, StringComparison.Ordinal);
            Assert.DoesNotContain("Http", f.FieldType.FullName!, StringComparison.Ordinal);
        }
        foreach (var p in ctor.GetParameters())
        {
            Assert.DoesNotContain("Online", p.ParameterType.FullName!, StringComparison.Ordinal);
            Assert.DoesNotContain("Http", p.ParameterType.FullName!, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task LifeJob_NoChatsWhenLearningOff()
    {
        _learn = false;
        var llm = new Fake(this, TimeSpan.FromSeconds(5), JournalJson(Entry), ReviewJson);
        await Runner(llm).RunAsync(Req(), CancellationToken.None);
        var all = string.Join('\n', llm.Asked.SelectMany(a => a.Messages).Select(m => m.Content));
        Assert.DoesNotContain("امتحان", all);
        Assert.DoesNotContain(LifePrompt.ChatsHeader, all);
        Assert.Empty(_gistsAsked);   // his chats are never even read
    }

    [Fact]
    public async Task LifeJob_Note()
    {
        var llm = new Fake(this, TimeSpan.FromSeconds(6), "فخورة فيني لأنو خلّصنا الشغل سوا.");
        var r = await Runner(llm).RunAsync(Req("note"), CancellationToken.None);
        Assert.True(r.Ok);
        Assert.Null(r.Text);
        Assert.Equal(["فخورة فيني لأنو خلّصنا الشغل سوا."], Journal().Day(Day)!.Notes.Select(n => n.Text));
        Assert.Equal(6, Journal().UsedOn(Day));
        Assert.Contains("فخر", string.Join('\n', llm.Asked[0].Messages.Select(m => m.Content)));
    }

    [Fact]
    public async Task LifeJob_LogsNoText()
    {
        await Runner(new Fake(this, TimeSpan.FromSeconds(5), JournalJson(Entry), ReviewJson)).RunAsync(Req(), CancellationToken.None);
        await Runner(new Fake(this, TimeSpan.FromSeconds(5), "فخورة فيني لأنو خلّصنا الشغل سوا.")).RunAsync(Req("note"), CancellationToken.None);
        await Runner(new Fake(this, TimeSpan.FromSeconds(5), "{bad")).RunAsync(Req(day: "2026-12-09"), CancellationToken.None);
        Assert.NotEmpty(_log);
        var all = string.Join('\n', _log);
        foreach (var word in new[] { "نهاري", "هادي", "الغنية", "مي", "فخورة", "الشغل", "Sami", "امتحان", "فيروز", "talked", "task.done" })
            Assert.DoesNotContain(word, all);
    }

    private static readonly string Repeated = "اليوم كنت مبسوطة كتير لأنو حكينا سوا عن الموسيقا";
    private static string Page(string sentence) => sentence + ". " + Entry;

    private void Yesterday() =>
        Journal().Write(Day.AddDays(-1), new JournalOut(Entry, Repeated + ".", []), T.AddDays(-1), false);

    [Fact]
    public async Task Runner_Repeat_RetriesOnce_ThenStores()
    {
        Yesterday();
        var llm = new Fake(this, TimeSpan.FromSeconds(5), JournalJson(Page(Repeated)), JournalJson(Page("اليوم تعبت شوي بس خلصنا الشغل بنجاح")), ReviewJson);
        var r = await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.True(r.Ok);
        Assert.Equal(3, llm.Calls);   // page, retry, review
        Assert.StartsWith("اليوم تعبت", Journal().Day(Day)!.Entry);
        Assert.Contains(Repeated, string.Join('\n', llm.Asked[0].Messages.Select(m => m.Content)));   // she sees her last week
    }

    [Fact]
    public async Task Runner_Repeat_RetryAlsoRepeats_StoresTheSecond_NeverLoops()
    {
        Yesterday();
        var llm = new Fake(this, TimeSpan.FromSeconds(5), JournalJson(Page(Repeated)), JournalJson(Page(Repeated) + " تاني"), ReviewJson);
        var r = await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.True(r.Ok);
        Assert.Equal(3, llm.Calls);
        Assert.EndsWith("تاني", Journal().Day(Day)!.Entry);
        Assert.DoesNotContain(Repeated, string.Join('\n', _log));   // counts only, never text
    }

    [Fact]
    public async Task Runner_RetryThrows_StoresTheFirst()
    {
        Yesterday();
        var llm = new Fake(this, TimeSpan.FromSeconds(5), JournalJson(Page(Repeated)), "THROW", ReviewJson);
        var r = await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.True(r.Ok);
        Assert.StartsWith(Repeated, Journal().Day(Day)!.Entry);
    }

    [Fact]
    public async Task Runner_RetryCancelled_StoresTheFirst()
    {
        Yesterday();
        var llm = new Fake(this, TimeSpan.FromSeconds(5), JournalJson(Page(Repeated)), null, ReviewJson);
        using var cts = new CancellationTokenSource();
        var run = Runner(llm).RunAsync(Req(), cts.Token);
        cts.Cancel();
        var r = await run;
        Assert.True(r.Ok);   // like the review block: her good page is not thrown away
        Assert.StartsWith(Repeated, Journal().Day(Day)!.Entry);
    }

    [Fact]
    public async Task Runner_RepeatOfAnOldEntryBody_Retries()
    {
        const string old = "كتبت اليوم عن شي مختلف تماما وما بقي بالملخص";
        Journal().Write(Day.AddDays(-2), new JournalOut(old + ". " + Entry, "ملخص تاني", []), T.AddDays(-2), false);
        var llm = new Fake(this, TimeSpan.FromSeconds(5), JournalJson(Page(old)), JournalJson(Page("شي جديد كلياً هالمرة والله")), ReviewJson);
        await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.Equal(3, llm.Calls);
        Assert.Contains(LifePrompt.RetryLine, string.Join(" ", llm.Asked[1].Messages.Select(m => m.Content)));
        Assert.DoesNotContain(LifePrompt.RetryLine, string.Join(" ", llm.Asked[0].Messages.Select(m => m.Content)));
    }
}
