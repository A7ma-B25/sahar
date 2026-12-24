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

    private static readonly string Entry = string.Join(' ', Enumerable.Repeat("كان نهاري حلو وهادي", 50)) + ".";   // 200 words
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
        day => actions ?? [new("1", T, "music.control", "شغّلت فيروز", ActSource.User, null, ActionOutcome.Done)],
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

    /// <summary>Bug 8 (owner 08/12): her page is written in parts. <see cref="Req"/> has a heart mark at 09:00 and
    /// the action at 21:30: morning, evening and the closing (no afternoon: nothing happened then), then the review.</summary>
    private static readonly string Joined = string.Join("\n\n", Entry, Entry, Entry);
    private static string?[] Parts(params string?[] after) => [JournalJson(Entry), JournalJson(Entry), JournalJson(Entry), .. after];
    private static string Prompt(LlmRequest r) => string.Join('\n', r.Messages.Select(m => m.Content));

    /// <summary>0.31 review I7: her own words are not «what you did» when she writes her diary.</summary>
    [Fact]
    public async Task HerOwnDecisions_AreNotInTheDiarysDay()
    {
        var llm = new Fake(this, TimeSpan.FromSeconds(1), Parts(ReviewJson));
        await Runner(llm, actions:
        [
            new("1", T, "timer.start", "مؤقت", ActSource.Self, null, ActionOutcome.Done),
            new("2", T, "own.line", "حكيتلك", ActSource.Self, "x", ActionOutcome.Done),
            new("3", T, "own.diary", "كتبت", ActSource.Self, "x", ActionOutcome.Done),
        ]).RunAsync(Req(), CancellationToken.None);
        var prompt = string.Join('\n', llm.Asked.Select(Prompt));
        Assert.Contains("حطيتلو مؤقت", prompt);
        Assert.DoesNotContain("own.", prompt);
        Assert.DoesNotContain("شغلة صغيرة", prompt);   // nor as an unnamed deed
    }

    /// <summary>1ج: a sentence says she did it, so only what was really done is told as done; the rest is in the counts.</summary>
    [Fact]
    public async Task WhatWasNotDone_IsNotToldAsDone()
    {
        var llm = new Fake(this, TimeSpan.FromSeconds(1), Parts(ReviewJson));
        await Runner(llm, actions:
        [
            new("1", T, "timer.start", "مؤقت", ActSource.User, null, ActionOutcome.Done),
            new("2", T, "app.close", "سكّرت", ActSource.User, null, ActionOutcome.AskedYes),
            new("3", T, "shelf.tidy", "رتّبت", ActSource.User, null, ActionOutcome.Undone),
            new("4", T, "note.save", "ما زبطت", ActSource.User, null, ActionOutcome.Failed),
            new("5", T, "web.open", "بفتح؟", ActSource.User, null, ActionOutcome.AskedNo),
            new("6", T, "text.type", "رفضت", ActSource.User, null, ActionOutcome.Refused),
            new("7", T, "system.lock", "بقفل؟", ActSource.User, null, ActionOutcome.Asked),
        ]).RunAsync(Req(), CancellationToken.None);
        var closing = Prompt(llm.Asked[2]);
        foreach (var done in new[] { "حطيتلو مؤقت", "سكّرتلو برنامج", "رتّبت رفّي" }) Assert.Contains(done, closing);
        foreach (var not in new[] { "ملاحظة", "صفحة", "كتبتلو", "قفلتلو" }) Assert.DoesNotContain(not, closing);
        Assert.Contains("failed 1, they said no 1, undone 1", closing);
    }

    /// <summary>1ج: a part that stops mid-sentence is written once more.</summary>
    [Fact]
    public async Task Runner_APartCutMidSentence_IsWrittenAgainOnce()
    {
        var llm = new Fake(this, TimeSpan.FromSeconds(5), JournalJson("الصبح كنت مبسوطة. وبعدين لما رجع حسّيت إنو"),
            JournalJson("الصبح كنت مبسوطة لأنو رجع لعندي."), JournalJson(Entry), JournalJson(Entry), ReviewJson);
        await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.Equal(5, llm.Calls);
        Assert.Equal("الصبح كنت مبسوطة لأنو رجع لعندي.\n\n" + Entry + "\n\n" + Entry, Journal().Day(Day)!.Entry);
        Assert.DoesNotContain(LifePrompt.RetryLine, Prompt(llm.Asked[1]));   // asked again plainly: she repeated nothing
        Assert.Contains(_log, l => l.Contains("cut"));
    }

    [Fact]
    public async Task Runner_CutTwice_KeepsItsWholeSentences_NeverLoops()
    {
        var llm = new Fake(this, TimeSpan.FromSeconds(5), JournalJson("الصبح كنت مبسوطة. وبعدين لما"), JournalJson("الصبح رجع لعندي وحكينا. قلي «شو؟» وأنا كنت"),
            JournalJson(Entry), JournalJson(Entry), ReviewJson);
        await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.Equal(5, llm.Calls);
        Assert.StartsWith("الصبح رجع لعندي وحكينا.\n\n", Journal().Day(Day)!.Entry);
    }

    /// <summary>1ج: the second answer takes the place of a cut one only when it is better: never a shorter cut, never a copy.</summary>
    [Theory]
    [InlineData("الصبح")]
    [InlineData("كتبت اليوم عن شي مختلف تماما وما بقي بالملخص.")]
    public async Task Runner_CutThenWorse_KeepsTheFirst(string second)
    {
        Journal().Write(Day.AddDays(-2), new JournalOut("كتبت اليوم عن شي مختلف تماما وما بقي بالملخص. " + Entry, "ملخص تاني", []), T.AddDays(-2), false);
        var llm = new Fake(this, TimeSpan.FromSeconds(5), JournalJson("الصبح كنت مبسوطة. رجع لعندي وحكينا. وبعدين لما"), JournalJson(second),
            Evening, Closing, ReviewJson);
        await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.Equal(5, llm.Calls);
        Assert.StartsWith("الصبح كنت مبسوطة. رجع لعندي وحكينا.\n\n", Journal().Day(Day)!.Entry);
    }

    [Fact]
    public async Task Runner_CutAndNoMinutesLeft_KeepsItsWholeSentences()
    {
        Journal().AddUsed(Day, 1199);
        var llm = new Fake(this, TimeSpan.FromSeconds(40), JournalJson("الصبح كنت مبسوطة. وبعدين لما"), ReviewJson);
        await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.Equal(1, llm.Calls);
        Assert.Equal("الصبح كنت مبسوطة.", Journal().Day(Day)!.Entry);
    }

    [Fact]
    public async Task LifeJob_Writes_ThePageInParts()
    {
        var llm = new Fake(this, TimeSpan.FromSeconds(40), Parts(ReviewJson));
        var r = await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.Equal("life-done", r.T);
        Assert.Equal("life-1", r.Id);
        Assert.Equal("journal", r.Op);
        Assert.True(r.Ok);
        Assert.Null(r.Error);
        Assert.Equal(["اسألو عن الغنية الجديدة", "ذكّرو يشرب مي"], JsonSerializer.Deserialize<string[]>(r.Text!)!);
        Assert.Equal((160, 20), Usage(r));
        var day = Journal().Day(Day)!;
        Assert.Equal(Joined, day.Entry);
        Assert.False(day.CatchUp);
        Assert.Equal("نهار هادي ومليان موسيقا", Journal().Summary(Day));
        Assert.Equal(4, llm.Calls);
        Assert.All(llm.Asked.Take(3), a => Assert.NotNull(a.JsonSchema));
        // morning: the 09:00 mark, not the 21:30 action; evening: the action; closing: the whole day and his chats
        Assert.Contains("morning", Prompt(llm.Asked[0]));
        Assert.Contains("فرح", Prompt(llm.Asked[0]));
        Assert.DoesNotContain("بالموسيقى", Prompt(llm.Asked[0]));
        Assert.Contains("evening", Prompt(llm.Asked[1]));
        Assert.Contains("تحكّمتلو بالموسيقى: 1", Prompt(llm.Asked[1]));
        Assert.DoesNotContain("امتحان", Prompt(llm.Asked[1]));
        Assert.Contains("tomorrow", Prompt(llm.Asked[2]));
        Assert.Contains("تحكّمتلو بالموسيقى: 1", Prompt(llm.Asked[2]));
        Assert.Contains("امتحان الرياضيات", Prompt(llm.Asked[2]));
        Assert.DoesNotContain(llm.Asked, a => Prompt(a).Contains("afternoon"));   // nothing happened then: no part invented
    }

    [Fact]
    public async Task LifeJob_CatchUp_DatedItsDay_ChargedToday()
    {
        _now = new DateTimeOffset(2026, 12, 11, 10, 0, 0, TimeSpan.FromHours(3));
        var llm = new Fake(this, TimeSpan.FromSeconds(30), Parts(ReviewJson));
        var r = await Runner(llm).RunAsync(Req(catchUp: true), CancellationToken.None);
        Assert.True(r.Ok);
        Assert.True(Journal().Day(Day)!.CatchUp);
        Assert.Equal(120, Journal().UsedOn(new DateOnly(2026, 12, 11)));
    }

    [Fact]
    public async Task LifeJob_BudgetRefuses()
    {
        Journal().AddUsed(Day, 1200);
        var llm = new Fake(this, TimeSpan.FromSeconds(1), Parts(ReviewJson));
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
    public async Task Runner_BudgetEndsMidPage_KeepsWhatSheWrote()
    {
        Journal().AddUsed(Day, 1150);
        var llm = new Fake(this, TimeSpan.FromSeconds(40), Parts(ReviewJson));
        var r = await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.True(r.Ok);
        Assert.Equal(2, llm.Calls);   // morning, evening; no closing and no review past her minutes
        Assert.Equal(Entry + "\n\n" + Entry, Journal().Day(Day)!.Entry);
    }

    [Fact]
    public async Task LifeJob_BadOutput_StoresNothingCountsTime()
    {
        var bad = "{\"entry\": \"broken";
        var llm = new Fake(this, TimeSpan.FromSeconds(50), bad, bad, bad, bad, bad, bad, ReviewJson);
        var r = await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.False(r.Ok);
        Assert.Equal("bad-output", r.Error);
        Assert.Null(Journal().Day(Day));
        Assert.Equal(300, Journal().UsedOn(Day));
        Assert.Equal(6, llm.Calls);   // each part tried twice; no review for a page that was not kept
    }

    [Fact]
    public async Task Runner_APartFailsTwice_ThePageKeepsTheOthers()
    {
        var bad = "not json";
        var llm = new Fake(this, TimeSpan.FromSeconds(5), JournalJson(Entry), bad, bad, JournalJson(Entry), ReviewJson);
        var r = await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.True(r.Ok);
        Assert.Equal(5, llm.Calls);
        Assert.Equal(Entry + "\n\n" + Entry, Journal().Day(Day)!.Entry);
        Assert.DoesNotContain(LifePrompt.RetryLine, Prompt(llm.Asked[2]));   // a broken answer is asked again plainly
    }

    [Fact]
    public async Task Runner_APartFailsOnce_TheRetryIsKept()
    {
        var llm = new Fake(this, TimeSpan.FromSeconds(5), "", JournalJson("الصبح كنت مبسوطة لأنو سلّم عليي بكير."), JournalJson(Entry), JournalJson(Entry), ReviewJson);
        await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.StartsWith("الصبح كنت مبسوطة", Journal().Day(Day)!.Entry);
    }

    [Fact]
    public async Task LifeJob_BadReview_KeepsThePage()
    {
        var llm = new Fake(this, TimeSpan.FromSeconds(10), Parts("not json"));
        var r = await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.True(r.Ok);
        Assert.Equal("[]", r.Text);
        Assert.Equal(Joined, Journal().Day(Day)!.Entry);
        Assert.Null(Journal().Summary(Day));
        Assert.Equal(40, Journal().UsedOn(Day));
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
        await Runner(new Fake(this, TimeSpan.FromSeconds(30), Parts(ReviewJson))).RunAsync(Req(), CancellationToken.None);
        Assert.Equal(1, _warmed);
        Assert.Equal(120, Journal().UsedOn(Day));
    }

    [Fact]
    public async Task LifeJob_CancelledDuringReview_KeepsThePage()
    {
        var llm = new Fake(this, TimeSpan.FromSeconds(20), Parts([null]));
        using var cts = new CancellationTokenSource();
        var run = Runner(llm).RunAsync(Req(), cts.Token);
        cts.Cancel();
        var r = await run;
        Assert.True(r.Ok);              // her good page is not thrown away for a summary
        Assert.Equal("[]", r.Text);
        Assert.Equal(Joined, Journal().Day(Day)!.Entry);
        Assert.Equal(80, Journal().UsedOn(Day));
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

    /// <summary>A chat mid-page: no half page is kept (the engine asks again later and she writes it whole).</summary>
    [Fact]
    public async Task LifeJob_CancelledMidPage_StoresNothing()
    {
        var llm = new Fake(this, TimeSpan.FromSeconds(25), [JournalJson(Entry), null]);
        using var cts = new CancellationTokenSource();
        var run = Runner(llm).RunAsync(Req(), cts.Token);
        cts.Cancel();
        var r = await run;
        Assert.Equal("cancelled", r.Error);
        Assert.Null(Journal().Day(Day));
        Assert.Equal(50, Journal().UsedOn(Day));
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
        var llm = new Fake(this, TimeSpan.FromSeconds(5), Parts(ReviewJson));
        await Runner(llm).RunAsync(Req(), CancellationToken.None);
        var all = string.Join('\n', llm.Asked.Select(Prompt));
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
        await Runner(new Fake(this, TimeSpan.FromSeconds(5), Parts(ReviewJson))).RunAsync(Req(), CancellationToken.None);
        await Runner(new Fake(this, TimeSpan.FromSeconds(5), "فخورة فيني لأنو خلّصنا الشغل سوا.")).RunAsync(Req("note"), CancellationToken.None);
        await Runner(new Fake(this, TimeSpan.FromSeconds(5), "{bad", "{bad", "{bad", "{bad", "{bad", "{bad")).RunAsync(Req(day: "2026-12-09"), CancellationToken.None);
        Assert.NotEmpty(_log);
        var all = string.Join('\n', _log);
        foreach (var word in new[] { "نهاري", "هادي", "الغنية", "مي", "فخورة", "الشغل", "Sami", "امتحان", "فيروز", "talked", "task.done" })
            Assert.DoesNotContain(word, all);
    }

    private static readonly string Repeated = "اليوم كنت مبسوطة كتير لأنو حكينا سوا عن الموسيقا.";
    private static readonly string Evening = JournalJson("بالمسا شغّلتلو فيروز وحسّيت إنو ارتاح شوي من الشغل.");
    private static readonly string Closing = JournalJson("بكرا بتمنى نحكي أكتر لأني بحب لما يضحك معي.");

    private void Yesterday() =>
        Journal().Write(Day.AddDays(-1), new JournalOut(Entry, Repeated, []), T.AddDays(-1), false);

    [Fact]
    public async Task Runner_Repeat_RetriesThePartOnce_ThenStores()
    {
        Yesterday();
        var llm = new Fake(this, TimeSpan.FromSeconds(5), JournalJson(Repeated), JournalJson("اليوم تعبت شوي بس خلصنا الشغل بنجاح سوا."), Evening, Closing, ReviewJson);
        var r = await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.True(r.Ok);
        Assert.Equal(5, llm.Calls);   // morning, its retry, evening, closing, review
        Assert.StartsWith("اليوم تعبت", Journal().Day(Day)!.Entry);
        Assert.Contains(Repeated, Prompt(llm.Asked[0]));   // she sees her last week
        Assert.Contains(LifePrompt.RetryLine, Prompt(llm.Asked[1]));
        Assert.DoesNotContain(LifePrompt.RetryLine, Prompt(llm.Asked[0]));
    }

    [Fact]
    public async Task Runner_Repeat_RetryAlsoRepeats_StoresTheSecond_NeverLoops()
    {
        Yesterday();
        var llm = new Fake(this, TimeSpan.FromSeconds(5), JournalJson(Repeated), JournalJson(Repeated + " تاني مرة."), Evening, Closing, ReviewJson);
        var r = await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.True(r.Ok);
        Assert.Equal(5, llm.Calls);
        Assert.StartsWith(Repeated + " تاني مرة.\n\n", Journal().Day(Day)!.Entry);
        Assert.DoesNotContain(Repeated, string.Join('\n', _log));   // counts only, never text
    }

    [Fact]
    public async Task Runner_RetryThrows_StoresTheFirst()
    {
        Yesterday();
        var llm = new Fake(this, TimeSpan.FromSeconds(5), JournalJson(Repeated), "THROW", Evening, Closing, ReviewJson);
        var r = await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.True(r.Ok);
        Assert.StartsWith(Repeated + "\n\n", Journal().Day(Day)!.Entry);
    }

    [Fact]
    public async Task Runner_RepeatOfAnOldEntryBody_Retries()
    {
        const string old = "كتبت اليوم عن شي مختلف تماما وما بقي بالملخص";
        Journal().Write(Day.AddDays(-2), new JournalOut(old + ". " + Entry, "ملخص تاني", []), T.AddDays(-2), false);
        var llm = new Fake(this, TimeSpan.FromSeconds(5), JournalJson(old), JournalJson("شي جديد كلياً هالمرة والله يا ريت."), Evening, Closing, ReviewJson);
        await Runner(llm).RunAsync(Req(), CancellationToken.None);
        Assert.Equal(5, llm.Calls);
        Assert.Contains(LifePrompt.RetryLine, Prompt(llm.Asked[1]));
    }
}
