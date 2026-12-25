using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Bench;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Teams;

namespace Sahar.Core.Tests.Teams;

/// <summary>2د spec §4.3–§4.4 (Task 8): the team runner end to end over a real <see cref="TeamBook"/>, fake jobs and a fake
/// leader; and what keeps team sections out of his chat.</summary>
public sealed class TeamRunnerTests : IDisposable
{
    private const string Marker = "سنجابميك";
    private const string Question = "شو أحسن مايك للبودكاست " + Marker + "؟";
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 8, 30, 0, TimeSpan.Zero);
    private static readonly DateTime At = new(2026, 12, 11, 10, 30, 0);

    private readonly string _root = Directory.CreateTempSubdirectory("sahar-team-").FullName;
    private string Docs => Path.Combine(_root, "docs");
    private string Folder => Path.Combine(Docs, TeamHtml.Folder);

    private readonly ConcurrentDictionary<string, Job> _jobs = new();
    private readonly List<(string Goal, int Staff)> _started = [];
    private readonly List<bool> _leaves = [];
    private readonly List<string> _stopped = [];
    private readonly List<LlmRequest> _requests = [];
    private readonly List<TeamEvent> _told = [];
    private readonly List<string> _logs = [];
    private readonly List<TeamReport> _reports = [];
    private int _composeCalls;

    /// <summary>The leader's split reply (null = no answer).</summary>
    private Func<string?> _split = () => Split(2, 3);
    /// <summary>The leader's compose reply for the n-th compose (1-based).</summary>
    private Func<int, Task<string>> _compose = _ => Task.FromResult(GoodCompose);
    /// <summary>Set: every job started settles at once this way.</summary>
    private Action<string>? _autoSettle;

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private TeamBook Book() => new(new SecretBox(Path.Combine(_root, "jobs"), new TestKeyWrap()), () => Now);

    private TeamRunner Runner(Func<CancellationToken, Task<ILlm?>>? leader = null, Func<TimeSpan, CancellationToken, Task>? delay = null,
        string? notWorking = null, bool localFirst = false, TeamBook? book = null, Func<bool>? localOnly = null, Action? moved = null) =>
        new(book ?? Book(), StartJob, StopJob, id => _jobs.GetValueOrDefault(id), leader ?? (_ => Task.FromResult<ILlm?>(new Leader(this))), WriteReport,
            e => { lock (_told) _told.Add(e); }, () => Now)
        {
            NotWorking = leave => leave && notWorking == JobRunner.LocalOnlyCode ? null : notWorking,
            LocalFirst = () => localFirst,
            LocalOnly = localOnly ?? (() => false),
            Log = l => { lock (_logs) _logs.Add(l); },
            Delay = delay ?? ((_, ct) => Task.Delay(Timeout.Infinite, ct)),
            Moved = moved,
        };

    private string? StartJob(string goal, int staff, bool onlineOk)
    {
        var id = "job" + (_started.Count + 1).ToString("D3", System.Globalization.CultureInfo.InvariantCulture);
        _started.Add((goal, staff));
        _leaves.Add(onlineOk);
        _jobs[id] = new Job(id, JobRunner.TeamType, goal, 10, 1, JobState.Queued, null, null, null, 0, 0, 0, Now, null, null,
            JobProposal.Research, null, null, null, Staff: staff);
        _autoSettle?.Invoke(id);
        return id;
    }

    private void StopJob(string id)
    {
        _stopped.Add(id);
        if (_jobs.TryGetValue(id, out var j) && JobsPending.Open(j.State)) _jobs[id] = j with { State = JobState.Stopped };
    }

    private string? WriteReport(TeamRun run, TeamReport r)
    {
        lock (_reports) _reports.Add(r);
        return ReportFiles.Write(Docs, TeamHtml.Folder, At, TeamHtml.Report(r, run.Question, At), "research", run.Dept, l => { lock (_logs) _logs.Add(l); });
    }

    private sealed class Leader(TeamRunnerTests t) : ILlm
    {
        public async Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct)
        {
            lock (t._requests) t._requests.Add(request);
            string? text = request.JsonSchema == TeamPlan.Schema ? t._split() : await t._compose(Interlocked.Increment(ref t._composeCalls));
            return new LlmReply(text ?? "", 0, 0, TimeSpan.Zero, TimeSpan.Zero);
        }
    }

    private sealed class Throws : ILlm
    {
        public Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct) => throw new MindRuntimeException("load-failed");
    }

    private sealed class Never : ILlm
    {
        public Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct) => Task.Delay(Timeout.Infinite, ct).ContinueWith(_ => new LlmReply("", 0, 0, default, default), TaskScheduler.Default);
    }

    private static string Split(params int[] staff) =>
        "{\"asks\":[" + string.Join(",", staff.Select(s => "{\"staff\":" + s + ",\"ask\":\"سؤال صغير\"}")) + "]}";

    private static string S(string text, params string[] from) => $"{{\"text\":\"{text}\",\"from\":[{string.Join(",", from.Select(f => $"\"{f}\""))}]}}";

    /// <summary>A report that passes the exam's grader on two parts of two verified sources each.</summary>
    private static readonly string GoodCompose =
        "{\"summary\":[" + S("السطر الأول من الملخص", "1-1") + "," + S("السطر التاني من الملخص") + "]," +
        "\"sections\":[{\"part\":1,\"intro\":\"مقدمة القسم\",\"sentences\":[" + S("جملة مفحوصة", "1-1", "1-2") + "]}," +
        "{\"part\":2,\"intro\":\"ومنكمل\",\"sentences\":[" + S("جملة تانية مفحوصة", "2-1", "2-2") + "]}]," +
        "\"conclusion\":" + S("هاد يعني إنو في خيارات منيحة", "2-1") + ",\"missing\":[]}";

    private static VerifiedReport Verified(string tag, SourceCheck check = SourceCheck.Verified) => new(
        [.. Enumerable.Range(1, 2).Select(i => new VerifiedOption(
            new ReportOption($"P1C{i}", "عنوان سري " + Marker, "ادعاء مفحوص", [], [], [new ReportSource($"https://{tag}{i}.example/x", "هاد اقتباس حرفي طويل من الصفحة كمان مرة")]),
            [check], check == SourceCheck.Verified))], null, null, []);

    private void Set(string id, JobState state, string? error = null, VerifiedReport? v = null) =>
        _jobs[id] = _jobs[id] with { State = state, Error = error, Verified = v };

    private void Ready(string id) => Set(id, JobState.Ready, v: Verified(id));

    private TeamRun Run(string id) => Book().Read()!.Runs.Single(r => r.Id == id);

    private async Task<(TeamRunner R, string RunId, string[] Parts)> PlannedAsync(TeamRunner? r = null)
    {
        r ??= Runner();
        var s = r.Start(StaffRegistry.Research, Question);
        await r.PlanAsync(s.RunId!, CancellationToken.None);
        return (r, s.RunId!, [.. Run(s.RunId!).Parts.Select(p => p.JobId)]);
    }

    private async Task SettleAsync(TeamRunner r, params string[] ids)
    {
        foreach (var id in ids) await r.JobChangedAsync(_jobs[id], CancellationToken.None);
    }

    private string[] Files() => Directory.Exists(Folder) ? Directory.GetFiles(Folder, "*.html") : [];

    // ---- start ----

    [Fact]
    public void Start_NotWorking_NothingWrittenSaysWhy()
    {
        var s = Runner(notWorking: "local-only").Start(StaffRegistry.Research, Question);
        Assert.Equal(new TeamStart(null, "local-only", 0), s);
        Assert.Empty(Book().Read()!.Runs);
        Assert.Empty(_started);
    }

    [Theory]
    [InlineData("الأمن")] [InlineData("home")] [InlineData("")]
    public void Start_AnyDeptButResearch_IsRefused_NothingWritten(string dept)
    {
        Assert.Equal(new TeamStart(null, "dept", 0), Runner().Start(dept, Question));   // spec §4.5: the security department takes no asks
        Assert.Empty(Book().Read()!.Runs);
        Assert.Empty(_started);
    }

    [Fact]
    public void Start_Minutes_FollowTheOrder()
    {
        Assert.Equal(17, Runner().Start(StaffRegistry.Research, Question).Minutes);   // 25/12: side by side, a part's 10 and the leader's 7
        // what is left of today's quota says how many fit at once: 25 a day hold two, then two more
        foreach (var (at, minutes) in new[] { (4, 17), (3, 27), (2, 27), (1, 47) })
            Assert.Equal(minutes, new TeamRunner(Book(), StartJob, StopJob, id => null, _ => Task.FromResult<ILlm?>(null), WriteReport, _ => { }, () => Now) { AtOnce = () => at }
                .Start(StaffRegistry.Research, Question).Minutes);
        Assert.Equal(160, Runner(localFirst: true).Start(StaffRegistry.Research, Question).Minutes);
    }

    // ---- the split ----

    [Fact]
    public async Task Plan_LeaderSplitsThree_ThreeTeamJobsWithStaff()
    {
        _split = () => Split(2, 3, 7);
        var (_, run, parts) = await PlannedAsync();
        Assert.Equal([("سؤال صغير", 2), ("سؤال صغير", 3), ("سؤال صغير", 7)], _started);
        Assert.Equal(TeamRunState.Working, Run(run).State);
        Assert.Equal(3, parts.Length);
    }

    [Theory]
    [InlineData("null")] [InlineData("throws")] [InlineData("late")] [InlineData("no-leader")]
    public async Task Plan_LeaderUnavailable_OneAskToLeader(string how)
    {
        _split = () => null;
        Func<CancellationToken, Task<ILlm?>> leader = how switch
        {
            "throws" => _ => Task.FromResult<ILlm?>(new Throws()),
            "late" => _ => Task.FromResult<ILlm?>(new Never()),
            "no-leader" => _ => Task.FromResult<ILlm?>(null),
            _ => _ => Task.FromResult<ILlm?>(new Leader(this)),
        };
        // the late leader: only the split's own limit ends the wait
        var r = Runner(leader, (t, ct) => t == TeamRunner.SplitLimit ? Task.CompletedTask : Task.Delay(Timeout.Infinite, ct));
        await PlannedAsync(r);
        Assert.Equal([(Question, 1)], _started);
    }

    [Fact]
    public async Task Plan_LeaderRequestHasNoTools()
    {
        await PlannedAsync();
        var split = Assert.Single(_requests);
        Assert.Equal(TeamPlan.Schema, split.JsonSchema);
        Assert.Null(split.Tools);
    }

    // ---- the parts ----

    [Fact]
    public async Task Part_WaitingOnHermes_RunWaitsThenComposes()
    {
        var (r, run, parts) = await PlannedAsync();
        Ready(parts[0]);
        Set(parts[1], JobState.Queued, "down");
        await SettleAsync(r, parts);
        Assert.Empty(_reports);
        Assert.Equal(TeamRunState.Working, Run(run).State);
        Ready(parts[1]);
        await SettleAsync(r, parts[1]);
        Assert.Single(_reports);
        Assert.Single(Files());
    }

    [Theory]
    [InlineData(JobState.PausedQuota, "quota")]
    [InlineData(JobState.Queued, JobRunner.LocalOnlyCode)]
    public async Task Part_PausedQuota_StoppedAndMissing(JobState state, string code)
    {
        var (r, _, parts) = await PlannedAsync();
        Ready(parts[0]);
        Set(parts[1], state, code);
        await SettleAsync(r, parts);
        Assert.Contains(parts[1], _stopped);
        var report = Assert.Single(_reports);
        Assert.Contains(ToolTemplates.MissingLine, report.Missing);
        Assert.Contains(ToolTemplates.MissingLine, File.ReadAllText(Assert.Single(Files())));
    }

    // ---- the report ----

    [Fact]
    public async Task Compose_AllDone_WritesFileTellsReady()
    {
        var (r, run, parts) = await PlannedAsync();
        foreach (var p in parts) Ready(p);
        await SettleAsync(r, parts);
        var ready = Assert.Single(_told);
        Assert.Equal(("ready", run, "2026-12-11 1030.html"), (ready.Op, ready.RunId, ready.Data));
        Assert.Equal("السطر الأول من الملخص\nالسطر التاني من الملخص", ready.Text);   // no [n] in the chat
        Assert.True(File.Exists(Path.Combine(Folder, "2026-12-11 1030.html")));
        var done = Run(run);
        Assert.Equal((TeamRunState.Done, "2026-12-11 1030.html"), (done.State, done.File));
        var outcome = Assert.Single(Book().Read()!.Outcomes);   // ruling P7
        Assert.True(outcome.Ok);
        var compose = _requests.Single(q => q.JsonSchema == TeamCompose.Schema);
        Assert.Null(compose.Tools);
    }

    [Fact]
    public async Task Compose_AllFailed_NoFileTellsFailed()
    {
        var (r, run, parts) = await PlannedAsync();
        foreach (var p in parts) Set(p, JobState.Failed, "attempts");
        await SettleAsync(r, parts);
        Assert.Equal(new TeamEvent("failed", run, Code: "all-failed"), Assert.Single(_told));
        Assert.Empty(Files());
        Assert.Equal((TeamRunState.Failed, "all-failed"), (Run(run).State, Run(run).Code));
        Assert.Equal(new TeamOutcome(Now, false, "all-failed"), Assert.Single(Book().Read()!.Outcomes));
    }

    [Fact]
    public async Task Compose_LeaderThrows_EngineBuiltReport()
    {
        _compose = _ => throw new MindRuntimeException("oom");
        var (r, _, parts) = await PlannedAsync();
        foreach (var p in parts) Ready(p);
        await SettleAsync(r, parts);
        var report = Assert.Single(_reports);
        Assert.Equal([new TeamSentence(TeamCompose.NoSummary, [])], report.Summary);
        Assert.False(report.Composed);
        Assert.Single(Files());
    }

    [Fact]
    public async Task Compose_ZeroVerifiedOverall_NothingFoundReport()
    {
        var (r, _, parts) = await PlannedAsync();
        foreach (var p in parts) Set(p, JobState.Ready, v: Verified(p, SourceCheck.NotFound));
        await SettleAsync(r, parts);
        var report = Assert.Single(_reports);
        Assert.Equal(ToolTemplates.NothingFound, Assert.Single(report.Summary).Text);
        Assert.Empty(report.Sources);
        Assert.DoesNotContain(_requests, q => q.JsonSchema == TeamCompose.Schema);   // nothing for the leader to write from
    }

    // ---- «المقر», the live island: when the leader really plans or writes, and when a run ended ----

    [Fact]
    public async Task Leading_PlansThenWrites_ToldAtEachMove_AndTheRunKeepsItsEnd()
    {
        var seen = new List<(TeamRunState, string?)>();
        TeamRunner r = null!;
        r = Runner(moved: () => { var x = Book().Read()!.Runs.Single(); var now = (x.State, r.Leading(x.Id)); if (seen.Count == 0 || seen[^1] != now) seen.Add(now); });
        var (_, run, parts) = await PlannedAsync(r);
        Assert.Equal([(TeamRunState.Planning, "plan"), (TeamRunState.Working, "plan"), (TeamRunState.Working, null)], seen);
        Assert.Null(Run(run).Ended);
        seen.Clear();
        foreach (var p in parts) Ready(p);
        await SettleAsync(r, parts);
        Assert.Equal([(TeamRunState.Working, "write"), (TeamRunState.Composing, "write"), (TeamRunState.Done, null)], seen);
        Assert.Equal(Now, Run(run).Ended);
        Assert.Null(r.Leading("nosuchrun000"));
    }

    [Fact]
    public async Task Ended_IsKeptForAStoppedAndAFailedRunToo()
    {
        var (r, stopped, _) = await PlannedAsync();
        r.Stop(stopped);
        Assert.Equal((TeamRunState.Stopped, (DateTimeOffset?)Now), (Run(stopped).State, Run(stopped).Ended));
        var (_, failed, parts) = await PlannedAsync(r);
        foreach (var p in parts) Set(p, JobState.Failed, "attempts");
        await SettleAsync(r, parts);
        Assert.Equal((TeamRunState.Failed, (DateTimeOffset?)Now), (Run(failed).State, Run(failed).Ended));
    }

    // ---- his stop ----

    [Fact]
    public async Task Stop_AnyPart_StopsAllNoFile()
    {
        var (r, run, parts) = await PlannedAsync();
        r.Stop(parts[1]);
        Assert.Equal(parts, _stopped);
        Assert.Equal(TeamRunState.Stopped, Run(run).State);
        Assert.Equal(new TeamEvent("stopped", run), Assert.Single(_told));
        await SettleAsync(r, parts);   // the parts' own «stopped» moves come after
        Assert.Empty(_reports);
        Assert.Empty(Files());
        Assert.Equal(new TeamOutcome(Now, false, "stopped"), Assert.Single(Book().Read()!.Outcomes));
    }

    /// <summary>The same box, but its writes can be made to fail (a locked or full disk).</summary>
    private sealed class FlakyBox(ISecretBox inner) : ISecretBox
    {
        public bool FailWrites, FailReads;
        public byte[]? Read(string name) => inner.Read(name);
        public bool TryRead(string name, out byte[]? data)
        {
            data = null;
            return !FailReads && inner.TryRead(name, out data);
        }
        public void Write(string name, ReadOnlySpan<byte> data)
        {
            if (FailWrites) throw new IOException("locked");
            inner.Write(name, data);
        }
        public void Delete(string name) => inner.Delete(name);
        public IReadOnlyList<string> Names() => inner.Names();
        public bool KeepAside(string name) => inner.KeepAside(name);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task Stop_BookCannotWrite_PartsStillStop(bool unreadable)   // fix I3: his «وقّف» never depends on the book
    {
        var box = new FlakyBox(new SecretBox(Path.Combine(_root, "jobs"), new TestKeyWrap()));
        var (r, run, parts) = await PlannedAsync(Runner(book: new TeamBook(box, () => Now)));
        box.FailWrites = true;
        box.FailReads = unreadable;   // then only what this process last wrote names the parts
        r.Stop(parts[0]);
        Assert.Equal(parts, _stopped);
        Assert.Equal(new TeamEvent("stopped", run), Assert.Single(_told));
    }

    /// <summary>1ج #39: the report was written but the book could not be: he is told all the same.</summary>
    [Fact]
    public async Task Ready_BookCannotWrite_HeIsStillTold()
    {
        var box = new FlakyBox(new SecretBox(Path.Combine(_root, "jobs"), new TestKeyWrap()));
        _compose = _ => { box.FailWrites = true; return Task.FromResult(GoodCompose); };
        var (r, run, parts) = await PlannedAsync(Runner(book: new TeamBook(box, () => Now)));
        foreach (var p in parts) Ready(p);
        await SettleAsync(r, parts);
        var told = Assert.Single(_told);
        Assert.Equal(("ready", run), (told.Op, told.RunId));
        Assert.NotNull(told.Data);
    }

    /// <summary>1ج #39: the book locked just as the parts came back: the report is written all the same, once; and once the book
    /// writes again it keeps that report, not a second one.</summary>
    [Fact]
    public async Task Compose_BookCannotWrite_HeStillGetsTheReport_Once()
    {
        var box = new FlakyBox(new SecretBox(Path.Combine(_root, "jobs"), new TestKeyWrap()));
        var (r, run, parts) = await PlannedAsync(Runner(book: new TeamBook(box, () => Now)));
        box.FailWrites = true;
        foreach (var p in parts) Ready(p);
        await SettleAsync(r, parts);   // every part's move tries again: he hears it once
        await SettleAsync(r, parts);
        var told = Assert.Single(_told);
        Assert.Equal(("ready", run), (told.Op, told.RunId));
        Assert.NotNull(told.Data);
        box.FailWrites = false;
        await SettleAsync(r, parts);
        Assert.Equal((TeamRunState.Done, told.Data), (Run(run).State, Run(run).File));
        Assert.Single(_told);
        Assert.Single(Files());
        Assert.Equal(1, _composeCalls);
    }

    [Fact]
    public async Task Plan_BookCannotWrite_IsTold_AndItsPartsStop()
    {
        var box = new FlakyBox(new SecretBox(Path.Combine(_root, "jobs"), new TestKeyWrap()));
        _split = () => { box.FailWrites = true; return Split(2, 3); };
        var r = Runner(book: new TeamBook(box, () => Now));
        var run = r.Start(StaffRegistry.Research, Question).RunId!;
        await r.PlanAsync(run, default);
        Assert.Equal(_started.Count, _stopped.Count);
        Assert.Equal(new TeamEvent("failed", run, Code: "book"), Assert.Single(_told));
    }

    [Fact]
    public async Task Stop_DuringCompose_NoFileNoReady()
    {
        var gate = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        _compose = _ => gate.Task;
        var (r, run, parts) = await PlannedAsync();
        foreach (var p in parts) Ready(p);
        var composing = r.JobChangedAsync(_jobs[parts[1]], CancellationToken.None);
        while (!_requests.Any(q => q.JsonSchema == TeamCompose.Schema)) await Task.Delay(5, TestContext.Current.CancellationToken);
        Assert.Equal(TeamRunState.Composing, Run(run).State);
        r.Stop(run);
        gate.SetResult(GoodCompose);
        await composing;
        Assert.Empty(_reports);
        Assert.Empty(Files());
        Assert.DoesNotContain(_told, e => e.Op == "ready");
        Assert.Equal(TeamRunState.Stopped, Run(run).State);
    }

    /// <summary>A leader that answers only when his call is cancelled; the token he saw goes to <see cref="Cancelled"/>.</summary>
    private sealed class Waits : ILlm
    {
        public readonly TaskCompletionSource<CancellationToken> Asked = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Cancelled = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public async Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct)
        {
            Asked.TrySetResult(ct);
            try { await Task.Delay(Timeout.Infinite, ct); }
            finally { if (ct.IsCancellationRequested) Cancelled.TrySetResult(); }
            return new LlmReply("", 0, 0, default, default);
        }
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task Stop_CancelsTheLeadersCall_HerBrainIsFreeAtOnce(bool compose)   // final fix wave F2
    {
        var leader = new Waits();
        TeamRunner r;
        string run;
        Task working;
        if (compose)
        {
            string[] parts;
            (r, run, parts) = await PlannedAsync();
            r = Runner(leader: _ => Task.FromResult<ILlm?>(leader));
            foreach (var p in parts) Ready(p);
            working = r.JobChangedAsync(_jobs[parts[0]], CancellationToken.None);
        }
        else
        {
            r = Runner(leader: _ => Task.FromResult<ILlm?>(leader));
            run = r.Start(StaffRegistry.Research, Question).RunId!;
            working = r.PlanAsync(run, CancellationToken.None);
        }
        await leader.Asked.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        r.Stop(run);
        await leader.Cancelled.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        await working.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        Assert.Equal(TeamRunState.Stopped, Run(run).State);
        Assert.Empty(Files());
        Assert.DoesNotContain("team: leader late", _logs);   // his stop, not a late leader
    }

    [Fact]
    public async Task Stop_FinishedRun_SaysNothing()   // final fix wave F3: no false «وقّفت» line
    {
        var (r, run, parts) = await PlannedAsync();
        foreach (var p in parts) Ready(p);
        await SettleAsync(r, parts);
        Assert.Equal(TeamRunState.Done, Run(run).State);
        var stopped = _stopped.Count;
        var told = _told.Count;
        r.Stop(run);
        r.Stop(parts[0]);
        Assert.Equal(stopped, _stopped.Count);
        Assert.Equal(told, _told.Count);
        Assert.DoesNotContain("team: stopped", _logs);
        Assert.Equal(TeamRunState.Done, Run(run).State);
    }

    // ---- 25/12: «إذن لكل بحث» under «محلي فقط» ----

    [Fact]
    public async Task HisLeave_ReachesEveryPart_AndStaysWithTheRun()
    {
        var r = Runner(notWorking: "local-only", localFirst: true, localOnly: () => true);
        Assert.Equal(new TeamStart(null, "local-only", 0), r.Start(StaffRegistry.Research, Question));
        var s = r.Start(StaffRegistry.Research, Question, onlineOk: true);
        Assert.Equal(("ok", 17), (s.Code, s.Minutes));   // online: not the 40 minutes a part of her own brain
        // planned by another runner, as after a restart: the leave is read from the book
        await Runner(notWorking: "local-only", localOnly: () => true).PlanAsync(s.RunId!, CancellationToken.None);
        Assert.Equal([true, true], _leaves);
        Assert.True(Run(s.RunId!).OnlineOk);
    }

    [Fact]
    public async Task NoLeave_IsSaidToEveryPart()
    {
        await PlannedAsync();
        Assert.Equal([false, false], _leaves);
    }

    [Fact]
    public void HisLeave_IsNeverTheExams()
    {
        var r = Runner(notWorking: "local-only", localOnly: () => true);
        r.Start(StaffRegistry.Research, Question, onlineOk: true);
        Assert.Equal(TeamRunner.ExamLocalOnly, r.Exam().Code);
    }

    // ---- the report could not be written (final fix wave F5) ----

    [Fact]
    public async Task Compose_FileNotWritten_FailedFileKeepsTheSummary()
    {
        var r = new TeamRunner(Book(), StartJob, StopJob, id => _jobs.GetValueOrDefault(id), _ => Task.FromResult<ILlm?>(new Leader(this)),
            (_, _) => null, e => { lock (_told) _told.Add(e); }, () => Now) { Delay = (_, ct) => Task.Delay(Timeout.Infinite, ct) };
        var (_, run, parts) = await PlannedAsync(r);
        foreach (var p in parts) Ready(p);
        await SettleAsync(r, parts);
        var e = Assert.Single(_told);
        Assert.Equal(("failed", run, "file"), (e.Op, e.RunId, e.Code));
        Assert.Equal("السطر الأول من الملخص\nالسطر التاني من الملخص", e.Text);   // the research is not lost: its summary goes to his chat
        Assert.Null(e.Data);
        Assert.Equal((TeamRunState.Failed, "file"), (Run(run).State, Run(run).Code));
    }

    // ---- the exam ----

    [Fact]
    public async Task Exam_TenQuestions_ScoreStored()
    {
        _split = () => Split(2, 3);
        _autoSettle = Ready;
        // Q8 and Q9: the leader answers nothing usable (the engine's report fails «shape»); Q10 has sources (the trap fails)
        _compose = n => Task.FromResult(n is 8 or 9 ? "مو JSON" : GoodCompose);
        var r = Runner();
        var s = r.Exam();
        Assert.Equal("ok", s.Code);
        await r.PlanAsync(s.RunId!, CancellationToken.None);
        var book = Book().Read()!;
        Assert.Equal(7, book.Score!.Score);
        Assert.Equal(["q8:shape", "q9:shape", "q10:q10-source"], book.Score.Failed);
        Assert.Null(book.Exam);
        Assert.Equal(10, book.Runs.Count);
        Assert.Equal(Enumerable.Range(1, 10).Select(k => (int?)k), book.Runs.Select(x => x.Exam));
        Assert.Equal(new TeamEvent("exam-done", book.Runs[^1].Id, Text: "q8:shape q9:shape q10:q10-source", Data: "7"), Assert.Single(_told));   // ruling P12: no card
        Assert.Equal(10, Files().Length);   // written like any report
    }

    /// <summary>Every section of one question failed: the exam goes on to the next question by itself.</summary>
    [Fact]
    public async Task Exam_AQuestionWithNoSections_GoesOn()
    {
        _autoSettle = id => { if (_started.Count <= 2) Set(id, JobState.Failed, "attempts"); else Ready(id); };
        var r = Runner();
        await r.PlanAsync(r.Exam().RunId!, CancellationToken.None);
        var book = Book().Read()!;
        Assert.Null(book.Exam);
        Assert.Equal(10, book.Runs.Count);
        Assert.NotNull(book.Score);
    }

    [Fact]
    public async Task Exam_ResumesAfterRestart()
    {
        Assert.True(Book().Change(f => f with { Exam = new TeamExamState(4, ["q1:ok", "q2:ok", "q3:cite"], null) }));
        await Runner().ResumeAsync(CancellationToken.None);
        var book = Book().Read()!;
        var run = Assert.Single(book.Runs);
        Assert.Equal((4, TeamExam.Questions[3]), (run.Exam, run.Question));
        Assert.Equal(run.Id, book.Exam!.RunId);
        Assert.Equal(TeamRunState.Working, run.State);
        Assert.Equal(["q1:ok", "q2:ok", "q3:cite"], book.Exam.Results);
    }

    [Fact]
    public void Exam_OnlyOneAtATime_AndNotWhenNotWorking()
    {
        Assert.Equal(new TeamStart(null, "hermes-off", 0), Runner(notWorking: "hermes-off").Exam());
        Assert.Null(Book().Read()!.Exam);
        var first = Runner().Exam();
        Assert.Equal(("ok", 170), (first.Code, first.Minutes));
        Assert.Equal(new TeamStart(null, "running", 0), Runner().Exam());
        Assert.Single(Book().Read()!.Runs);
    }

    /// <summary>Owner 24/12/2026: under «محلي فقط» his request is its own leave; the exam is not one.</summary>
    [Fact]
    public async Task LocalOnly_HisRequestStarts_TheExamDoesNot()
    {
        var r = Runner(localOnly: () => true);
        Assert.Equal(new TeamStart(null, TeamRunner.ExamLocalOnly, 0), r.Exam());
        Assert.Null(Book().Read()!.Exam);
        var (_, run, parts) = await PlannedAsync(r);
        Assert.Equal(TeamRunState.Working, Book().Read()!.Runs.Single(x => x.Id == run).State);
        Assert.NotEmpty(parts);
    }

    /// <summary>Turned on in the middle of the exam: the next question does not start, and he hears why.</summary>
    [Fact]
    public async Task LocalOnly_MidExam_TheExamEnds()
    {
        bool local = false;
        _autoSettle = id => { Ready(id); local = _started.Count >= 4; };
        var r = Runner(localOnly: () => local);
        await r.PlanAsync(r.Exam().RunId!, CancellationToken.None);
        Assert.Null(Book().Read()!.Exam);
        Assert.Null(Book().Read()!.Score);
        Assert.Equal(TeamRunner.ExamLocalOnly, Assert.Single(_told).Code);
    }

    /// <summary>The Mind hands the department «محلي فقط» as it is now, and the runner whose ask a job is.</summary>
    [Fact]
    public void MindWiring_LocalOnly()
    {
        var host = Src("src", "Sahar.Mind", "Hermes", "ResearchHost.cs");
        Assert.Contains("LocalOnly = () => _settings().MindLocalOnly,", host);
        Assert.Contains("His = His,", host);
        Assert.Contains("{ LocalOnly = Settings().MindLocalOnly }", Src("src", "Sahar.Engine", "Mind", "MindEngine.Chat.cs"));
    }

    [Fact]
    public async Task Exam_RunStopped_ExamEndsWithoutScore()
    {
        var r = Runner();
        var s = r.Exam();
        await r.PlanAsync(s.RunId!, CancellationToken.None);
        r.Stop(s.RunId!);
        var book = Book().Read()!;
        Assert.Null(book.Exam);
        Assert.Null(book.Score);
    }

    // ---- his corrections ----

    [Fact]
    public void Wrong_ClickThenWhy_OneCorrection()
    {
        var r = Runner();
        var run = r.Start(StaffRegistry.Research, Question).RunId!;
        r.Wrong(run, null);
        r.Wrong(run, new string('ك', 400));
        var c = Assert.Single(Book().Read()!.Corrections);
        Assert.Equal((run, Now, 300), (c.RunId, c.At, c.Why!.Length));
        r.Wrong("nosuchrun000", null);   // a click for no run keeps nothing
        Assert.Single(Book().Read()!.Corrections);
    }

    // ---- the security clause: «نص (سؤالو، أو عنوان، أو اسم ملف) بيدخل السجلات» ----

    [Fact]
    public async Task Logs_AreCodesOnly()
    {
        // a full run
        var (r, _, parts) = await PlannedAsync();
        foreach (var p in parts) Ready(p);
        await SettleAsync(r, parts);
        // a failed one, a stopped one, his corrections, a department not working
        var (_, failed, fparts) = await PlannedAsync(r);
        foreach (var p in fparts) Set(p, JobState.Failed, "attempts");
        await SettleAsync(r, fparts);
        var (_, stopped, _) = await PlannedAsync(r);
        r.Stop(stopped);
        r.Wrong(failed, null);
        r.Wrong(failed, "لأنو " + Marker);
        Runner(notWorking: "local-only").Start(StaffRegistry.Research, Question);
        // and the whole exam
        _autoSettle = Ready;
        var s = r.Exam();
        await r.PlanAsync(s.RunId!, CancellationToken.None);

        Assert.Contains(_logs, l => l.StartsWith("exam: ", StringComparison.Ordinal) && l.EndsWith("/10", StringComparison.Ordinal));
        Assert.Contains("team: stopped", _logs);
        Assert.Contains("team: wrong why=1", _logs);
        var shape = new Regex(@"^(team|exam): [a-z0-9=/ :.-]*$");
        foreach (var line in _logs)
        {
            Assert.Matches(shape, line);
            Assert.DoesNotContain("سنجاب", line);
            Assert.DoesNotContain(".html", line);
            Assert.DoesNotContain("عنوان", line);
            foreach (var staff in StaffRegistry.All) Assert.DoesNotContain(staff.Name, line);
        }
        // and the guard itself bites: a line with his question would not pass
        Assert.DoesNotMatch(shape, "team: start " + Question);
    }

    // ---- her lines ----

    [Fact]
    public void Lines_AreSyrian_SpanReadsRight()
    {
        foreach (var line in new[] { ToolTemplates.DeptStarted(ToolTemplates.Span(40)), ToolTemplates.DeptStarted(ToolTemplates.Span(160)),
                     ToolTemplates.DeptLocalOnly, ToolTemplates.DeptLocalBusy, ToolTemplates.ExamLocalOnly, ToolTemplates.ResearchStartedLocal,
                     ToolTemplates.ResearchLocalOnly, ToolTemplates.DeptHermesOff, ToolTemplates.ExamStarted, ToolTemplates.ExamBusy })
            Assert.True(DialectScore.Pass(line), line);
        Assert.Equal("بعتت طلبك لقسم البحث، يمكن ياخد لحد 40 دقيقة، وبخبرك لما يخلص.", ToolTemplates.DeptStarted(ToolTemplates.Span(40)));
        Assert.Equal(["40 دقيقة", "ساعة", "ساعتين", "3 ساعات"], new[] { 40, 60, 120, 160 }.Select(ToolTemplates.Span));
    }

    // ---- hidden from his chat (Task 3 rulings) ----

    private static JobInfo TeamInfo(string state) => new("job0000000001", state, "online", 0, 0, 0, 10, 0, 0, null, Team: 1);

    [Fact]
    public void JobWatch_SkipsTeamJobs()
    {
        var w = new JobWatch();
        Assert.Equal(JobReaction.None, w.Seen(TeamInfo("running"), Now, "سؤال"));
        Assert.Equal(JobReaction.None, w.Seen(TeamInfo("queued") with { Error = "down" }, Now));
        Assert.False(w.Tracks("job0000000001"));
        Assert.Null(w.Question("job0000000001"));
        foreach (var state in new[] { "ready", "failed", "stopped", "paused-quota" })
            Assert.Equal(JobReaction.None, w.Ended(TeamInfo(state), report: false, raw: false));   // no «ما قدرت اتأكد», no card
        Assert.NotEqual(JobReaction.None, w.Ended(TeamInfo("ready") with { Team = 0 }, report: false, raw: false));   // research still speaks
    }

    [Fact]
    public void Pending_CountsRunsNotTheirParts()
    {
        var dir = Path.Combine(_root, "pending");
        var p = new JobsPending(dir);
        var team = new Job("job000000001", JobRunner.TeamType, "سؤال", 10, 1, JobState.Queued, null, null, null, 0, 0, 0, Now, null, null, JobProposal.Research, null, null, null);
        p.Seed([team]);
        Assert.Equal(0, p.Count);   // a team section is not counted itself: its run is
        p.Seen("run000000001", true);
        Assert.Equal("1", File.ReadAllText(Path.Combine(dir, JobsPending.FileName)));
        p.Seen("run000000001", false);
        Assert.False(File.Exists(Path.Combine(dir, JobsPending.FileName)));
    }

    [Fact]
    public void MindWiring_TeamJobsNeverReachTheChat()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Sahar.slnx"))) dir = dir.Parent;
        var host = File.ReadAllText(Path.Combine(dir!.FullName, "src", "Sahar.Mind", "Hermes", "ResearchHost.cs"));
        var changed = host[host.IndexOf("private void Changed(Job j)", StringComparison.Ordinal)..];
        var guard = changed.IndexOf("j.Type == JobRunner.TeamType", StringComparison.Ordinal);
        Assert.InRange(guard, 0, changed.IndexOf("_send(", StringComparison.Ordinal));          // before any job / job-result goes out
        Assert.True(guard < changed.IndexOf("_pending.Seen(", StringComparison.Ordinal));      // and before the marker counts it
        var list = host[host.IndexOf("private void List()", StringComparison.Ordinal)..];
        Assert.Contains("j.Type != JobRunner.TeamType", list[..list.IndexOf("_send(", StringComparison.Ordinal)]);
    }

    private static string Src(params string[] path)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Sahar.slnx"))) dir = dir.Parent;
        return File.ReadAllText(Path.Combine([dir!.FullName, .. path]));
    }

    /// <summary>Final fix wave F1: his «وقّف» reaches a run — each open run is one «شغلي» row (on «list» and the moment it opens or
    /// ends), and the page's «وقّف» (job-op stop) reaches <see cref="TeamRunner.Stop"/>.</summary>
    [Fact]
    public void MindWiring_OpenRunsAreRowsOnTheJobsPage_AndItsStopReachesTheRun()
    {
        var host = Src("src", "Sahar.Mind", "Hermes", "ResearchHost.cs");
        var list = host[host.IndexOf("private void List()", StringComparison.Ordinal)..];
        list = list[..list.IndexOf("_send(new MindMsg { T = \"job\", Op = \"list\" })", StringComparison.Ordinal)];   // before the end marker
        Assert.Contains("TeamRow.Msg(", list);
        var team = host[host.IndexOf("_team = new TeamRunner(", StringComparison.Ordinal)..];
        Assert.Contains("TeamRow.Msg(", team[..team.IndexOf("};", StringComparison.Ordinal)]);   // Pending: a run opened / ended
        var stop = host[host.IndexOf("case \"stop\" when m.Id is { } id:", StringComparison.Ordinal)..];
        Assert.Contains("_team.Stop(id)", stop[..stop.IndexOf("break;", StringComparison.Ordinal)]);
    }

    [Fact]
    public void Row_RunIdPassesTheJobsPageShape_LabelNeverHisQuestion()
    {
        var r = Runner();
        var run = r.Start(StaffRegistry.Research, Question).RunId!;
        Assert.Matches("^[0-9a-f]{12}$", run);   // MindEngine.JobIdShape: «شغلي»'s stop takes it
        foreach (var (exam, label) in new[] { (false, TeamRow.Working), (true, TeamRow.Exam) })
        {
            var m = TeamRow.Msg(run, exam, open: true);
            Assert.Equal(("job", run, run, "running", 1, label), (m.T, m.Id, m.JobInfo!.Id, m.JobInfo.State, m.JobInfo.Team, m.Text));
            Assert.DoesNotContain(Marker, m.Text);
            foreach (var staff in StaffRegistry.All) Assert.DoesNotContain(staff.Name, m.Text);
        }
        Assert.Equal(["قسم البحث — عم يشتغل", "امتحان القسم"], new[] { TeamRow.Working, TeamRow.Exam });
        var ended = TeamRow.Msg(run, exam: false, open: false);
        Assert.Equal(("stopped", null, 1), (ended.JobInfo!.State, ended.Text, ended.JobInfo.Team));
    }

    /// <summary>2هـ-1 Task 7: the meeting no longer waits for Hermes (the security department works with her local brain alone); the
    /// engine only tells the Mind whether the research part is on — the sidebar's own rule.</summary>
    [Fact]
    public void EngineWiring_MeetingNeedsNoHermes_ButTellsTheMindIfResearchIsOn()
    {
        var tick = Src("src", "Sahar.Engine", "Mind", "MindEngine.Team.cs");
        tick = tick[tick.IndexOf("private bool MeetingTick(", StringComparison.Ordinal)..];
        var gate = tick[..tick.IndexOf("Send(new MindMsg", StringComparison.Ordinal)];
        Assert.DoesNotContain("SetUpOnDisk", gate);
        Assert.Contains("Ok = Sahar.Core.Jobs.Hermes.HermesProfiles.SetUpOnDisk()", tick);
        var bridge = Src("src", "Sahar.Core", "Settings", "SettingsBridge.cs");
        Assert.Contains("HermesSetUp { get; init; } = Sahar.Core.Jobs.Hermes.HermesProfiles.SetUpOnDisk;", bridge);
    }

    /// <summary>Final fix wave F5: each failure code says its own reason.</summary>
    [Theory]
    [InlineData("local-only", ToolTemplates.DeptLocalOnly)]
    [InlineData("local-busy", ToolTemplates.DeptLocalBusy)]
    [InlineData(TeamRunner.ExamLocalOnly, ToolTemplates.ExamLocalOnly)]
    [InlineData("hermes-off", ToolTemplates.DeptHermesOff)]
    [InlineData("not-set-up", ToolTemplates.DeptHermesOff)]
    [InlineData("file", ToolTemplates.TeamFileFailed)]
    [InlineData("book", ToolTemplates.TeamBookFailed)]
    [InlineData("all-failed", ToolTemplates.TeamFailed)]
    [InlineData("queue", ToolTemplates.TeamFailed)]
    [InlineData(null, ToolTemplates.TeamFailed)]
    public void FailedLine_SaysWhy(string? code, string line) => Assert.Equal(line, ToolTemplates.TeamFailedLine(code));
}
