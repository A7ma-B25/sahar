using System.Collections.Concurrent;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Nucleus;
using Sahar.Core.Teams;

namespace Sahar.Core.Tests.Nucleus;

/// <summary>«القلب» end to end over a real sealed book, with fake jobs and a scripted brain: planned, asked once, worked, made, checked, told.</summary>
public sealed class CoreRunnerTests : IDisposable
{
    private const string Job = "بدي مقارنة بين 2 مشاريع سنجابميك مع السعر";
    private static readonly DateTimeOffset Now = new(2026, 12, 26, 21, 0, 0, TimeSpan.Zero);
    private const string PlanReply = """{"title":"مقارنة","asks":["مشاريع أول","مشاريع تاني"],"make":"مقارنة مع السعر","table":true,"count":2}""";
    private static string File(int rows) => """{"summary":[{"text":"لقينا مشاريع","from":["1-1"]}],"table":{"columns":["السعر"],"rows":[""" +
        string.Join(",", Enumerable.Range(1, rows).Select(i => $$"""{"name":"مشروع {{(char)('أ' + i)}}","from":["1-1"],"cells":[{"column":"السعر","text":"مجاني","from":["1-1"]}]}""")) +
        """]},"conclusion":{"text":"الأول أحسن","from":["1-1"]},"missing":[]}""";
    private const string NothingMissing = """{"parts":[{"his":"السعر","answer":"مجاني"}]}""";

    private readonly string _root = Directory.CreateTempSubdirectory("sahar-core-").FullName;
    private readonly ConcurrentDictionary<string, Job> _jobs = new();
    private readonly List<string> _started = [], _stopped = [], _logs = [];
    private readonly List<bool> _leaves = [];
    private readonly List<CoreEvent> _told = [];
    private readonly List<TeamReport> _written = [];
    private readonly Dictionary<string, bool> _pending = [];
    private int _moved;
    private readonly List<LlmRequest> _asked = [];
    private readonly Queue<string?> _replies = new();
    private Func<Task> _beforeReply = () => Task.CompletedTask;
    private bool _deaf;   // her brain does not hear a cancel (its answer was on the way)

    public void Dispose() { try { Directory.Delete(_root, recursive: true); } catch (IOException) { } }

    private CoreBook Book() => new(new SecretBox(Path.Combine(_root, "jobs"), new TestKeyWrap()));

    private CoreRunner Runner(string? fileName = "2026-12-26 2100.html") => new(Book(), (ask, online) =>
        {
            var id = $"job{_started.Count + 1}";
            _started.Add(ask);
            _leaves.Add(online);
            _jobs[id] = new Job(id, JobRunner.TeamType, ask, 10, 1, JobState.Queued, null, null, null, 0, 0, 0, Now, null, null, JobProposal.Research, null, null, null, Staff: 1);
            return id;
        }, id => { _stopped.Add(id); if (_jobs.TryGetValue(id, out var j) && JobsPending.Open(j.State)) _jobs[id] = j with { State = JobState.Stopped }; },
        id => _jobs.GetValueOrDefault(id), _ => Task.FromResult<ILlm?>(new Brain(this)), (_, r) => { _written.Add(r); return fileName; }, e => _told.Add(e), () => Now)
    {
        Recall = (_, _) => Task.FromResult<IReadOnlyList<string>>(["قال: بيشتغل على ويندوز"]),
        Log = _logs.Add,
        Pending = (id, open) => _pending[id] = open,
        Moved = () => _moved++,
    };

    private sealed class Brain(CoreRunnerTests t) : ILlm
    {
        public async Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct)
        {
            t._asked.Add(request);
            await t._beforeReply();
            if (!t._deaf) ct.ThrowIfCancellationRequested();
            return new LlmReply(t._replies.Count > 0 ? t._replies.Dequeue() ?? "" : "", 0, 0, default, default);
        }
    }

    private void Ready(string id, SourceCheck check = SourceCheck.Verified) => _jobs[id] = _jobs[id] with
    {
        State = JobState.Ready,
        Verified = new VerifiedReport([new VerifiedOption(new ReportOption("o", "عنوان", "مشروع مجاني", [], [], [new ReportSource("https://a.org/p", "اقتباس")]), [check], check == SourceCheck.Verified)], null, null, []),
    };

    private async Task<(CoreRunner R, string Id)> AskedAsync(params string?[] replies)
    {
        foreach (var x in replies) _replies.Enqueue(x);
        var r = Runner();
        var t = r.Take(Job);
        Assert.Equal("ok", t.Code);
        await r.PlanAsync(t.RunId!, default);
        return (r, t.RunId!);
    }

    private CoreRun Run(string id) => Book().Read()!.Single(x => x.Id == id);

    private async Task<string> WorkedAsync(params string?[] replies)
    {
        var (r, id) = await AskedAsync([PlanReply, .. replies]);
        await r.GoAsync(id, Run(id).Print!, default);
        Ready("job1");
        await r.JobChangedAsync(_jobs["job1"], default);
        Assert.Equal(CoreState.Working, Run(id).State);   // the other one is still out
        Ready("job2");
        await r.JobChangedAsync(_jobs["job2"], default);
        return id;
    }

    [Fact]
    public async Task NothingLeavesHisPc_BeforeHisYes()
    {
        var (_, id) = await AskedAsync(PlanReply);
        Assert.Empty(_started);
        Assert.Equal(CoreState.Asking, Run(id).State);
        var ask = Assert.Single(_told);
        Assert.Equal(("ask", id), (ask.Op, ask.RunId));
        Assert.Equal(["مشاريع أول", "مشاريع تاني"], ask.Plan!.Asks);
        Assert.Equal(Run(id).Print, ask.Print);
        Assert.DoesNotContain("قال: بيشتغل على ويندوز", Assert.Single(_asked).Messages[1].Content);   // his words needed nothing of him: nothing of him is near a question
    }

    [Fact]
    public async Task HisWordsNeedHim_ThePlannerIsReminded_Once()
    {
        const string knowing = """{"him":"مشاريع سنجابميك","title":"أول","asks":["x"],"make":"b","table":false,"count":0}""";
        var (_, id) = await AskedAsync(knowing, PlanReply);
        Assert.Equal(2, _asked.Count);
        Assert.DoesNotContain("بيشتغل على ويندوز", _asked[0].Messages[1].Content);
        Assert.Contains("قال: بيشتغل على ويندوز", _asked[1].Messages[1].Content);
        Assert.Equal(["مشاريع أول", "مشاريع تاني"], Run(id).Plan!.Asks);
    }

    /// <summary>His words that need knowing him reach the challenger, also after the second plan: no second file, no line about them.</summary>
    [Fact]
    public async Task WordsThatNeedHim_AreNeverMissingFromHisFile()
    {
        var (r, id) = await AskedAsync("""{"him":"مشاريع سنجابميك","title":"أول","asks":["x"],"make":"b","table":false,"count":0}""", PlanReply);
        await r.GoAsync(id, Run(id).Print!, default);
        Ready("job1");
        Ready("job2");
        foreach (var x in new[] { File(2), """{"parts":[{"his":"مشاريع سنجابميك","answer":""}]}""" }) _replies.Enqueue(x);
        await r.JobChangedAsync(_jobs["job2"], default);
        Assert.Equal(4, _asked.Count);   // two plans, the maker, the challenger: nothing to mend
        Assert.DoesNotContain(Assert.Single(_written).Missing, x => x.Contains("سنجابميك"));
    }

    [Fact]
    public async Task TheSecondPlanIsNoPlan_TheFirstStands()
    {
        var (_, id) = await AskedAsync("""{"him":"مشاريع سنجابميك","title":"أول","asks":["x"],"make":"b","table":false,"count":0}""", null);
        Assert.Equal(["x"], Run(id).Plan!.Asks);
    }

    [Fact]
    public async Task HisYes_ToExactlyThisPlan_SendsTheQuestions()
    {
        var (r, id) = await AskedAsync(PlanReply);
        await r.GoAsync(id, "another print", default);
        Assert.Empty(_started);
        await r.GoAsync(id, Run(id).Print!, default);
        Assert.Equal(["مشاريع أول", "مشاريع تاني"], _started);
        Assert.All(_leaves, Assert.True);   // the card said they go online
        await r.GoAsync(id, Run(id).Print!, default);   // a second press
        Assert.Equal(2, _started.Count);
    }

    [Fact]
    public async Task HisNo_EndsIt()
    {
        var (r, id) = await AskedAsync(PlanReply);
        r.Refuse(id);
        Assert.Equal(CoreState.Refused, Run(id).State);
        await r.GoAsync(id, Run(id).Print!, default);
        Assert.Empty(_started);
        Assert.Equal("ok", r.Take("شغلة تانية").Code);
    }

    [Fact]
    public async Task TheWholeWay_OneFile_AndHerLine()
    {
        var id = await WorkedAsync(File(2), NothingMissing);
        Assert.Equal(CoreState.Done, Run(id).State);
        Assert.Equal(2, Assert.Single(_written).Table!.Rows.Count);
        var end = _told[^1];
        Assert.Equal(("ready", id, "2026-12-26 2100.html"), (end.Op, end.RunId, end.File));
        Assert.Equal(["لقينا مشاريع"], end.Summary);
        Assert.Equal(3, _asked.Count);   // plan, make, check: no repair when nothing is wrong
        Assert.DoesNotContain(_logs, l => l.Contains("سنجابميك") || l.Contains("مشاريع") || l.Contains("2026-12-26 2100"));
    }

    [Fact]
    public async Task TheChallengerCatchesSomething_TheMakerTriesOnce()
    {
        await WorkedAsync(File(1), NothingMissing, File(2));   // he asked for two
        Assert.Contains("طلب 2", _asked[3].Messages[1].Content);
        Assert.Equal(2, Assert.Single(_written).Table!.Rows.Count);
        Assert.Contains(_logs, l => l == "core: challenger caught=1 left=0");
        Assert.Equal((1, 0), (_told[^1].Caught, _told[^1].Left));
    }

    [Fact]
    public async Task WhatStaysMissing_IsToldToHim_AndAWorseSecondFileIsNotTaken()
    {
        await WorkedAsync(File(1), """{"parts":[{"his":"مشاريع سنجابميك","answer":""}]}""", null);   // the repair gave nothing
        var r = Assert.Single(_written);
        Assert.Single(r.Table!.Rows);
        Assert.Contains(r.Missing, x => x.Contains("مشاريع سنجابميك"));
        Assert.Contains(r.Missing, x => x.Contains("طلبت 2"));
        Assert.Equal(2, _told[^1].Left);
    }

    /// <summary>His real brain, 27/12: it called «السعر» missing with the prices in the table; that cost a second writing and a line that was not true.</summary>
    [Fact]
    public async Task WhatStandsInTheFile_IsNotCalledMissing()
    {
        await WorkedAsync(File(2), """{"parts":[{"his":"السعر","answer":""},{"his":"2 مشاريع سنجابميك","answer":"لقينا مشاريع: الأول، مجاني"}]}""");
        Assert.Equal((0, 0), (_told[^1].Caught, _told[^1].Left));
        Assert.Equal(3, _asked.Count);
    }

    /// <summary>Review 27/12: nothing was mended, so nothing is called mended.</summary>
    [Fact]
    public async Task NothingMended_NothingIsCalledMended()
    {
        await WorkedAsync(File(2), """{"parts":[{"his":"مع السعر","answer":""}]}""", null);
        Assert.Equal((1, 1), (_told[^1].Caught, _told[^1].Left));
        Assert.Contains(Assert.Single(_written).Missing, x => x.Contains("السعر"));
    }

    [Fact]
    public async Task NothingChecked_NoFile_NoInventedTable()
    {
        var (r, id) = await AskedAsync(PlanReply);
        await r.GoAsync(id, Run(id).Print!, default);
        Ready("job1", SourceCheck.Unreachable);
        _jobs["job2"] = _jobs["job2"] with { State = JobState.Failed, Error = "timeout" };
        await r.JobChangedAsync(_jobs["job1"], default);
        Assert.Empty(_written);
        Assert.Equal((CoreState.Failed, "nothing"), (Run(id).State, Run(id).Code));
        Assert.Equal(("failed", "nothing"), (_told[^1].Op, _told[^1].Code));
        Assert.Single(_asked);   // the maker is not even asked
    }

    [Fact]
    public async Task HerBrainDoesNotAnswer_TheCheckedClaimsStillReachHim()
    {
        await WorkedAsync(null, null, null);
        Assert.False(Assert.Single(_written).Composed);
        Assert.Equal("ready", _told[^1].Op);
    }

    [Fact]
    public async Task Stopped_InTheMiddle_WritesNothing()
    {
        var (r, id) = await AskedAsync(PlanReply, File(2), NothingMissing);
        await r.GoAsync(id, Run(id).Print!, default);
        Ready("job1");
        Ready("job2");
        _beforeReply = () => { r.Stop(id); return Task.CompletedTask; };
        await r.JobChangedAsync(_jobs["job2"], default);
        Assert.Equal(CoreState.Stopped, Run(id).State);
        Assert.Empty(_written);
        Assert.Equal("stopped", _told[^1].Op);
    }

    [Fact]
    public async Task HisStop_AsTheLastAnswerArrives_StillWritesNothing()
    {
        var (r, id) = await AskedAsync(PlanReply, File(2), NothingMissing);
        await r.GoAsync(id, Run(id).Print!, default);
        Ready("job1");
        Ready("job2");
        _deaf = true;
        _beforeReply = () => { if (_asked.Count == 3) r.Stop(id); return Task.CompletedTask; };   // while the challenger answers
        await r.JobChangedAsync(_jobs["job2"], default);
        Assert.Equal(CoreState.Stopped, Run(id).State);
        Assert.Empty(_written);
        Assert.DoesNotContain(_told, e => e.Op == "ready");
    }

    [Fact]
    public async Task ASecondFileWithMoreWrongInIt_IsNotTaken()
    {
        await WorkedAsync(File(1), NothingMissing, """{"summary":[{"text":"بلا جدول وبلا مصدر","from":[]}],"table":{"columns":[],"rows":[]},"conclusion":{"text":"","from":[]},"missing":[]}""");
        Assert.Single(Assert.Single(_written).Table!.Rows);
    }

    [Theory]
    [InlineData(CoreState.Planning)]
    [InlineData(CoreState.Asking)]
    [InlineData(CoreState.Working)]
    [InlineData(CoreState.Making)]
    public async Task ClosedAndOpenedAgain_ItGoesOn_Once(CoreState at)
    {
        foreach (var x in new[] { PlanReply, File(2), NothingMissing }) _replies.Enqueue(x);
        var r = Runner();
        var id = r.Take(Job).RunId!;
        if (at > CoreState.Planning) await r.PlanAsync(id, default);
        if (at > CoreState.Asking) await r.GoAsync(id, Run(id).Print!, default);
        if (at > CoreState.Working)
        {
            Ready("job1");
            Ready("job2");
            _beforeReply = () => throw new OperationCanceledException();   // the laptop went off while the maker wrote
            using var gone = new CancellationTokenSource();
            gone.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => r.JobChangedAsync(_jobs["job2"], gone.Token));
            Assert.Equal(CoreState.Making, Run(id).State);
            _beforeReply = () => Task.CompletedTask;
        }
        var next = Runner();
        await next.ResumeAsync(default);
        if (at <= CoreState.Asking) { Assert.Equal("ask", _told[^1].Op); await next.GoAsync(id, Run(id).Print!, default); }
        if (at <= CoreState.Working) { Ready("job1"); Ready("job2"); await next.JobChangedAsync(_jobs["job2"], default); }
        Assert.Equal(CoreState.Done, Run(id).State);
        Assert.Equal(2, _started.Count);
        Assert.Single(_written);
    }

    [Fact]
    public async Task OneJobAtATime()
    {
        var (r, id) = await AskedAsync(PlanReply);
        Assert.Equal("asking", r.Take("شغلة تانية").Code);   // it waits for his own answer: she says that, not «we are working»
        await r.GoAsync(id, Run(id).Print!, default);
        Assert.Equal("busy", r.Take("شغلة تانية").Code);
    }

    /// <summary>Review 27/12: her Mind wakes on his yes, so the resume and the yes run together; and a resume finds a run whose questions are half out.</summary>
    [Fact]
    public async Task HisYes_AndAResume_AtOnce_SendEachQuestionOnce()
    {
        for (int n = 0; n < 30; n++)
        {
            _started.Clear();
            var (r, id) = await AskedAsync(PlanReply);
            var print = Run(id).Print!;
            using var gate = new Barrier(2);
            await Task.WhenAll(Task.Run(() => { gate.SignalAndWait(); return r.GoAsync(id, print, default); }), Task.Run(() => { gate.SignalAndWait(); return r.ResumeAsync(default); }));
            Assert.Equal(2, _started.Count);
            r.Stop(id);
        }
    }

    /// <summary>The marker that wakes her after a restart: there while the seven have work, not while the plan waits for him.</summary>
    [Fact]
    public async Task WorkLeft_IsMarked_SoAClosedLaptopGoesOn()
    {
        foreach (var x in new[] { PlanReply, File(2), NothingMissing }) _replies.Enqueue(x);
        var r = Runner();
        var id = r.Take(Job).RunId!;
        Assert.True(_pending[id]);
        await r.PlanAsync(id, default);
        Assert.False(_pending[id]);
        await r.GoAsync(id, Run(id).Print!, default);
        Assert.True(_pending[id]);
        _pending.Clear();   // the laptop was closed: the marker is counted anew at her start
        _moved = 0;
        var next = Runner();
        await next.ResumeAsync(default);
        Assert.True(_pending[id]);
        Assert.True(_moved > 0);   // and the live line comes back, with its «وقّف»
        Ready("job1");
        Ready("job2");
        await next.JobChangedAsync(_jobs["job2"], default);
        Assert.False(_pending[id]);
    }

    /// <summary>The whole work is not lost because the disk is full: he gets the short answer, and is told.</summary>
    [Fact]
    public async Task AFileThatCannotBeWritten_StillBringsTheAnswer()
    {
        foreach (var x in new[] { PlanReply, File(2), NothingMissing }) _replies.Enqueue(x);
        var r = Runner(fileName: null);
        var id = r.Take(Job).RunId!;
        await r.PlanAsync(id, default);
        await r.GoAsync(id, Run(id).Print!, default);
        Ready("job1");
        Ready("job2");
        await r.JobChangedAsync(_jobs["job2"], default);
        Assert.Equal((CoreState.Done, "file"), (Run(id).State, Run(id).Code));
        Assert.Equal(("ready", null), (_told[^1].Op, _told[^1].File));
        Assert.Equal(["لقينا مشاريع"], _told[^1].Summary);
    }

    /// <summary>The box cannot be written: he is told, and the next request is not «busy» for good.</summary>
    [Fact]
    public async Task ABookThatCannotBeWritten_IsTold_AndHoldsNothing()
    {
        _replies.Enqueue(PlanReply);
        var r = Runner();
        var id = r.Take(Job).RunId!;
        string tmp = Path.Combine(_root, "jobs", CoreBook.File + ".enc.tmp");
        _beforeReply = () => { Directory.CreateDirectory(tmp); return Task.CompletedTask; };   // the write cannot make its temp file, on any system
        await r.PlanAsync(id, default);
        Assert.Equal(("failed", "book"), (_told[^1].Op, _told[^1].Code));
        Directory.Delete(tmp);
        Assert.Equal("ok", r.Take("شغلة تانية").Code);
    }

    /// <summary>What he left for a day is a no after a restart too: the card does not come back.</summary>
    [Fact]
    public async Task ACardLeftForADay_IsNotAskedAgainAfterARestart()
    {
        var (_, id) = await AskedAsync(PlanReply);
        _told.Clear();
        await new CoreRunner(Book(), (_, _) => null, _ => { }, _ => null, _ => Task.FromResult<ILlm?>(null), (_, _) => null, _told.Add, () => Now + CoreRunner.CardLives + TimeSpan.FromMinutes(1)).ResumeAsync(default);
        Assert.Empty(_told);
        Assert.Equal(CoreState.Refused, Run(id).State);
    }

    [Fact]
    public async Task WhoWorksNow_IsWhatReallyRuns()
    {
        string? during = null;
        CoreRunner r = null!;
        foreach (var x in new[] { PlanReply }) _replies.Enqueue(x);
        r = Runner();
        var id = r.Take(Job).RunId!;
        _beforeReply = () => { during = r.Doing(id); return Task.CompletedTask; };
        await r.PlanAsync(id, default);
        Assert.Equal("plan", during);
        Assert.Null(r.Doing(id));   // it waits for him: nobody works
    }

    [Fact]
    public async Task TheLiveLine_FollowsWhoIsReallyAtIt()
    {
        var (r, id) = await AskedAsync(PlanReply);
        Assert.Equal((id, null), r.Now());
        await r.GoAsync(id, Run(id).Print!, default);
        Assert.Equal((id, "search"), r.Now());
        r.Stop(id);
        Assert.Equal((null, null), r.Now());
    }

    /// <summary>A plan he never answered does not keep the seven busy for good.</summary>
    [Fact]
    public async Task ACardLeftForADay_IsANo()
    {
        var (_, id) = await AskedAsync(PlanReply);
        var tomorrow = new CoreRunner(Book(), (_, _) => null, _ => { }, _ => null, _ => Task.FromResult<ILlm?>(null), (_, _) => null, _told.Add, () => Now + CoreRunner.CardLives + TimeSpan.FromMinutes(1));
        Assert.Equal("ok", tomorrow.Take("شغلة تانية").Code);
        Assert.Equal(CoreState.Refused, Run(id).State);
    }
}
