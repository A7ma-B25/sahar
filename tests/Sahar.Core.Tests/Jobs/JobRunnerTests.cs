using System.Runtime.CompilerServices;
using Sahar.Core.Jobs;
using Sahar.Core.Jobs.Hermes;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Settings;
using Sahar.Core.Teams;

namespace Sahar.Core.Tests.Jobs;

/// <summary>0.27 Task 17 (spec §5–§10, §7.1): the job loop against a scripted Hermes, a fake clock and fake pages. No network, no real waits.</summary>
public sealed class JobRunnerTests : IDisposable
{
    private const string GoodReport = """
        { "options": [
            { "id": "A", "title": "أ", "summary": "s", "pros": ["p"], "cons": ["c"],
              "sources": [ { "url": "https://a.example/page", "quote": "the battery lasts for twelve hours easily" } ] },
            { "id": "B", "title": "ب", "summary": "s", "pros": [], "cons": [],
              "sources": [ { "url": "https://b.example/page", "quote": "this sentence is nowhere on that page" } ] } ],
          "recommendation": { "option": "A", "why": "w" }, "gaps": [] }
        """;

    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-runner-").FullName;
    private DateTimeOffset _now = new(2026, 12, 2, 10, 0, 0, TimeSpan.Zero);
    private readonly FakeHermes _online = new();
    private readonly FakeHermes _local = new();
    private readonly Dictionary<string, string> _pages = new()
    {
        ["https://a.example/page"] = "Review: the battery lasts for twelve hours easily, even under load.",
        ["https://b.example/page"] = "Something else entirely.",
    };
    private Func<string>? _wake;          // null = she cannot start Hermes (the runner is told "down")
    private bool _slowNet;
    private Func<bool>? _netOk;         // one answer for each probe
    private bool? _localOnly = false;   // null = the settings cannot be read
    private bool _his = true;           // false = the exam: he did not ask for this one
    private int _probes;
    private int _daily = 25;
    private Func<BrainInputs>? _brains;   // null = Facts below
    private Func<CancellationToken, Task>? _gate;   // holds every page until it lets go
    private bool _killed, _bigReady, _switchUnreadable;
    private int _missesLeft;   // the next n switch reads fail (then it reads fine again)
    private readonly List<JobState> _releasedAt = [];
    private bool _bigLoads = true;
    private int _bigLoadCalls;
    private readonly List<Job> _changes = [];
    private readonly List<string> _log = [];
    private readonly List<(string Id, string? What)> _does = [];   // what the island hears of it
    private readonly CountingBox _box;
    private Action<Job>? _onChange;
    private Action<string>? _onLog;
    private readonly JobLedger _ledger;
    private readonly JobBudget _budget;
    private readonly JobRunner _runner;

    public JobRunnerTests()
    {
        var box = _box = new CountingBox(new SecretBox(Path.Combine(_dir, DataEraser.JobsFolder), new TestKeyWrap()));
        _ledger = new JobLedger(box, () => _now);
        _budget = new JobBudget(box, () => _now, () => _daily);
        _online.Clock = () => _now;
        _local.Clock = () => _now;
        _runner = new JobRunner(_ledger, _budget, b => b == JobBrain.Local ? _local : _online,
            async (url, ct) =>
            {
                if (_gate is { } g) await g(ct);
                return _pages.TryGetValue(url, out var p) ? p : null;
            },
            () => _switchUnreadable || Interlocked.Decrement(ref _missesLeft) >= 0 ? throw new IOException("settings locked") : _killed, _ => { _bigLoadCalls++; return Task.FromResult(_bigLoads); },
            j => { lock (_changes) _changes.Add(j); _onChange?.Invoke(j); }, () => _now)
        {
            Delay = (_, ct) => Task.Delay(1, ct),
            Log = l => { lock (_log) _log.Add(l); _onLog?.Invoke(l); },
            Wake = _ => Task.FromResult(_wake?.Invoke() ?? "down"),
            NetworkOk = _ => { _probes++; return Task.FromResult(_netOk?.Invoke() ?? !_slowNet); },
            LocalOnly = () => _localOnly,
            His = _ => _his,
            Brains = () => _brains?.Invoke() ?? Facts,
            ReleaseBigModel = () => { lock (_changes) _releasedAt.Add(_changes[^1].State); return Task.CompletedTask; },
            Doing = (id, what) => { lock (_does) if (_does.Count == 0 || _does[^1] != (id, what)) _does.Add((id, what)); },
        };
    }

    private BrainInputs Facts => new(_localOnly != false, true, true, true, _budget.Left, _budget.QuotaHitToday, _bigReady, true, false);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private static HermesEvent Started(string tool, string digest) => new("tool.started", tool, digest);
    private static HermesEvent Completed(string tool) => new("tool.completed", tool, null);
    private static readonly HermesEvent Done = new("run.completed", null, null);

    private async Task<Job> RunNew(int minutes = 10)
    {
        var id = _runner.Start("أحسن لابتوب للبرمجة؟", minutes);
        return await _runner.RunAsync(id, CancellationToken.None);
    }

    [Fact]
    public async Task Success_Ready_WithConfirmed()
    {
        _online.Outputs.Add(GoodReport);
        _online.Script = (_, _) => [Started("web_search", "d1"), Completed("web_search"), Started("web_extract", "d2"), Completed("web_extract"), Done];

        var job = await RunNew();

        Assert.Equal(JobState.Ready, job.State);
        Assert.Equal(JobBrain.Online, job.Brain);
        Assert.Equal(2, job.Steps);
        Assert.Equal(3, job.Used);                       // 2 tool.completed + 1
        Assert.Equal(25 - 3, _budget.Left);              // the 12 reserved, 9 given back
        Assert.Equal(0, job.Reserved);
        var v = job.Verified!;
        Assert.True(v.Options[0].Confirmed);
        Assert.Equal([SourceCheck.Verified], v.Options[0].Checks);
        Assert.False(v.Options[1].Confirmed);
        Assert.Equal([SourceCheck.NotFound], v.Options[1].Checks);
        Assert.Equal("A", v.RecommendOption);
        var start = Assert.Single(_online.Starts);
        Assert.Equal("أحسن لابتوب للبرمجة؟", start.Input);
        Assert.Equal(ResearchReport.Instructions, start.Instructions);
        Assert.Equal($"sahar-{job.Id}-1", start.Key);
        Assert.NotNull(start.Session);
        Assert.Equal(JobInfo.From(job), JobInfo.From(_ledger.Get(job.Id)!));   // persisted
        Assert.Contains(_changes, c => c.State == JobState.Running);
        Assert.Contains(_changes, c => c.State == JobState.Verifying);
        Assert.Equal(JobState.Ready, _changes[^1].State);
    }

    // ---- «المقر», the live island: what is really being done this moment ----

    [Fact]
    public async Task Doing_FollowsHermesOwnEvents_ThenThePages_ThenNothing()
    {
        _online.Outputs.Add(GoodReport);
        _online.Script = (_, _) => [Started("web_search", "d1"), Completed("web_search"), Started("web_extract", "d2"), Completed("web_extract"),
            new("message.delta", null, null), new("message.delta", null, null), Done];

        var job = await RunNew();

        Assert.Equal(JobState.Ready, job.State);
        Assert.Equal([null, "search", "read", "write", "check", null], _does.Select(d => d.What));
        Assert.All(_does, d => Assert.Equal(job.Id, d.Id));
    }

    [Fact]
    public async Task Doing_ARepairRun_OnlyWrites()
    {
        _online.Outputs.AddRange(["not a report", GoodReport]);
        _online.Script = (run, _) => run == "r1" ? [Started("web_search", "d1"), Completed("web_search"), Done] : [Done];

        await RunNew();

        Assert.Equal([null, "search", "write", "check", null], _does.Select(d => d.What));
    }

    /// <summary>Hermes went away before the run began: the ledger keeps the job running (the same key finds it later), and nobody works on it.</summary>
    [Fact]
    public async Task Doing_HermesAway_TheJobStaysRunning_ButNothingIsDone()
    {
        _online.StartError = new HermesException("down");

        var job = await RunNew();

        Assert.Equal(JobState.Running, job.State);
        Assert.Equal([null], _does.Select(d => d.What));
    }

    /// <summary>Hermes falls after a page was opened: at the first call it does not answer nobody reads any more (not half a minute
    /// later), and once it answers that the run goes on, he is back at what he was doing.</summary>
    [Fact]
    public async Task Doing_HermesFallsMidRun_NothingIsDoneAtOnce_ThenTheSameWordWhenItIsBack()
    {
        _online.Script = (_, _) => [Started("web_extract", "d1"), FakeHermes.Drop];
        _online.StatusBehaviour = (_, n, _) => n switch
        {
            1 => Task.FromException<HermesRun>(new HermesException("down")),
            2 => Task.FromResult(new HermesRun("running", null, null, [], null)),
            _ => Task.FromResult(new HermesRun("completed", GoodReport, null, [], null)),
        };

        var job = await RunNew();

        Assert.Equal(JobState.Ready, job.State);
        Assert.Equal([null, "search", "read", null, "read", "check", null], _does.Select(d => d.What));
    }

    [Fact]
    public async Task Doing_ANewTry_StartsFromNothing_NotFromTheLastWord()
    {
        _online.Outputs.AddRange(["", GoodReport]);
        _online.Script = (run, _) => run == "r1" ? [Started("web_extract", "d1")] : [Started("web_search", "d2"), Completed("web_search"), Done];
        _online.StatusOf = run => run == "r1" ? new HermesRun("interrupted", null, null, [], null) : null;

        var job = await RunNew();

        Assert.Equal((JobState.Ready, 2), (job.State, job.Attempt));
        Assert.Equal([null, "search", "read", null, "search", "check", null], _does.Select(d => d.What));
    }

    [Fact]
    public async Task ExtraTool_RefusedBeforeStart()
    {
        _online.Tools = ["web_search", "web_extract", "terminal"];

        var job = await RunNew();

        Assert.Equal(JobState.Failed, job.State);
        Assert.Equal("tools-extra", job.Error);
        Assert.Empty(_online.Starts);
        Assert.Equal(25, _budget.Left);                  // nothing reserved
    }

    // ---- 0.32 item 4: «وقّف» while the pages are being checked ----

    private static readonly TimeSpan Soon = TimeSpan.FromSeconds(10);

    /// <summary>Every page waits here until its check is cancelled; the task completes once <paramref name="after"/> of them are open.</summary>
    private Task HoldPages(int after, Action asked)
    {
        var open = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int n = 0;
        _gate = async ct =>
        {
            asked();
            if (Interlocked.Increment(ref n) == after) open.TrySetResult();
            await Task.Delay(Timeout.Infinite, ct);
        };
        return open.Task.WaitAsync(Soon);
    }

    [Fact(Timeout = 30_000)]
    public async Task Stop_WhileVerifying_IsStopped_LateReadyDropped()
    {
        _online.Outputs.Add(GoodReport);
        int asked = 0;
        var open = HoldPages(1, () => Interlocked.Increment(ref asked));
        var id = _runner.Start("q", 10);
        var run = _runner.RunAsync(id, CancellationToken.None);
        await open;

        _runner.Stop(id);

        Assert.Equal(JobState.Stopped, _ledger.Get(id)!.State);                   // at once
        var after = await run.WaitAsync(Soon);                                    // the flow ends
        Assert.Equal(JobState.Stopped, after.State);
        Assert.Null(after.Error);
        lock (_changes)
        {
            Assert.DoesNotContain(_changes, j => j.State == JobState.Ready);
            Assert.Equal(JobState.Stopped, _changes[^1].State);
            Assert.Single(_changes, j => j.State == JobState.Stopped);            // told once
        }
        Assert.InRange(asked, 1, 2);                                              // no page after the two
        Assert.False(_runner.Busy);
        Assert.Equal(25 - 1, _budget.Left);                                       // the run was settled before, nothing more
    }

    [Fact(Timeout = 30_000)]
    public async Task Stop_WhileVerifying_OpensNoFurtherPage()
    {
        var sources = string.Join(',', Enumerable.Range(0, 24).Select(i => $$"""{"url":"https://a.example/{{i}}","quote":"the battery lasts for twelve hours easily"}"""));
        _online.Outputs.Add($$"""{"options":[{"id":"A","title":"أ","summary":"s","pros":[],"cons":[],"sources":[{{sources}}]}],"recommendation":{"option":"A","why":"w"},"gaps":[]}""");
        int asked = 0;
        var open = HoldPages(6, () => Interlocked.Increment(ref asked));   // six at a time: the other 18 wait for a slot
        var id = _runner.Start("q", 10);
        var run = _runner.RunAsync(id, CancellationToken.None);
        await open;

        _runner.Stop(id);

        Assert.Equal(JobState.Stopped, (await run.WaitAsync(Soon)).State);
        Assert.Equal(6, asked);
    }

    /// <summary>The report's write is out and its pages are not asked yet: «وقّف» there still stops it, and he hears «stopped» last.</summary>
    [Fact(Timeout = 30_000)]
    public async Task Stop_RightAfterVerifyingIsWritten_NoPageIsOpened()
    {
        _online.Outputs.Add(GoodReport);
        int asked = 0;
        _gate = _ => { asked++; return Task.CompletedTask; };
        _onChange = j => { if (j.State == JobState.Verifying) _runner.Stop(j.Id); };

        var job = await RunNew();

        Assert.Equal(JobState.Stopped, job.State);
        Assert.Equal(0, asked);
        Assert.Equal([JobState.Verifying, JobState.Stopped], _changes.TakeLast(2).Select(j => j.State));
    }

    /// <summary>Asked while the job still reads «running» and the report is already here: the ask is not lost in the check.</summary>
    [Fact(Timeout = 30_000)]
    public async Task Stop_AsTheReportArrives_IsNotLost()
    {
        var id = _runner.Start("q", 10);
        int asked = 0;
        _gate = _ => { asked++; return Task.CompletedTask; };
        _online.StatusOf = _ => { _runner.Stop(id); return new HermesRun("completed", GoodReport, null, [], null); };

        var job = await _runner.RunAsync(id, CancellationToken.None);

        Assert.Equal(JobState.Stopped, job.State);
        Assert.Equal(JobState.Stopped, _ledger.Get(id)!.State);
        Assert.Equal(0, asked);
        Assert.Equal(0, job.Reserved);
    }

    /// <summary>Every page answered and «ready» is about to be written: the stop came first, so it wins.</summary>
    [Fact(Timeout = 30_000)]
    public async Task Stop_AfterTheLastPage_BeforeReady_Wins()
    {
        _online.Outputs.Add(GoodReport);
        var id = _runner.Start("q", 10);
        _onLog = l => { if (l == $"job: {id} sources verified=1 not-found=1 unreachable=0") _runner.Stop(id); };

        var job = await _runner.RunAsync(id, CancellationToken.None);

        Assert.Equal(JobState.Stopped, job.State);
        Assert.Equal(JobState.Stopped, _ledger.Get(id)!.State);
        Assert.DoesNotContain(_changes, j => j.State == JobState.Ready);
    }

    [Fact(Timeout = 30_000)]
    public async Task Stop_WhileVerifying_BoxBusy_TheFlowWritesIt()
    {
        _online.Outputs.Add(GoodReport);
        var open = HoldPages(1, () => { });
        var id = _runner.Start("q", 10);
        var run = _runner.RunAsync(id, CancellationToken.None);
        await open;
        _box.FailJobWrites = 1;

        _runner.Stop(id);

        Assert.Equal(JobState.Stopped, (await run.WaitAsync(Soon)).State);
        Assert.Equal(JobState.Stopped, _ledger.Get(id)!.State);
        lock (_changes) Assert.Single(_changes, j => j.State == JobState.Stopped);
    }

    [Fact(Timeout = 30_000)]
    public async Task Stop_WhileVerifying_TheNextJobRuns()
    {
        _online.Outputs.Add(GoodReport);
        _online.Outputs.Add(GoodReport);
        var open = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var go = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _gate = ct => { open.TrySetResult(); return go.Task.WaitAsync(ct); };
        var first = _runner.Start("q", 10);
        _now = _now.AddSeconds(1);
        var second = _runner.Start("q2", 10);
        var pump = _runner.ResumeAsync(CancellationToken.None);
        await open.Task.WaitAsync(Soon);

        _runner.Stop(first);
        go.SetResult();
        await pump.WaitAsync(Soon);

        Assert.Equal(JobState.Stopped, _ledger.Get(first)!.State);
        Assert.Equal(JobState.Ready, _ledger.Get(second)!.State);
    }

    /// <summary>A job left in the check by a restart, not picked up yet: stopped at once.</summary>
    [Fact]
    public void Stop_VerifyingAndNotPickedUpYet_IsStopped()
    {
        var job = _ledger.Add("research", "q", 10);
        _ledger.Move(job.Id, JobState.Running);
        _ledger.Move(job.Id, JobState.Verifying);

        _runner.Stop(job.Id);

        Assert.Equal(JobState.Stopped, _ledger.Get(job.Id)!.State);
        Assert.Equal(JobState.Stopped, Assert.Single(_changes).State);
    }

    [Fact(Timeout = 30_000)]
    public async Task MindQuits_WhileVerifying_StaysVerifying()
    {
        _online.Outputs.Add(GoodReport);
        var open = HoldPages(1, () => { });
        using var quit = new CancellationTokenSource();
        var id = _runner.Start("q", 10);
        var run = _runner.RunAsync(id, quit.Token);
        await open;

        quit.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(Soon));
        Assert.Equal(JobState.Verifying, _ledger.Get(id)!.State);
        Assert.DoesNotContain(_changes, j => j.State == JobState.Stopped);
        _gate = null;
        await _runner.ResumeAsync(CancellationToken.None);                        // the next start goes on
        Assert.Equal(JobState.Ready, _ledger.Get(id)!.State);
    }

    // ---- 0.32 item 5, decision 3: «محلي فقط» stops research; owner 24/12/2026: not one he asked for that her big local brain can do ----

    [Fact]
    public async Task LocalOnly_HisAsk_RunsOnTheBigLocalBrain()
    {
        _localOnly = true;
        _bigReady = true;
        _local.Outputs.Add(GoodReport);
        var job = await RunNew();
        Assert.Equal((JobState.Ready, JobBrain.Local), (job.State, job.Brain!.Value));
        Assert.True(job.Verified!.Options[0].Confirmed);                          // the pages it names are opened too
        Assert.Empty(_online.Starts);
        Assert.Equal(25, _budget.Left);
        Assert.False(job.QuotaOut);                                               // no «خلصت حصة اليوم»: it is not why
    }

    // ---- 25/12, his plan of 22/12: «إذن لكل بحث، والباقي بيضل محلي» ----

    [Fact]
    public async Task LocalOnly_HisLeave_ThisSearchGoesOnline()
    {
        _localOnly = true;
        _brains = () => Facts with { HasLocalKey = false };
        _online.Outputs.Add(GoodReport);
        var job = await _runner.RunAsync(_runner.Start("q", 10, onlineOk: true), CancellationToken.None);
        Assert.Equal((JobState.Ready, JobBrain.Online), (job.State, job.Brain!.Value));
        Assert.True(job.Verified!.Options[0].Confirmed);
        Assert.True(_ledger.Get(job.Id)!.OnlineOk);                               // kept with the job: a restart does not lose his yes
        var other = await RunNew();                                               // the next one has no leave of its own
        Assert.Equal((JobState.Queued, "local-only"), (other.State, other.Error));
        Assert.Single(_online.Starts);
    }

    [Fact]
    public async Task LocalOnly_HisLeave_NotForTheExam_NorWithUnreadableSettings()
    {
        (_localOnly, _his) = (true, false);
        var exam = await _runner.RunAsync(_runner.Start("q", 10, onlineOk: true), CancellationToken.None);
        Assert.Equal((JobState.Queued, "local-only"), (exam.State, exam.Error));
        (_localOnly, _his) = (null, true);
        var blind = await _runner.RunAsync(_runner.Start("q", 10, onlineOk: true), CancellationToken.None);
        Assert.Equal((JobState.Queued, "local-only"), (blind.State, blind.Error));
        Assert.Empty(_online.Starts);
    }

    /// <summary>«محلي فقط» read again under a run he gave leave to, or turned on again: it goes on.</summary>
    [Fact(Timeout = 30_000)]
    public async Task LocalOnly_MidRun_HisLeave_GoesOnOnline()
    {
        _online.Outputs.Add(GoodReport);
        _online.Script = (_, _) => [Started("web_search", "d1"), FakeHermes.HookEv, Completed("web_search"), Done];
        _online.Hook = () => _localOnly = true;
        var job = await _runner.RunAsync(_runner.Start("q", 10, onlineOk: true), CancellationToken.None);
        Assert.Equal((JobState.Ready, null), (job.State, job.Error));
        Assert.Empty(_online.Stopped);
    }

    /// <summary>Hermes went away before the run id came: the attempt his leave covers keeps its key and its brain.</summary>
    [Fact]
    public async Task LocalOnly_HisLeave_AnAttemptHeld_GoesOnWithItsKey()
    {
        _localOnly = true;
        _brains = () => Facts with { HasLocalKey = false };
        _online.Outputs.Add(GoodReport);
        var id = _runner.Start("q", 10, onlineOk: true);
        _ledger.Move(id, JobState.Running, j => j with { Brain = JobBrain.Online, Reserved = JobBudget.Reserve, SessionId = "sahar-" + id });
        _ledger.Move(id, JobState.Queued, j => j with { Error = "down" });
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal((JobState.Ready, 1), (_ledger.Get(id)!.State, _ledger.Get(id)!.Attempt));
        Assert.Equal($"sahar-{id}-1", Assert.Single(_online.Starts).Key);
    }

    /// <summary>«هالمرة»: «ابحثي أعمق بهاد» is a new search, so the yes he gave to the first one is not its yes; its own is.</summary>
    [Fact]
    public async Task LocalOnly_Deeper_NeedsItsOwnLeave()
    {
        _online.Outputs.Add(GoodReport);
        var first = await _runner.RunAsync(_runner.Start("q", 10, onlineOk: true), CancellationToken.None);
        Assert.False(_ledger.Get(_runner.StartDeeper(first.Id, "A", 10)!)!.OnlineOk);
        Assert.True(_ledger.Get(_runner.StartDeeper(first.Id, "A", 10, onlineOk: true)!)!.OnlineOk);
    }

    /// <summary>His yes came when nothing here could do it; if her big brain can by the time the search starts, nothing has to go out.</summary>
    [Fact]
    public async Task LocalOnly_HisLeave_HerOwnBrainFirstWhenItCan()
    {
        (_localOnly, _bigReady) = (true, true);
        _local.Outputs.Add(GoodReport);
        var job = await _runner.RunAsync(_runner.Start("q", 10, onlineOk: true), CancellationToken.None);
        Assert.Equal((JobState.Ready, JobBrain.Local), (job.State, job.Brain!.Value));
        Assert.Empty(_online.Starts);
    }

    [Fact]
    public async Task LocalOnly_NotHis_NothingGoesOut()
    {
        (_his, _localOnly, _bigReady) = (false, true, true);
        var id = _runner.Start("q", 10);
        for (var i = 0; i < 3; i++) await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal((JobState.Queued, "local-only"), (_ledger.Get(id)!.State, _ledger.Get(id)!.Error));
        Assert.Equal((0, 0, 0), (_online.HealthCalls, _local.HealthCalls, _probes));
        Assert.Empty(_local.Starts);
    }

    /// <summary>Turned on under a run on her local brain: his goes on, the exam's stops.</summary>
    [Theory(Timeout = 30_000)]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LocalOnly_MidRun_OnHerLocalBrain(bool his)
    {
        (_his, _bigReady) = (his, true);
        _budget.MarkQuotaHit();                                                   // so the local brain took it
        _local.Outputs.Add(GoodReport);
        _local.Script = (_, _) => [Started("web_search", "d1"), FakeHermes.HookEv, Completed("web_search"), Done];
        _local.Hook = () => _localOnly = true;
        var job = await RunNew();
        Assert.Equal(his ? (JobState.Ready, null) : (JobState.Queued, "local-only"), (job.State, job.Error));
        Assert.Equal(his ? [] : ["r1"], _local.Stopped);
    }

    /// <summary>His search was on the online brain when he turned it on: that run stops, and her big local brain takes it.</summary>
    [Fact(Timeout = 30_000)]
    public async Task LocalOnly_MidRun_OnlineRun_GoesOnLocally()
    {
        _bigReady = true;
        _online.Script = (_, _) => [Started("web_search", "d1"), FakeHermes.HookEv, FakeHermes.Hang];
        _online.Hook = () => _localOnly = true;
        var job = await RunNew();
        Assert.Equal((JobState.Queued, "local-only"), (job.State, job.Error));
        Assert.Equal(["r1"], _online.Stopped);
        _local.Outputs.Add(GoodReport);
        await _runner.ResumeAsync(CancellationToken.None);
        var after = _ledger.Get(job.Id)!;
        Assert.Equal((JobState.Ready, JobBrain.Local), (after.State, after.Brain!.Value));
        Assert.Single(_online.Starts);
    }

    /// <summary>It held an attempt for the online brain when he turned it on (Hermes away before the run id came: waiting, or left running;
    /// or parked right after the reservation): the attempt is settled with its brain, and her big local brain takes the search.</summary>
    [Theory(Timeout = 30_000)]
    [InlineData("waiting")]
    [InlineData("running")]
    [InlineData("parked")]
    public async Task LocalOnly_AnOnlineAttemptHeld_GoesOnLocally(string how)
    {
        _bigReady = true;
        string id;
        if (how == "parked")
        {
            _onChange = j => { if (j is { State: JobState.Running, Reserved: > 0, RunId: null, Brain: JobBrain.Online }) _localOnly = true; };
            id = (await RunNew()).Id;
        }
        else
        {
            _online.StartError = new HermesException("down");
            id = (await RunNew()).Id;
            Assert.Equal((JobState.Running, JobBudget.Reserve), (_ledger.Get(id)!.State, _ledger.Get(id)!.Reserved));
            if (how == "waiting") _ledger.Move(id, JobState.Queued, j => j with { Error = "down" });
            _localOnly = true;
        }
        _local.Outputs.Add(GoodReport);
        for (var i = 0; i < 3; i++) await _runner.ResumeAsync(CancellationToken.None);
        var after = _ledger.Get(id)!;
        Assert.Equal((JobState.Ready, null, JobBrain.Local), (after.State, after.Error, after.Brain));
        Assert.Equal(25 - 1, _budget.Left);                                       // settled once: 1, it may have started
        Assert.Equal(how == "parked" ? 0 : 1, _online.Starts.Count);
    }

    /// <summary>25/12: the attempt given back may have started (its answer was lost): with the same key Hermes gave the old run back for the
    /// next try. A new key, and it is not one of the three tries.</summary>
    [Fact(Timeout = 30_000)]
    public async Task LocalOnly_AnOnlineAttemptGivenBack_TheNextTryHasItsOwnKey()
    {
        _online.StartError = new HermesException("down");
        var id = (await RunNew()).Id;
        var first = _ledger.Get(id)!;
        Assert.Equal(JobBudget.Reserve, first.Reserved);
        _localOnly = true;
        for (var i = 0; i < 2; i++) await _runner.ResumeAsync(CancellationToken.None);
        var back = _ledger.Get(id)!;
        Assert.Equal((JobState.Queued, 0), (back.State, back.Reserved));
        Assert.NotEqual(first.IdempotencyKey, back.IdempotencyKey);
        Assert.Equal(first.Attempt - first.QuotaRetries, back.Attempt - back.QuotaRetries);
        _localOnly = false;
        _online.StartError = null;
        _online.Outputs.AddRange([GoodReport, GoodReport]);                        // one a start, the lost one counted
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal((JobState.Ready, JobBrain.Online), (_ledger.Get(id)!.State, _ledger.Get(id)!.Brain));
        Assert.NotEqual(_online.Starts[0].Key, _online.Starts[^1].Key);
    }

    /// <summary>The same with no brain here to take it: settled once, told once, and never shown as running.</summary>
    [Fact]
    public async Task LocalOnly_AnOnlineAttemptHeld_NoLocalBrain_WaitsSettled()
    {
        _online.StartError = new HermesException("down");
        var id = (await RunNew()).Id;
        _ledger.Move(id, JobState.Queued, j => j with { Error = "down" });
        _localOnly = true;
        _changes.Clear();
        for (var i = 0; i < 3; i++) await _runner.ResumeAsync(CancellationToken.None);
        var after = _ledger.Get(id)!;
        Assert.Equal((JobState.Queued, "local-only", 0, null), (after.State, after.Error, after.Reserved, after.Brain));
        Assert.Equal(25 - 1, _budget.Left);
        Assert.Single(_changes);
    }

    [Fact(Timeout = 30_000)]
    public async Task LocalOnly_MidRun_StopsSettlesAndQueues()
    {
        _online.Script = (_, _) => [Started("web_search", "d1"), FakeHermes.HookEv, FakeHermes.Hang];
        _online.Hook = () => _localOnly = true;

        var j = await RunNew();

        Assert.Equal((JobState.Queued, "local-only"), (j.State, j.Error));
        Assert.Equal(["r1"], _online.Stopped);
        Assert.Equal(0, j.Reserved);
        Assert.Null(j.RunId);
        Assert.Equal(2, j.Attempt);
        Assert.Equal(1, j.QuotaRetries);                                          // not one of the 3 tries
        var left = _budget.Left;
        Assert.Equal(25 - 1, left);
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal(left, _budget.Left);                                         // settled once, nothing new
        Assert.Single(_online.Starts);
        _localOnly = false;
        _online.Hook = null;
        _online.Outputs.Add("");
        _online.Outputs.Add(GoodReport);
        _online.Script = (_, _) => [Done];
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal(JobState.Ready, _ledger.Get(j.Id)!.State);
        Assert.NotEqual(_online.Starts[0].Key, _online.Starts[1].Key);            // with the old key Hermes answers with the stopped run
    }

    [Theory]
    [InlineData(true)]
    [InlineData(null)]
    public async Task LocalOnly_Queued_AsksNobody(bool? now)
    {
        _localOnly = now;
        _online.Health = "down";
        int woken = 0;
        _wake = () => { woken++; return "ok"; };
        var id = _runner.Start("q", 10);
        for (var i = 0; i < 3; i++) await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal((JobState.Queued, "local-only"), (_ledger.Get(id)!.State, _ledger.Get(id)!.Error));
        Assert.Equal((0, 0, 0), (_online.HealthCalls, _probes, woken));
        Assert.Empty(_online.Starts);
        Assert.Single(_changes);                                                  // told once, and never shown as running
        Assert.Equal(1 + 1, _box.JobWrites);                                      // the queueing, and the code once
    }

    [Fact]
    public async Task LocalOnly_SlowNetJob_DoesNotProbe()
    {
        _slowNet = true;
        var job = await RunNew();
        Assert.Equal("slow-net", job.Error);
        int probes = _probes, health = _online.HealthCalls;
        _localOnly = true;
        for (var i = 0; i < 3; i++) await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal((probes, health), (_probes, _online.HealthCalls));
        Assert.Equal("local-only", _ledger.Get(job.Id)!.Error);
        _localOnly = false;
        _slowNet = false;
        _online.Outputs.Add(GoodReport);
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal(JobState.Ready, _ledger.Get(job.Id)!.State);
    }

    /// <summary>Turned on while the fixed check is asked: the network is not probed, nothing is reserved or sent.</summary>
    [Fact]
    public async Task LocalOnly_DuringTheCheck_NoProbe_NothingStarts()
    {
        _online.OnTools = () => _localOnly = true;
        var job = await RunNew();
        Assert.Equal((JobState.Queued, "local-only"), (job.State, job.Error));
        Assert.Equal(0, _probes);
        Assert.Empty(_online.Starts);
        Assert.Equal(25, _budget.Left);
        Assert.Equal(1, job.Attempt);
    }

    [Fact]
    public async Task LocalOnly_AfterTheReservation_NothingStarts()
    {
        _onChange = j => { if (j is { State: JobState.Running, Reserved: > 0, RunId: null }) _localOnly = true; };
        var job = await RunNew();
        Assert.Equal((JobState.Queued, "local-only"), (job.State, job.Error));
        Assert.Empty(_online.Starts);
        Assert.Equal(0, job.Reserved);
    }

    [Fact(Timeout = 30_000)]
    public async Task LocalOnly_WhileTheRunStarts_TheRunIsStopped()
    {
        _online.OnStart = () => _localOnly = true;
        _online.Script = (_, _) => [Started("web_search", "d1"), Completed("web_search"), Done];
        var job = await RunNew();
        Assert.Equal((JobState.Queued, "local-only"), (job.State, job.Error));
        Assert.Equal(["r1"], _online.Stopped);
        Assert.Equal(0, _online.Consumed);
        Assert.Equal(0, job.Reserved);
    }

    /// <summary>Turned on while the time limit stops the main run: no «write what you have» run is sent.</summary>
    [Fact(Timeout = 30_000)]
    public async Task LocalOnly_BeforeTheFinishRun_ItIsNotSent()
    {
        _online.Script = (run, _) => run == "r1" ? [Started("web_search", "d1"), FakeHermes.Jump(TimeSpan.FromMinutes(11)), FakeHermes.Hang] : [Done];
        _online.Advance = d => _now += d;
        _online.OnStop = () => _localOnly = true;
        var job = await RunNew();
        Assert.Equal((JobState.Queued, "local-only"), (job.State, job.Error));
        Assert.Single(_online.Starts);
        Assert.Equal(0, job.Reserved);
        Assert.Equal(2, job.Attempt);
    }

    [Theory(Timeout = 30_000)]
    [InlineData(null)]
    [InlineData("f9")]
    public async Task LocalOnly_RunLeftFromBefore_IsStopped(string? finishRun)
    {
        var job = RunningSince("r9", "s9", finishRun: finishRun);
        _localOnly = true;
        await _runner.ResumeAsync(CancellationToken.None);
        var after = _ledger.Get(job.Id)!;
        Assert.Equal((JobState.Queued, "local-only"), (after.State, after.Error));
        Assert.Equal([finishRun ?? "r9"], _online.Stopped);
        Assert.Empty(_online.Starts);
        Assert.Equal((0, 2), (after.Reserved, after.Attempt));
        Assert.Null(after.FinishRunId);
    }

    /// <summary>A settings file that cannot be read for a moment is the kill switch's case: it never stops a run by itself.</summary>
    [Fact(Timeout = 30_000)]
    public async Task LocalOnly_UnreadableMidRun_KeepsRunning()
    {
        _online.Outputs.Add(GoodReport);
        _online.Script = (_, _) => [Started("web_search", "d1"), FakeHermes.HookEv, Completed("web_search"), Done];
        _online.Hook = () => _localOnly = null;
        Assert.Equal(JobState.Ready, (await RunNew()).State);
        Assert.Empty(_online.Stopped);
    }

    /// <summary>Bug 3: his stop, then «اكتب يلي عندك» in the same moment: the stop stays (Finish must not overwrite a pending Stop).</summary>
    [Fact(Timeout = 30_000)]
    public async Task Stop_ThenFinish_StillStops()
    {
        var id = _runner.Start("q", 10);
        _online.Outputs.Add(GoodReport);
        _online.Script = (run, _) => run == "r1" ? [Started("web_search", "d1"), FakeHermes.HookEv, FakeHermes.Hang] : [Done];   // a finish run, if it starts, ends
        _online.OnStart = () => { _runner.Stop(id); _runner.Finish(id); };
        var job = await _runner.RunAsync(id, CancellationToken.None);
        Assert.Equal(JobState.Stopped, job.State);
        Assert.Single(_online.Starts);
        Assert.Equal(["r1"], _online.Stopped);
    }

    /// <summary>Bug 3: his stop while the finish run is starting stops that run too.</summary>
    [Fact(Timeout = 30_000)]
    public async Task Stop_DuringFinishRun_StopsTheFinishRun()
    {
        var id = _runner.Start("q", 10);
        _online.Script = (run, _) => run == "r1" ? [Started("web_search", "d1"), FakeHermes.Jump(TimeSpan.FromMinutes(11)), FakeHermes.Hang] : [FakeHermes.Hang];
        _online.Advance = d => _now += d;
        _online.OnStart = () => { if (_online.Starts.Count == 2) _runner.Stop(id); };
        var job = await _runner.RunAsync(id, CancellationToken.None);
        Assert.Contains("r2", _online.Stopped);
        Assert.Equal(JobState.Stopped, job.State);
    }

    [Fact(Timeout = 30_000)]
    public async Task LocalOnly_AndHisStop_HisStopWins()
    {
        var id = _runner.Start("q", 10);
        _online.Script = (_, _) => [Started("web_search", "d1"), FakeHermes.HookEv, FakeHermes.Hang];
        _online.Hook = () => { _runner.Stop(id); _localOnly = true; };
        var job = await _runner.RunAsync(id, CancellationToken.None);
        Assert.Equal((JobState.Stopped, (string?)null), (job.State, job.Error));
    }

    /// <summary>Turned on once the run is over, before its pages are checked: his are opened, the exam's are not.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task LocalOnly_Verify_OpensHisPagesOnly(bool his)
    {
        _his = his;
        _online.Outputs.Add(GoodReport);
        _onChange = j => { if (j.State == JobState.Verifying) _localOnly = true; };
        int asked = 0;
        _gate = _ => { asked++; return Task.CompletedTask; };
        var job = await RunNew();
        Assert.Equal(JobState.Ready, job.State);
        Assert.Equal(his, asked > 0);
        if (!his) Assert.All(job.Verified!.Options, o => Assert.Equal([SourceCheck.Unreachable], o.Checks));
    }

    [Fact]
    public async Task NoWeb_Recheck_IsNotUsedUp()
    {
        _pages.Remove("https://a.example/page");
        _online.Outputs.Add(GoodReport);
        var job = await RunNew();
        _now += TimeSpan.FromMinutes(15);
        _localOnly = null;                                                        // the settings cannot be read: no page is opened
        int asked = 0;
        _gate = _ => { asked++; return Task.CompletedTask; };
        Assert.Empty(await _runner.RecheckAsync(CancellationToken.None));
        Assert.Equal((0, 0), (_ledger.Get(job.Id)!.Rechecks, asked));
        _localOnly = false;
        _gate = _ => { asked++; _localOnly = null; return Task.CompletedTask; };  // in the middle of it
        Assert.Empty(await _runner.RecheckAsync(CancellationToken.None));
        Assert.Equal(0, _ledger.Get(job.Id)!.Rechecks);
        _localOnly = false;
        _gate = null;
        await _runner.RecheckAsync(CancellationToken.None);
        Assert.Equal(1, _ledger.Get(job.Id)!.Rechecks);
    }

    // ---- 0.32 items 6, 7: the right brain, no endless retry, no blocked queue ----

    [Fact]
    public async Task NoOnlineKey_UsesLocal()
    {
        _brains = () => Facts with { HasOnlineKey = false };
        _bigReady = true;
        _local.Outputs.Add(GoodReport);
        var job = await RunNew();
        Assert.Equal((JobState.Ready, JobBrain.Local), (job.State, job.Brain!.Value));
        Assert.Empty(_online.Starts);
        Assert.Single(_local.Starts);
        Assert.Equal(25, _budget.Left);
    }

    [Fact]
    public void Held_Codes()
    {
        Assert.All(new[] { "local-only", "no-brain", "local-busy" }, c => Assert.True(JobRunner.Held(c) && JobRunner.Waits(c)));
        Assert.All(new[] { "down", "no-hermes", "not-started", "slow-net", "killed", "quota", null }, c => Assert.False(JobRunner.Held(c)));
    }

    [Fact]
    public async Task NoBrain_WaitsQuietly_ToldOnce()
    {
        _brains = () => Facts with { HasOnlineKey = false, HasLocalKey = false };
        var id = _runner.Start("q", 10);
        for (var i = 0; i < 5; i++) await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal((JobState.Queued, "no-brain"), (_ledger.Get(id)!.State, _ledger.Get(id)!.Error));
        Assert.Equal(0, _online.HealthCalls);
        Assert.Single(_changes);
        Assert.Equal("no-brain", _changes[0].Error);
        Assert.Equal(1 + 1, _box.JobWrites);
        _brains = null;                                                           // he saved a key
        _online.Outputs.Add(GoodReport);
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal(JobState.Ready, _ledger.Get(id)!.State);
    }

    private BrainInputs LocalBusy() => Facts with { HasOnlineKey = false, BigModelPresent = true, RamGuardOk = false };

    /// <summary>Review M2: no room for the big model now: the job waits, told once, the ones behind it are looked at too, and it goes
    /// on by itself once there is room.</summary>
    [Fact]
    public async Task LocalBusy_WaitsQuietly_GoesOnByItself()
    {
        _brains = LocalBusy;
        var a = _runner.Start("a", 10);
        _now = _now.AddSeconds(1);
        var b = _runner.Start("b", 10);
        for (var i = 0; i < 5; i++) await _runner.ResumeAsync(CancellationToken.None);
        Assert.All(new[] { a, b }, id => Assert.Equal((JobState.Queued, "local-busy"), (_ledger.Get(id)!.State, _ledger.Get(id)!.Error)));
        Assert.Equal((2, 0), (_changes.Count, _bigLoadCalls));
        _brains = () => LocalBusy() with { RamGuardOk = true };
        _local.Outputs.Add(GoodReport);
        _local.Outputs.Add(GoodReport);
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.All(new[] { a, b }, id => Assert.Equal((JobState.Ready, JobBrain.Local), (_ledger.Get(id)!.State, _ledger.Get(id)!.Brain)));
    }

    /// <summary>It turned busy between the move to running and the attempt: back in the queue, never a loop.</summary>
    [Fact]
    public async Task LocalBusy_FoundInTheAttempt_IsQueuedOnce()
    {
        var id = _runner.Start("q", 10);
        _ledger.Move(id, JobState.Running);   // left running with no run
        _brains = LocalBusy;
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal((JobState.Queued, "local-busy"), (_ledger.Get(id)!.State, _ledger.Get(id)!.Error));
        Assert.Single(_changes);
        Assert.Equal((0, 0), (_online.HealthCalls, _local.HealthCalls));
    }

    /// <summary>Review (a): the local brain took it because the online quota is out, or because it is the only one with a key.</summary>
    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public async Task Local_KnowsWhetherTheQuotaIsOut(bool onlineKey, bool quotaOut)
    {
        _bigReady = true;
        if (onlineKey) _budget.MarkQuotaHit();
        else _brains = () => Facts with { HasOnlineKey = false };
        _local.Outputs.Add(GoodReport);
        var j = await RunNew();
        Assert.Equal((JobState.Ready, JobBrain.Local, quotaOut), (j.State, j.Brain, j.QuotaOut));
        lock (_changes) Assert.All(_changes.Where(c => c.Brain == JobBrain.Local), c => Assert.Equal(quotaOut ? 1 : 0, JobInfo.From(c).QuotaOut));
    }

    /// <summary>«مين أول بالبحث»: her big brain was chosen first, not because the quota ran out: never marked.</summary>
    [Fact]
    public async Task LocalFirst_JobNotMarkedQuotaOut()
    {
        _bigReady = true;
        _brains = () => Facts with { LocalFirst = true };
        _local.Outputs.Add(GoodReport);
        var j = await RunNew();
        Assert.Equal((JobState.Ready, JobBrain.Local, false), (j.State, j.Brain, j.QuotaOut));
    }

    /// <summary>A held job never asks Hermes for its health, on either profile, and never starts it; whatever it waited for before.</summary>
    [Theory]
    [InlineData("local-only", null)] [InlineData("local-only", "down")] [InlineData("local-only", "slow-net")] [InlineData("local-only", "no-brain")]
    [InlineData("no-brain", null)] [InlineData("no-brain", "down")] [InlineData("no-brain", "slow-net")] [InlineData("no-brain", "local-only")]
    [InlineData("local-busy", null)] [InlineData("local-busy", "down")] [InlineData("local-busy", "slow-net")] [InlineData("local-busy", "no-brain")]
    public async Task Held_NeverAsksHermesHealth(string held, string? before)
    {
        _online.Health = _local.Health = "down";
        int woken = 0;
        _wake = () => { woken++; return "ok"; };
        var id = _runner.Start("q", 10);
        if (before is not null) _ledger.WaitsFor(id, before);
        if (held == "local-only") _localOnly = true;
        else if (held == "local-busy") _brains = LocalBusy;
        else _brains = () => Facts with { HasOnlineKey = false, HasLocalKey = false };
        for (var i = 0; i < 4; i++) await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal((JobState.Queued, held), (_ledger.Get(id)!.State, _ledger.Get(id)!.Error));
        Assert.Equal((0, 0, 0, 0), (_online.HealthCalls, _local.HealthCalls, woken, _probes));
        Assert.Empty(_online.Starts);
        Assert.Empty(_local.Starts);
    }

    [Fact]
    public async Task LocalLoadFails_NotTriedAgainToday()
    {
        _brains = () => Facts with { HasOnlineKey = false };                      // only a local key: today's quota is whole
        _bigReady = true;
        _bigLoads = false;
        var j = await RunNew();
        Assert.Equal((JobState.PausedQuota, "local-failed"), (j.State, j.Error));
        Assert.Equal(new DateTimeOffset(2026, 12, 3, 0, 0, 0, TimeSpan.Zero), j.NotBefore);
        for (var i = 0; i < 10; i++) { _now = _now.AddMinutes(2); await _runner.ResumeAsync(CancellationToken.None); }
        Assert.Equal(1, _bigLoadCalls);
        _now = new(2026, 12, 2, 23, 59, 59, TimeSpan.Zero);
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal(1, _bigLoadCalls);
        _now = new(2026, 12, 3, 0, 1, 0, TimeSpan.Zero);
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal(2, _bigLoadCalls);
        Assert.Equal(new DateTimeOffset(2026, 12, 4, 0, 0, 0, TimeSpan.Zero), _ledger.Get(j.Id)!.NotBefore);
    }

    /// <summary>Each paused job is judged alone: a failed load goes on when its day has passed, though the quota is still short.</summary>
    [Fact]
    public async Task Requeue_EachPausedJobAlone()
    {
        _bigReady = true;
        _bigLoads = false;
        _brains = () => Facts with { HasOnlineKey = false };
        var failed = await RunNew();
        Assert.Equal("local-failed", failed.Error);
        _now = _now.AddDays(1);
        _bigLoads = true;
        _budget.MarkQuotaHit();
        _bigReady = false;
        _brains = null;
        var quota = await RunNew();
        Assert.Equal("quota", quota.Error);
        _bigReady = true;
        _local.Outputs.Add(GoodReport);
        await _runner.ResumeAsync(CancellationToken.None);
        var after = _ledger.Get(failed.Id)!;
        Assert.Equal((JobState.Ready, JobBrain.Local), (after.State, after.Brain!.Value));
        Assert.Null(after.NotBefore);
        Assert.Equal((JobState.PausedQuota, "quota"), (_ledger.Get(quota.Id)!.State, _ledger.Get(quota.Id)!.Error));
    }

    [Fact]
    public async Task HeldJob_DoesNotBlockTheNext()
    {
        var first = _ledger.Add("research", "q", 10);
        _ledger.Move(first.Id, JobState.Running);
        _ledger.Move(first.Id, JobState.Queued, j => j with { NotBefore = _now.AddDays(1) });
        _now = _now.AddSeconds(1);
        var second = _runner.Start("q2", 10);
        _online.Outputs.Add(GoodReport);
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal(JobState.Ready, _ledger.Get(second)!.State);
        Assert.Equal(JobState.Queued, _ledger.Get(first.Id)!.State);
        Assert.Single(_online.Starts);
        _now = _now.AddDays(1);                                                   // its time came
        _online.Outputs.Add(GoodReport);
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal(JobState.Ready, _ledger.Get(first.Id)!.State);
        Assert.Null(_ledger.Get(first.Id)!.NotBefore);
    }

    /// <summary>Both a run left from before and a queued job turn «no-brain» / «local-only»: the pass goes on to every job behind.</summary>
    [Fact]
    public async Task HeldJobs_EachGetsItsCode_InOnePass()
    {
        var running = RunningSince("r9", "s9");
        _now = _now.AddSeconds(1);
        var a = _runner.Start("a", 10);
        _now = _now.AddSeconds(1);
        var b = _runner.Start("b", 10);
        _localOnly = true;
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.All(new[] { running.Id, a, b }, id => Assert.Equal((JobState.Queued, "local-only"), (_ledger.Get(id)!.State, _ledger.Get(id)!.Error)));
        Assert.Empty(_online.Starts);
    }

    /// <summary>A wait that hits every job (Hermes away) still ends the pass at the first one.</summary>
    [Fact]
    public async Task HermesDown_StillEndsThePass()
    {
        _online.Health = "down";
        var first = _runner.Start("a", 10);
        _now = _now.AddSeconds(1);
        var second = _runner.Start("b", 10);
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal("down", _ledger.Get(first)!.Error);
        Assert.Null(_ledger.Get(second)!.Error);
        Assert.Equal(1, _online.HealthCalls);
    }

    /// <summary>Review I4: a runner without «محلي فقط», whose ask it is or the facts does not compile (no permissive default to forget).</summary>
    [Theory]
    [InlineData(nameof(JobRunner.LocalOnly))]
    [InlineData(nameof(JobRunner.His))]
    [InlineData(nameof(JobRunner.Brains))]
    public void LocalOnlyWiring_IsRequired(string member) =>
        Assert.True(typeof(JobRunner).GetProperty(member)!.IsDefined(typeof(RequiredMemberAttribute), false));

    [Fact]
    public async Task KeyBoxBusy_JobUnchanged()
    {
        var id = _runner.Start("q", 10);
        _brains = () => throw new IOException("key-busy");
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal((JobState.Queued, (string?)null), (_ledger.Get(id)!.State, _ledger.Get(id)!.Error));
        Assert.Empty(_changes);
        Assert.Equal(0, _online.HealthCalls);
        _brains = null;
        _online.Outputs.Add(GoodReport);
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal(JobState.Ready, _ledger.Get(id)!.State);
    }

    /// <summary>The key is read once, before the move to running: a box that turns busy right after never leaves the job half-way.</summary>
    [Fact]
    public async Task KeyBoxBusy_AfterTheMove_IsNotReadAgain()
    {
        int reads = 0;
        _brains = () => ++reads == 1 ? Facts : throw new IOException("key-busy");
        _online.Outputs.Add(GoodReport);
        Assert.Equal(JobState.Ready, (await RunNew()).State);
        Assert.Equal(1, reads);
    }

    // ---- 0.28 Task 0b: research without hands ----

    [Fact]
    public async Task HermesDown_SheStartsIt_AndTheJobRuns()
    {
        _online.Health = "down";
        _online.Outputs.Add(GoodReport);
        int wakes = 0;
        _wake = () => { wakes++; _online.Health = "ok"; return "ok"; };

        var job = await RunNew();

        Assert.Equal(JobState.Ready, job.State);
        Assert.Equal(1, wakes);
        Assert.DoesNotContain(_changes, c => c.Error == "down");   // he never hears it was down
    }

    [Fact]
    public async Task HermesUp_IsNeverStartedAgain()
    {
        _wake = () => throw new InvalidOperationException("started for nothing");
        _online.Outputs.Add(GoodReport);
        Assert.Equal(JobState.Ready, (await RunNew()).State);
    }

    [Theory]
    [InlineData("no-hermes")] [InlineData("not-started")]
    public async Task HermesCannotStart_WaitsWithItsOwnCode_ThenQuiet(string code)
    {
        _online.Health = "down";
        _wake = () => code;
        var job = await RunNew();
        Assert.Equal(JobState.Queued, job.State);
        Assert.Equal(code, job.Error);
        Assert.Empty(_online.Starts);
        Assert.Equal(25, _budget.Left);
        int before = _changes.Count;
        await _runner.ResumeAsync(CancellationToken.None);          // still down: nothing written, nothing sent
        Assert.Equal(before, _changes.Count);
        _online.Health = "ok";                                        // he fixed it
        _online.Outputs.Add(GoodReport);
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal(JobState.Ready, _ledger.Get(job.Id)!.State);
    }

    [Fact]
    public async Task SlowNetwork_WaitsBeforeAnyQuota_ThenGoesOn()
    {
        _slowNet = true;
        var job = await RunNew();
        Assert.Equal(JobState.Queued, job.State);
        Assert.Equal("slow-net", job.Error);
        Assert.Empty(_online.Starts);
        Assert.Equal(25, _budget.Left);
        int before = _changes.Count;
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal(before, _changes.Count);
        _slowNet = false;
        _online.Outputs.Add(GoodReport);
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.Equal(JobState.Ready, _ledger.Get(job.Id)!.State);
    }

    [Fact]
    public async Task UnreachablePages_CheckedAgain_TwiceQuarterHourApart_NoNewRequest()
    {
        _pages.Remove("https://a.example/page");
        _online.Outputs.Add(GoodReport);
        var job = await RunNew();
        Assert.Equal([SourceCheck.Unreachable], job.Verified!.Options[0].Checks);
        int starts = _online.Starts.Count, used = _budget.Left;

        Assert.Empty(await _runner.RecheckAsync(CancellationToken.None));            // too early
        Assert.Equal(0, _ledger.Get(job.Id)!.Rechecks);
        _now += TimeSpan.FromMinutes(15);
        Assert.Empty(await _runner.RecheckAsync(CancellationToken.None));            // still gone: one try used, nothing new to show
        Assert.Equal(1, _ledger.Get(job.Id)!.Rechecks);
        _pages["https://a.example/page"] = "the battery lasts for twelve hours easily";
        _now += TimeSpan.FromMinutes(15);
        var again = Assert.Single(await _runner.RecheckAsync(CancellationToken.None));
        Assert.True(again.Verified!.Options[0].Confirmed);
        Assert.Equal([SourceCheck.NotFound], again.Verified.Options[1].Checks);       // the others stay as they were
        Assert.Equal(starts, _online.Starts.Count);
        Assert.Equal(used, _budget.Left);
        Assert.Equal(JobState.Ready, again.State);
    }

    [Fact]
    public async Task UnreachablePages_NeverAThirdTime_AndNeverWhenAllAnswered()
    {
        _online.Outputs.Add(GoodReport);
        var fine = await RunNew();
        _pages.Remove("https://a.example/page");
        _online.Outputs.Add(GoodReport);
        var job = await RunNew();
        for (int i = 0; i < 4; i++) { _now += TimeSpan.FromMinutes(16); await _runner.RecheckAsync(CancellationToken.None); }
        Assert.Equal(2, _ledger.Get(job.Id)!.Rechecks);
        Assert.Equal(0, _ledger.Get(fine.Id)!.Rechecks);
        Assert.False(_runner.RecheckWaits());
    }

    [Fact]
    public async Task Recheck_OldJobsFromBefore028_AreLeftAlone()
    {
        _pages.Remove("https://a.example/page");
        _online.Outputs.Add(GoodReport);
        var job = await RunNew();
        _now += TimeSpan.FromHours(7);                                               // asked long ago: the card is old news
        Assert.Empty(await _runner.RecheckAsync(CancellationToken.None));
        Assert.Equal(0, _ledger.Get(job.Id)!.Rechecks);
    }

    // ---- 2د: a team member's section (spec §4.3) ----

    private const string TeamSectionText = """
        { "title": "البطارية", "paragraphs": [ { "claims": [
            { "text": "البطارية بتعيش 12 ساعة", "url": "https://a.example/page", "quote": "the battery lasts for twelve hours easily" },
            { "text": "جملة مو موجودة", "url": "https://b.example/page", "quote": "this sentence is nowhere on that page" } ] } ],
          "gaps": [] }
        """;

    private async Task<Job> RunTeam(int staff = 3)
    {
        _online.Outputs.Add(TeamSectionText);
        var id = _runner.Start("أحسن لابتوب للبرمجة؟", 10, type: JobRunner.TeamType, staff: staff);
        return await _runner.RunAsync(id, CancellationToken.None);
    }

    [Fact]
    public async Task TeamJob_StartsWithSectionInstructions()
    {
        var job = await RunTeam();

        Assert.Equal(JobRunner.TeamType, job.Type);
        Assert.Equal(3, job.Staff);
        Assert.Equal(TeamSection.Instructions(StaffRegistry.Get(3)!), Assert.Single(_online.Starts).Instructions);
    }

    [Fact]
    public async Task TeamJob_SectionVerifiedPerClaim()
    {
        var job = await RunTeam();

        Assert.Equal(JobState.Ready, job.State);
        Assert.Equal(["P1C1", "P1C2"], job.Verified!.Options.Select(o => o.Option.Id));
        Assert.Equal([true, false], job.Verified.Options.Select(o => o.Confirmed));
    }

    [Fact]
    public async Task TeamJob_NeverRechecked_NeverResent()
    {
        _pages.Remove("https://a.example/page");
        var job = await RunTeam();
        Assert.Equal([SourceCheck.Unreachable], job.Verified!.Options[0].Checks);

        Assert.False(_runner.RecheckWaits());
        _now += TimeSpan.FromMinutes(16);
        Assert.Empty(await _runner.RecheckAsync(CancellationToken.None));
        Assert.Equal(0, _ledger.Get(job.Id)!.Rechecks);
        Assert.Empty(JobResults.Resend(_ledger.All()));
    }

    [Fact]
    public async Task TeamJob_NoDeeper()
    {
        var job = await RunTeam();

        Assert.Null(_runner.StartDeeper(job.Id, "P1C1", 10));
    }

    [Fact]
    public void TeamJob_InfoSaysTeam()
    {
        var team = _ledger.Get(_runner.Start("q", 10, type: JobRunner.TeamType, staff: 3))!;
        var research = _ledger.Get(_runner.Start("q", 10))!;

        Assert.Equal(1, JobInfo.From(team).Team);
        Assert.Equal(0, JobInfo.From(research).Team);
        Assert.Equal(0, research.Staff);
    }

    [Fact]
    public async Task TeamJob_RepairAndFinishRuns_KeepTheSectionInstructions()
    {
        _online.Outputs.Add("مو JSON");
        _online.Outputs.Add(TeamSectionText);
        var id = _runner.Start("q", 10, type: JobRunner.TeamType, staff: 3);
        var job = await _runner.RunAsync(id, CancellationToken.None);

        Assert.Equal(JobState.Ready, job.State);
        Assert.Equal(2, _online.Starts.Count);
        Assert.All(_online.Starts, s => Assert.Equal(TeamSection.Instructions(StaffRegistry.Get(3)!), s.Instructions));
    }

    [Fact]
    public async Task LastCheck_OkAfterAGoodCheck_ThenTheCodeOfTheNextFailure()
    {
        Assert.Null(_runner.Checks.Get(JobBrain.Online));
        _online.Outputs.Add(GoodReport);
        _online.Script = (_, _) => [Started("web_search", "d1"), Completed("web_search"), Done];
        await RunNew();
        Assert.Equal("ok", _runner.Checks.Get(JobBrain.Online));

        _online.Tools = ["web_search", "terminal"];
        await RunNew();
        Assert.Equal("tools-extra", _runner.Checks.Get(JobBrain.Online));
        _online.Tools = [];
        await RunNew();
        Assert.Equal("tools-empty", _runner.Checks.Get(JobBrain.Online));
    }

    /// <summary>Final fix wave I2: the check is kept per profile — a local job's check never overwrites the online one.</summary>
    [Fact]
    public async Task LastCheck_IsPerProfile()
    {
        _online.Outputs.Add(GoodReport);
        _online.Script = (_, _) => [Started("web_search", "d1"), Completed("web_search"), Done];
        await RunNew();
        Assert.Equal("ok", _runner.Checks.Get(JobBrain.Online));
        _now += JobRunner.CrowdWait;                        // a 429 right after another search would only say «too fast»
        _online.StartError = new HermesQuota();             // the online quota is spent: the local profile is checked next
        _bigReady = true;
        _local.Tools = ["web_search", "terminal"];
        await RunNew();
        Assert.Equal("tools-extra", _runner.Checks.Get(JobBrain.Local));
        Assert.Equal("ok", _runner.Checks.Get(JobBrain.Online));
    }

    [Theory]
    [InlineData("key-bad")] [InlineData("missing-profile")] [InlineData("down")]
    public async Task LastCheck_IsTheHealthCode(string health)
    {
        _online.Health = health;
        await RunNew();
        Assert.Equal(health, _runner.Checks.Get(JobBrain.Online));
    }

    [Fact]
    public async Task NotRunning_StaysQueued()
    {
        _online.Health = "down";

        var job = await RunNew();

        Assert.Equal(JobState.Queued, job.State);
        Assert.Equal("down", job.Error);
        Assert.Equal(1, job.Attempt);
        Assert.Equal(1, _online.HealthCalls);            // asked once: nothing loops
        Assert.Empty(_online.Starts);
        Assert.Equal(25, _budget.Left);
        Assert.Equal(JobState.Queued, _ledger.Get(job.Id)!.State);
    }

    [Fact]
    public async Task Loop_FifthIdentical_Stops()
    {
        _online.Outputs.Add(GoodReport);
        _online.Script = (_, _) => [.. Enumerable.Repeat(Started("web_search", "same"), 6), Done];

        var job = await RunNew();

        Assert.Equal(JobState.Failed, job.State);
        Assert.Equal("loop", job.Error);
        Assert.Equal(["r1"], _online.Stopped);
        Assert.Equal(5, _online.Consumed);               // the 5th identical start stops it
        Assert.Equal(25 - 1, _budget.Left);              // no tool completed: 1 charged
    }

    [Fact]
    public async Task Velocity_Stops()
    {
        _online.Outputs.Add(GoodReport);
        _online.Script = (_, _) => [.. Enumerable.Range(0, 10).Select(i => Started("web_search", "q" + i)), Done];

        var job = await RunNew();

        Assert.Equal(JobState.Failed, job.State);
        Assert.Equal("velocity", job.Error);
        Assert.Equal(["r1"], _online.Stopped);
        Assert.Equal(9, _online.Consumed);               // more than 8 in 60 s
    }

    [Fact]
    public async Task PendingControl_Denied_Failed()
    {
        var control = new HermesControl("p-7", 3);
        _online.Script = (_, _) => [Started("web_search", "d1")];   // the stream ends without run.completed
        _online.StatusOf = _ => new HermesRun("running", null, null, [control], null);

        var job = await RunNew();

        Assert.Equal(JobState.Failed, job.State);
        Assert.Equal("approval", job.Error);
        Assert.Equal([("r1", control)], _online.Denied);
        Assert.Equal(["r1"], _online.Stopped);
    }

    [Fact(Timeout = 20_000)]
    public async Task WaitingApproval_Unreadable_FailsAfterGrace()
    {
        _online.Script = (_, _) => [Started("web_search", "d1")];
        var polls = 0;
        _online.StatusOf = _ => { Interlocked.Increment(ref polls); return new HermesRun("waiting_for_approval", null, null, [], null, Unreadable: 1); };

        var job = await RunNew();

        Assert.Equal(JobState.Failed, job.State);
        Assert.Equal("approval", job.Error);
        Assert.Equal(["r1"], _online.Stopped);
        Assert.Equal(3, polls);
    }

    [Fact(Timeout = 20_000)]
    public async Task WaitingApproval_Unreadable_StreamStaysOpen_FailsAfterGrace()
    {
        _online.Script = (_, _) => [FakeHermes.Hang];   // Hermes keeps the stream open and silent while it waits
        _online.StatusOf = _ => new HermesRun("waiting_for_approval", null, null, [], null, Unreadable: 1);

        var job = await RunNew();

        Assert.Equal(JobState.Failed, job.State);
        Assert.Equal("approval", job.Error);
        Assert.Contains("r1", _online.Stopped);
    }

    [Fact(Timeout = 20_000)]
    public async Task WaitingApproval_ReadableOnPoll2_NormalApproval()
    {
        var control = new HermesControl("p-7", 3);
        _online.Script = (_, _) => [Started("web_search", "d1")];
        var polls = 0;
        _online.StatusOf = _ => Interlocked.Increment(ref polls) == 1
            ? new HermesRun("waiting_for_approval", null, null, [], null, Unreadable: 1)
            : new HermesRun("waiting_for_approval", null, null, [control], null);

        var job = await RunNew();

        Assert.Equal(JobState.Failed, job.State);
        Assert.Equal("approval", job.Error);
        Assert.Equal([("r1", control)], _online.Denied);
        Assert.Equal(["r1"], _online.Stopped);
        Assert.Equal(2, polls);
    }

    [Fact(Timeout = 20_000)]   // a hanging stream must fail the test, never hang the suite
    public async Task Timeout_FinishRun_ThenParse()
    {
        _online.Outputs.Add("");          // r1 (stopped)
        _online.Outputs.Add(GoodReport);  // r2: the finish run
        _online.Script = (run, _) => run == "r1"
            ? [Started("web_search", "d1"), Completed("web_search"), FakeHermes.Jump(TimeSpan.FromMinutes(11)), FakeHermes.Hang]
            : [Done];
        _online.Advance = d => _now += d;

        var job = await RunNew(minutes: 10);

        Assert.Equal(JobState.Ready, job.State);
        Assert.Equal(["r1"], _online.Stopped);
        Assert.Equal(2, _online.Starts.Count);
        var finish = _online.Starts[1];
        Assert.Equal(ResearchReport.FinishPrompt, finish.Input);
        Assert.Equal(_online.Starts[0].Session, finish.Session);   // the same session
        Assert.NotEqual(_online.Starts[0].Key, finish.Key);
        Assert.True(job.Verified!.Options[0].Confirmed);
    }

    [Fact]
    public async Task BadJson_OneRepair_ThenFailedRaw()
    {
        _online.Outputs.Add("here is what I found: laptops are nice");
        _online.Outputs.Add("still { not json");

        var job = await RunNew();

        Assert.Equal(JobState.Failed, job.State);
        Assert.Equal("bad-report", job.Error);
        Assert.False(string.IsNullOrEmpty(job.Raw));
        Assert.Equal(2, _online.Starts.Count);           // exactly one repair turn
        Assert.Equal(ResearchReport.RepairPrompt, _online.Starts[1].Input);
        Assert.Equal(_online.Starts[0].Session, _online.Starts[1].Session);
        Assert.Null(job.Verified);
    }

    [Fact]
    public async Task Quota_SwitchesToLocal_WhenBigReady()
    {
        _bigReady = true;
        _online.StartError = new HermesQuota();
        _local.Outputs.Add(GoodReport);

        var job = await RunNew();

        Assert.Equal(JobState.Ready, job.State);
        Assert.Equal(JobBrain.Local, job.Brain);
        Assert.Equal(2, job.Attempt);                    // the next attempt went local (§7.1)
        Assert.True(_budget.QuotaHitToday);
        Assert.Equal(1, _bigLoadCalls);
        var local = Assert.Single(_local.Starts);
        Assert.Equal($"sahar-{job.Id}-2", local.Key);
        Assert.Contains(_changes, c => c.Brain == JobBrain.Local && c.State == JobState.Running);
    }

    [Fact]
    public async Task Local_ReleasesBigModel_OnceSettled()
    {
        _bigReady = true;
        _online.StartError = new HermesQuota();
        _local.Outputs.Add(GoodReport);

        var job = await RunNew();

        Assert.Equal(JobState.Ready, job.State);
        Assert.Equal([JobState.Verifying], _releasedAt);   // right after the run settled, before the pages are checked; once
    }

    [Fact]
    public async Task Local_LoadFails_PausedQuota()
    {
        _bigReady = true;
        _bigLoads = false;                               // the guard passed but the load failed (spec §7.1 → §7 case 3)
        _online.StartError = new HermesQuota();

        var job = await RunNew();

        Assert.Equal(JobState.PausedQuota, job.State);
        Assert.Equal("local-failed", job.Error);
        Assert.Equal(1, _bigLoadCalls);
        Assert.Empty(_local.Starts);
        Assert.Equal([JobState.PausedQuota], _releasedAt);   // a failed load is released too: no half-started server stays
    }

    [Fact]
    public async Task KillSwitch_Unreadable_FailsClosed()
    {
        _switchUnreadable = true;                        // the settings cannot be read: the switch counts as off

        var job = await RunNew();

        Assert.Equal(JobState.Queued, job.State);
        Assert.Equal(0, _online.HealthCalls);
        Assert.Empty(_online.Starts);
    }

    [Fact(Timeout = 20_000)]   // a hanging stream must fail the test, never hang the suite
    public async Task KillSwitch_UnreadableMidRun_StopsRun()
    {
        _online.Script = (_, _) => [Started("web_search", "d1"), FakeHermes.Hang];
        _online.OnStart = () => _switchUnreadable = true;

        var job = await RunNew();

        Assert.Equal(JobState.Stopped, job.State);
        Assert.Equal("killed", job.Error);
        Assert.Equal(["r1"], _online.Stopped);
    }

    [Fact(Timeout = 20_000)]
    public async Task KillSwitch_FlipsMidRun_StopsRun()
    {
        _online.Script = (_, _) => [Started("web_search", "d1"), FakeHermes.HookEv, FakeHermes.Hang];
        _online.Hook = () => _killed = true;            // he turns Hermes off while it works

        var job = await RunNew();

        Assert.Equal(JobState.Stopped, job.State);
        Assert.Equal("killed", job.Error);
        Assert.Equal(["r1"], _online.Stopped);
        Assert.Equal(25 - 1, _budget.Left);
    }

    [Fact]
    public async Task KillSwitch_OffBetweenCheckAndStart_NothingStarts()
    {
        _online.OnTools = () => _killed = true;          // after the fixed check began, before the reservation and the start

        var job = await RunNew();

        Assert.Equal(JobState.Queued, job.State);
        Assert.Equal("killed", job.Error);
        Assert.Empty(_online.Starts);
        Assert.Equal(25, _budget.Left);                  // no reservation left behind
        Assert.Equal(0, job.Reserved);
    }

    [Fact(Timeout = 20_000)]
    public async Task StreamDrop_MidRun_StillWatched()
    {
        _online.Outputs.Add(GoodReport);
        _online.Script = (_, _) => [Started("web_search", "d1"), Completed("web_search"), FakeHermes.Drop];

        var job = await RunNew();

        Assert.Equal(JobState.Ready, job.State);         // the status after the drop carried it on: never left Running unwatched
        Assert.Equal(1, job.Steps);
    }

    [Fact(Timeout = 20_000)]
    public async Task TwelfthStep_Stops_ThenFinishRun()
    {
        _online.Outputs.Add("");
        _online.Outputs.Add(GoodReport);
        _online.Advance = d => _now += d;
        _online.Script = (run, _) => run == "r1"
            ? [.. Enumerable.Range(0, 13).SelectMany(i => new[] { Started("web_search", "q" + i), Completed("web_search"), FakeHermes.Jump(TimeSpan.FromSeconds(10)) }), FakeHermes.Hang]
            : [Done];

        var job = await RunNew(minutes: 20);

        Assert.Equal(JobState.Ready, job.State);
        Assert.Equal(12, job.Steps);                     // the 12-step cap in code, not only the profile's max_turns
        Assert.Equal(["r1"], _online.Stopped);
        Assert.Equal(ResearchReport.FinishPrompt, _online.Starts[1].Input);
        Assert.Equal(12, job.Used);
    }

    [Fact]
    public void Stop_QueuedHoldingAReservation_ReleasesIt()
    {
        var job = _ledger.Add("research", "سؤال", 10);
        Assert.True(_budget.TryReserve(job.Id));
        _ledger.Move(job.Id, JobState.Running, j => j with { Brain = JobBrain.Online, Reserved = JobBudget.Reserve, SessionId = "s" });
        _ledger.Move(job.Id, JobState.Queued, j => j with { Error = "down" });   // Hermes went down before the run id came

        _runner.Stop(job.Id);

        var after = _ledger.Get(job.Id)!;
        Assert.Equal(JobState.Stopped, after.State);
        Assert.Equal(0, after.Reserved);
        Assert.Equal(25 - 1, _budget.Left);              // settled (1, it may have started), not 12 kept open
    }

    [Fact]
    public void KillSwitch_CorruptOrUnreadableSettings_Off()
    {
        var path = Path.Combine(_dir, "settings.json");
        Assert.False(KillSwitch.Off(path));             // missing = a fresh install: on
        File.WriteAllText(path, "{ not json");
        Assert.True(KillSwitch.Off(path));              // bad JSON = unreadable = off
        File.WriteAllText(path, "{\"hermesEnabled\": false}");
        Assert.True(KillSwitch.Off(path));
        File.WriteAllText(path, "{\"hermesEnabled\": true}");
        Assert.False(KillSwitch.Off(path));
        Assert.False(KillSwitch.Killed(path));
        File.WriteAllText(path, "{ not json");
        Assert.Null(KillSwitch.Enabled(path));
        Assert.Throws<IOException>(() => KillSwitch.Killed(path));   // unreadable: the loop applies its own rule
        Assert.True(File.Exists(path));                 // read without side effects (no ".bad" move)
    }

    [Fact]
    public async Task Quota_OnThirdAttempt_PausesNotFails()
    {
        var job = _ledger.Add("research", "سؤال", 10);
        _ledger.Move(job.Id, JobState.Running, j => j with { Attempt = 3 });
        _online.StartError = new HermesQuota();

        var after = await _runner.RunAsync(job.Id, CancellationToken.None);

        Assert.Equal(JobState.PausedQuota, after.State);   // a spent quota is not one of the 3 tries
        Assert.Equal("quota", after.Error);
    }

    [Fact]
    public async Task PausedQuota_Requeued_WhenTheDayTurns()
    {
        _online.StartError = new HermesQuota();
        var job = await RunNew();
        Assert.Equal(JobState.PausedQuota, job.State);

        await _runner.ResumeAsync(CancellationToken.None);   // the same UTC day: it stays paused
        Assert.Equal(JobState.PausedQuota, _ledger.Get(job.Id)!.State);

        _now = _now.AddDays(1);                              // 00:00 UTC passed (03:00 Damascus)
        _online.StartError = null;
        _online.Outputs.Add("");
        _online.Outputs.Add(GoodReport);
        await _runner.ResumeAsync(CancellationToken.None);

        Assert.Equal(JobState.Ready, _ledger.Get(job.Id)!.State);
    }

    [Fact]
    public async Task HermesDown_WhileQueued_QuietPerKick()
    {
        _online.Health = "down";
        var job = await RunNew();
        Assert.Equal("down", job.Error);
        var writes = _box.JobWrites;
        int changes;
        lock (_changes) changes = _changes.Count;

        await _runner.ResumeAsync(CancellationToken.None);
        await _runner.ResumeAsync(CancellationToken.None);

        Assert.Equal(writes, _box.JobWrites);           // no ledger write per kick
        lock (_changes) Assert.Equal(changes, _changes.Count);   // no job message per kick
        Assert.Equal(3, _online.HealthCalls);           // one cheap probe per kick
        Assert.Equal(JobState.Queued, _ledger.Get(job.Id)!.State);
    }

    [Fact(Timeout = 20_000)]   // a status call that hangs must never hold the kill switch off
    public async Task KillSwitch_StatusHangsAfterDrop_StillStops()
    {
        _online.Script = (_, _) => [Started("web_search", "d1"), FakeHermes.Drop];
        _online.StatusBehaviour = (_, _, ct) => { _killed = true; return FakeHermes.HangStatus(ct); };   // he turns it off while Hermes hangs

        var job = await RunNew();

        Assert.Equal(JobState.Stopped, job.State);
        Assert.Equal("killed", job.Error);
        Assert.Equal(["r1"], _online.Stopped);
    }

    [Fact(Timeout = 20_000)]
    public async Task KillSwitch_OneUnreadableReadMidRun_KeepsRunning()
    {
        _online.Outputs.Add(GoodReport);
        _online.Script = (_, _) => [Started("web_search", "d1"), FakeHermes.HookEv, Completed("web_search"), Done];
        _online.Hook = () => Volatile.Write(ref _missesLeft, 1);   // one busy moment of the settings file mid-run

        var job = await RunNew();

        Assert.Equal(JobState.Ready, job.State);         // mid-run, one miss is not off (ruling: two in a row)
        Assert.Empty(_online.Stopped);
    }

    [Fact(Timeout = 20_000)]
    public async Task KillSwitch_DuringAwayLoop_Stops()
    {
        _online.Script = (_, _) => [Started("web_search", "d1"), FakeHermes.Drop];
        _online.StatusBehaviour = (_, n, ct) =>
        {
            if (n < 3) throw new HermesException("down");    // Hermes away for a while…
            _killed = true;                                  // …he turns it off, and the next status call hangs
            return FakeHermes.HangStatus(ct);
        };

        var job = await RunNew();

        Assert.Equal(JobState.Stopped, job.State);
        Assert.Equal("killed", job.Error);
    }

    [Fact]
    public async Task KillSwitch_AfterReservation_BeforeStart_NothingStarts()
    {
        _onChange = j => { if (j is { State: JobState.Running, Reserved: > 0, RunId: null }) _killed = true; };

        var job = await RunNew();

        Assert.Equal(JobState.Queued, job.State);
        Assert.Equal("killed", job.Error);
        Assert.Empty(_online.Starts);
        Assert.Equal(0, job.Reserved);
        Assert.Equal(25 - 1, _budget.Left);              // the reservation closed, not left open
    }

    [Fact(Timeout = 20_000)]
    public async Task FollowUpGate_Killed_EndsStopped()
    {
        _online.Script = (run, _) => run == "r1"
            ? [Started("web_search", "d1"), FakeHermes.Jump(TimeSpan.FromMinutes(11)), FakeHermes.Hang]
            : [Done];
        _online.Advance = d => _now += d;
        _online.OnStop = () => _killed = true;           // turned off while the time limit stops the run

        var job = await RunNew();

        Assert.Equal(JobState.Stopped, job.State);       // not queued for a later attempt
        Assert.Equal("killed", job.Error);
        Assert.Single(_online.Starts);                   // no finish run
        Assert.Equal(0, job.Reserved);
    }

    [Fact(Timeout = 20_000)]
    public async Task Resume_AtTwelveSteps_Capped()
    {
        var job = _ledger.Add("research", "سؤال", 10);
        Assert.True(_budget.TryReserve(job.Id));
        _ledger.Move(job.Id, JobState.Running, j => j with
        {
            Brain = JobBrain.Online, RunId = "r9", SessionId = "s9", Reserved = JobBudget.Reserve, Steps = 12, Started = _now,
        });
        _online.StatusOf = run => run == "r9" ? new HermesRun("running", null, "s9", [], null) : null;
        _online.Outputs.Add(GoodReport);

        await _runner.ResumeAsync(CancellationToken.None);

        var after = _ledger.Get(job.Id)!;
        Assert.Equal(JobState.Ready, after.State);
        Assert.Contains("r9", _online.Stopped);
        Assert.Equal(0, _online.Listens("r9"));          // no 13th step listened to
        Assert.Equal(ResearchReport.FinishPrompt, Assert.Single(_online.Starts).Input);
    }

    /// <summary>Task 18 pre-review ruling 3a (spec §7): too little left at the start and no local brain = «quota-short» (she asks
    /// «بكرا؟»), told apart from a 429 inside the run («quota», the §7 line).</summary>
    [Fact]
    public async Task ShortBudget_AtStart_PausedQuotaShort()
    {
        _bigReady = false;
        Assert.True(_budget.TryReserve("other-1"));
        _budget.Settle("other-1", 11);                    // 12 used: 13 left
        Assert.True(_budget.TryReserve("other-2"));
        _budget.Settle("other-2", 11);                    // 24 used: 1 left

        var job = await RunNew();

        Assert.Equal(JobState.PausedQuota, job.State);
        Assert.Equal("quota-short", job.Error);
        Assert.Empty(_online.Starts);
        Assert.False(_budget.QuotaHitToday);
    }

    [Fact]
    public async Task Quota_NoBig_PausedQuota()
    {
        _bigReady = false;
        _online.StartError = new HermesQuota();

        var job = await RunNew();

        Assert.Equal(JobState.PausedQuota, job.State);
        Assert.Equal("quota", job.Error);
        Assert.True(_budget.QuotaHitToday);
        Assert.Equal(0, _bigLoadCalls);
        Assert.Empty(_local.Starts);
        Assert.Single(_online.Starts);                   // never retried the online quota
    }

    [Fact]
    public async Task KillDuringStart_StopsRun()
    {
        _online.OnStart = () => _killed = true;          // flipped between POST and the first event
        _online.Script = (_, _) => [Started("web_search", "d1"), Completed("web_search"), Done];

        var job = await RunNew();

        Assert.Equal(JobState.Stopped, job.State);
        Assert.Equal("killed", job.Error);
        Assert.Equal(["r1"], _online.Stopped);
        Assert.Equal(0, _online.Consumed);
        Assert.Equal(25 - 1, _budget.Left);
    }

    [Fact]
    public async Task Resume_CompletedWhileAway_ChargesOnce()
    {
        var job = _ledger.Add("research", "سؤال", 10);
        Assert.True(_budget.TryReserve(job.Id));
        _ledger.Move(job.Id, JobState.Running, j => j with
        {
            Brain = JobBrain.Online, RunId = "r9", SessionId = "s9", Reserved = JobBudget.Reserve, Steps = 3, Started = _now,
        });
        _online.StatusOf = run => run == "r9" ? new HermesRun("completed", GoodReport, "s9", [], null) : null;

        await _runner.ResumeAsync(CancellationToken.None);
        await _runner.ResumeAsync(CancellationToken.None);   // a second restart charges nothing more

        var after = _ledger.Get(job.Id)!;
        Assert.Equal(JobState.Ready, after.State);
        Assert.Empty(_online.Starts);                    // picked up, never re-run
        Assert.Equal(25 - 4, _budget.Left);              // 3 steps + 1, once
        Assert.Equal(4, after.Used);
    }

    /// <summary>Final fix wave C2: a tool start with no argument field at all (no preview) is never fed to the loop breaker —
    /// normal research with 6 such starts is not a loop.</summary>
    [Fact]
    public async Task Loop_StartsWithoutArguments_NeverTrip()
    {
        _online.Outputs.Add(GoodReport);
        _online.Script = (_, _) => [.. Enumerable.Repeat(new HermesEvent("tool.started", "web_search", null), 6), Completed("web_search"), Done];

        var job = await RunNew();

        Assert.Equal(JobState.Ready, job.State);
        Assert.Empty(_online.Stopped);
    }

    /// <summary>Final fix wave (the docs' statuses): «started» and «waiting_for_approval» are not terminal — a resumed run in
    /// either is listened to again, never a new attempt.</summary>
    [Theory]
    [InlineData("started")]
    [InlineData("waiting_for_approval")]
    public async Task Resume_NonTerminalDocsStatus_ListenedTo(string status)
    {
        var job = _ledger.Add("research", "سؤال", 10);
        Assert.True(_budget.TryReserve(job.Id));
        _ledger.Move(job.Id, JobState.Running, j => j with
        {
            Brain = JobBrain.Online, RunId = "r9", SessionId = "s9", Reserved = JobBudget.Reserve, Steps = 0, Started = _now,
        });
        var asked = 0;
        _online.StatusOf = run => run == "r9" ? new HermesRun(Interlocked.Increment(ref asked) == 1 ? status : "completed", GoodReport, "s9", [], null) : null;

        await _runner.ResumeAsync(CancellationToken.None);

        var after = _ledger.Get(job.Id)!;
        Assert.Equal(JobState.Ready, after.State);
        Assert.Empty(_online.Starts);                    // the same run, no new attempt
        Assert.Equal(1, _online.Listens("r9"));
    }

    // ---- final fix wave I5: «unknown» blocks its Hermes session until resolve-unknown ----

    private Job RunningSince(string run, string session, int steps = 1, string? finishRun = null)
    {
        var job = _ledger.Add("research", "سؤال", 10);
        Assert.True(_budget.TryReserve(job.Id));
        return _ledger.Move(job.Id, JobState.Running, j => j with
        {
            Brain = JobBrain.Online, RunId = run, SessionId = session, Reserved = JobBudget.Reserve, Steps = steps, Started = _now,
            FinishRunId = finishRun,
        });
    }

    [Fact(Timeout = 20_000)]
    public async Task Resume_Unknown_ResolvedWhenAdvertised_NewAttemptInTheSameSession()
    {
        var job = RunningSince("r9", "s9");
        _online.ResolvesUnknown = true;
        _online.StatusOf = run => run == "r9" ? new HermesRun("unknown", null, "s9", [], null, "adm_abc123", 7) : null;
        _online.Outputs.Add(GoodReport);

        await _runner.ResumeAsync(CancellationToken.None);

        var after = _ledger.Get(job.Id)!;
        Assert.Equal(JobState.Ready, after.State);
        Assert.Equal([("r9", "adm_abc123", 7)], _online.Resolved);
        var start = Assert.Single(_online.Starts);
        Assert.Equal(($"sahar-{job.Id}-2", "s9"), (start.Key, start.Session));
        Assert.Equal("s9", after.SessionId);
    }

    [Theory(Timeout = 20_000)]
    [InlineData("not-advertised")]
    [InlineData("refused")]
    [InlineData("no-admission")]
    public async Task Resume_Unknown_NotResolved_NewAttemptInANewSession(string why)
    {
        var job = RunningSince("r9", "s9");
        _online.ResolvesUnknown = why != "not-advertised";
        if (why == "refused") _online.ResolveError = new HermesException("http-409");
        _online.StatusOf = run => run == "r9" ? new HermesRun("unknown", null, "s9", [], null, why == "no-admission" ? null : "adm_1", why == "no-admission" ? null : 3) : null;
        _online.Outputs.Add(GoodReport);

        await _runner.ResumeAsync(CancellationToken.None);

        var after = _ledger.Get(job.Id)!;
        Assert.Equal(JobState.Ready, after.State);
        var start = Assert.Single(_online.Starts);
        Assert.Equal($"sahar-{job.Id}-2", start.Key);
        Assert.Equal($"sahar-{job.Id}-2", start.Session);   // a new session: never stuck behind the unknown turn
        Assert.Equal(start.Session, after.SessionId);        // «ابحثي أعمق» follows it
        Assert.Equal(why == "refused" ? 1 : 0, _online.Resolved.Count);
    }

    [Fact(Timeout = 20_000)]
    public async Task Watch_UnknownAfterTheStream_Resolved_ThenANewAttempt()
    {
        _online.ResolvesUnknown = true;
        _online.Outputs.Add("");
        _online.Outputs.Add(GoodReport);
        _online.Script = (run, _) => run == "r1" ? [Started("web_search", "d1"), Completed("web_search")] : [Done];
        _online.StatusOf = run => run == "r1" ? new HermesRun("unknown", null, null, [], null, "adm_9", 2) : null;

        var job = await RunNew();

        Assert.Equal(JobState.Ready, job.State);
        Assert.Equal([("r1", "adm_9", 2)], _online.Resolved);
        Assert.Equal([$"sahar-{job.Id}-1", $"sahar-{job.Id}-2"], _online.Starts.Select(s => s.Key));
        Assert.Equal(_online.Starts[0].Session, _online.Starts[1].Session);
    }

    // ---- 25/12: online jobs side by side («ليش لياكل 40 دقيقة؟») ----

    /// <summary>Holds every online run at its first event until <paramref name="together"/> of them are there; more than that is remembered.</summary>
    private (Task All, Func<int> Most) Hold(int together)
    {
        var all = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int now = 0, most = 0;
        _online.Wait = async ct =>
        {
            int n = Interlocked.Increment(ref now);
            lock (all) most = Math.Max(most, n);
            if (n == together) all.TrySetResult();
            try { await all.Task.WaitAsync(Soon, ct); }
            finally { Interlocked.Decrement(ref now); }
        };
        return (all.Task, () => { lock (all) return most; });
    }

    /// <summary>As after a 429 beside others.</summary>
    private void RunsAlone(string id)
    {
        _ledger.Move(id, JobState.Running);
        _ledger.Move(id, JobState.Queued, j => j with { Alone = true });
    }

    [Fact(Timeout = 30_000)]
    public async Task Together_TheDepartmentsFourParts_RunAtOnce()
    {
        _daily = 50;
        for (var i = 0; i < 4; i++) _online.Outputs.Add(GoodReport);
        var (_, most) = Hold(4);
        string[] ids = [.. Enumerable.Range(1, 4).Select(i => _runner.Start("q" + i, 10))];
        await _runner.ResumeAsync(CancellationToken.None).WaitAsync(Soon);
        Assert.Equal(4, most());                                                  // each waited for the other three: one after another would never end
        Assert.All(ids, id => Assert.Equal((JobState.Ready, 1), (_ledger.Get(id)!.State, _ledger.Get(id)!.Attempt)));
        Assert.Equal(50 - 4, _budget.Left);
        Assert.False(_runner.Busy);
    }

    /// <summary>The leader starts his parts one by one while the first already runs: each joins at once, not when the first ends.</summary>
    [Fact(Timeout = 30_000)]
    public async Task Together_APartAddedLater_JoinsTheOnesRunning()
    {
        for (var i = 0; i < 2; i++) _online.Outputs.Add(GoodReport);
        var (all, _) = Hold(2);
        var first = _runner.Start("q1", 10);
        var pump = _runner.ResumeAsync(CancellationToken.None);
        while (_online.StartCount == 0) await Task.Delay(5);
        var second = _runner.Start("q2", 10);
        await all.WaitAsync(Soon);
        await pump.WaitAsync(Soon);
        Assert.All(new[] { first, second }, id => Assert.Equal(JobState.Ready, _ledger.Get(id)!.State));
    }

    /// <summary>25 a day hold two parts of 12 at once: the third waits for what the first two give back, it is not put off till tomorrow.</summary>
    [Fact(Timeout = 30_000)]
    public async Task Together_NoRoomInTodaysQuota_WaitsForWhatTheOthersGiveBack()
    {
        for (var i = 0; i < 3; i++) _online.Outputs.Add(GoodReport);
        var (_, most) = Hold(2);
        string[] ids = [.. Enumerable.Range(1, 3).Select(i => _runner.Start("q" + i, 10))];
        await _runner.ResumeAsync(CancellationToken.None).WaitAsync(Soon);
        Assert.Equal(2, most());
        Assert.All(ids, id => Assert.Equal(JobState.Ready, _ledger.Get(id)!.State));
        Assert.DoesNotContain(_changes, c => c.State == JobState.PausedQuota);
    }

    /// <summary>Her own big brain answers one at a time: its jobs stay one after another.</summary>
    [Fact(Timeout = 30_000)]
    public async Task Together_OnHerOwnBrain_OneAfterAnother()
    {
        _brains = () => Facts with { HasOnlineKey = false };
        _bigReady = true;
        for (var i = 0; i < 3; i++) _local.Outputs.Add(GoodReport);
        int now = 0, most = 0;
        _local.Wait = async ct => { most = Math.Max(most, Interlocked.Increment(ref now)); await Task.Delay(20, ct); Interlocked.Decrement(ref now); };
        string[] ids = [.. Enumerable.Range(1, 3).Select(i => _runner.Start("q" + i, 10))];
        await _runner.ResumeAsync(CancellationToken.None).WaitAsync(Soon);
        Assert.Equal(1, most);
        Assert.All(ids, id => Assert.Equal((JobState.Ready, JobBrain.Local), (_ledger.Get(id)!.State, _ledger.Get(id)!.Brain!.Value)));
    }

    /// <summary>A free provider counts by the minute: a 429 beside others does not spend the day. That job waits a minute and goes on alone.</summary>
    [Fact(Timeout = 30_000)]
    public async Task Together_A429BesideOthers_IsNotTheDays()
    {
        for (var i = 0; i < 3; i++) _online.Outputs.Add(GoodReport);
        Hold(2);
        _online.StreamError = run => run == "r2" ? new HermesQuota() : null;
        string[] ids = [.. Enumerable.Range(1, 2).Select(i => _runner.Start("q" + i, 10))];
        await _runner.ResumeAsync(CancellationToken.None).WaitAsync(Soon);
        Assert.False(_budget.QuotaHitToday);
        var states = ids.Select(id => _ledger.Get(id)!).ToList();
        Assert.Single(states, j => j.State == JobState.Ready);
        var late = Assert.Single(states, j => j.State == JobState.Queued);
        Assert.Equal((JobRunner.Crowded, true, _now + JobRunner.CrowdWait), (late.Error, late.Alone, late.NotBefore));
        Assert.False(JobRunner.Held(late.Error));                                 // the department keeps waiting for it (TeamRunner)

        _online.Wait = null;
        await _runner.ResumeAsync(CancellationToken.None).WaitAsync(Soon);        // not yet a minute: nothing
        Assert.Equal(2, _online.StartCount);
        _now += JobRunner.CrowdWait;
        await _runner.ResumeAsync(CancellationToken.None).WaitAsync(Soon);
        Assert.Equal(JobState.Ready, _ledger.Get(late.Id)!.State);
    }

    /// <summary>Alone and still refused: now it is the day's quota, as ever.</summary>
    [Fact(Timeout = 30_000)]
    public async Task Together_A429Alone_IsTheDays()
    {
        var id = _runner.Start("q", 10);
        RunsAlone(id);
        _online.StartError = new HermesQuota();
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.True(_budget.QuotaHitToday);
        Assert.Equal((JobState.PausedQuota, "quota"), (_ledger.Get(id)!.State, _ledger.Get(id)!.Error));
    }

    /// <summary>One that must run alone lets nobody in beside it, and does not join others.</summary>
    [Fact(Timeout = 30_000)]
    public async Task Together_AnAloneJob_RunsByItself()
    {
        _daily = 50;
        for (var i = 0; i < 3; i++) _online.Outputs.Add(GoodReport);
        int now = 0, most = 0;
        _online.Wait = async ct => { most = Math.Max(most, Interlocked.Increment(ref now)); await Task.Delay(20, ct); Interlocked.Decrement(ref now); };
        string[] ids = [.. Enumerable.Range(1, 3).Select(i => _runner.Start("q" + i, 10))];
        RunsAlone(ids[0]);                                                        // the first runs, and the other two may not join it
        RunsAlone(ids[2]);                                                        // the last may not join the second
        await _runner.ResumeAsync(CancellationToken.None).WaitAsync(Soon);
        Assert.Equal(1, most);
        Assert.All(ids, id => Assert.Equal(JobState.Ready, _ledger.Get(id)!.State));
    }

    /// <summary>His stop reaches the job it names and no other.</summary>
    [Fact(Timeout = 30_000)]
    public async Task Together_AStop_IsForItsOwnJob()
    {
        _online.Outputs.AddRange([GoodReport, GoodReport]);
        var (all, _) = Hold(3);                                                   // never three: both are held until the stop is seen
        string[] ids = [.. Enumerable.Range(1, 2).Select(i => _runner.Start("q" + i, 10))];
        var pump = _runner.ResumeAsync(CancellationToken.None);
        while (_online.StartCount < 2) await Task.Delay(5);
        _runner.Stop(ids[0]);
        while (_ledger.Get(ids[0])!.State != JobState.Stopped) await Task.Delay(5);
        Assert.Equal(JobState.Running, _ledger.Get(ids[1])!.State);
        _online.Wait = null;
        _online.Release();
        await pump.WaitAsync(Soon);
        Assert.Equal(JobState.Ready, _ledger.Get(ids[1])!.State);
    }

    /// <summary>Review 25/12: q1 breaks off after 3 steps while q2 holds its 12 of 25. The try after that waits for them, it is not put off
    /// till tomorrow (one after another, both ended ready).</summary>
    [Fact(Timeout = 30_000)]
    public async Task Together_ARetryWithNoRoom_WaitsForTheOthers()
    {
        _online.Outputs.AddRange(["", GoodReport, GoodReport]);
        _online.Script = (run, _) => run == "r1" ? [Started("web_search", "1"), Completed("web_search"), Started("web_search", "2"), Completed("web_search"), Started("web_search", "3"), Completed("web_search")] : [Done];
        _online.StatusOf = run => run == "r1" ? new HermesRun("interrupted", null, null, [], null) : null;
        int runs = 0;
        _online.Wait = async ct =>
        {
            int n = Interlocked.Increment(ref runs);
            while (n == 1 && _online.StartCount < 2 || n == 2 && !Told(JobRunner.Crowded)) await Task.Delay(5, ct);
        };
        string[] ids = [.. Enumerable.Range(1, 2).Select(i => _runner.Start("q" + i, 10))];
        await _runner.ResumeAsync(CancellationToken.None).WaitAsync(Soon);
        Assert.All(ids, id => Assert.Equal(JobState.Ready, _ledger.Get(id)!.State));
        Assert.Equal([1, 2], ids.Select(id => _ledger.Get(id)!.Attempt).Order());
        lock (_changes) Assert.DoesNotContain(_changes, c => c.State == JobState.PausedQuota);
    }

    private bool Told(string error) { lock (_changes) return _changes.Any(c => c.Error == error); }

    /// <summary>Review 25/12: the one refused beside others starts again inside the same minute as another's end: still not the day's quota.</summary>
    [Fact(Timeout = 30_000)]
    public async Task Together_A429InsideTheMinuteOfAnother_IsNotTheDays()
    {
        _online.Outputs.Add(GoodReport);
        await RunNew();
        var id = _runner.Start("q", 10);
        RunsAlone(id);
        _now = _now.AddSeconds(2);
        _online.StartError = new HermesQuota();
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.False(_budget.QuotaHitToday);
        Assert.Equal((JobState.Queued, JobRunner.Crowded), (_ledger.Get(id)!.State, _ledger.Get(id)!.Error));
        _now += JobRunner.CrowdWait;
        await _runner.ResumeAsync(CancellationToken.None);
        Assert.True(_budget.QuotaHitToday);                                       // a minute later and still refused: it is
    }

    /// <summary>Review 25/12: one slow answer of the net for q2 does not hold q3 back until q1 ends; q2 is tried again meanwhile.</summary>
    [Fact(Timeout = 30_000)]
    public async Task Together_OneBlipOfTheNet_DoesNotBringBackTheQueue()
    {
        _daily = 50;
        for (var i = 0; i < 3; i++) _online.Outputs.Add(GoodReport);
        Hold(3);                                                                  // nobody ends before all three are there
        _netOk = () => _probes != 2;
        string[] ids = [.. Enumerable.Range(1, 3).Select(i => _runner.Start("q" + i, 10))];
        await _runner.ResumeAsync(CancellationToken.None).WaitAsync(Soon);
        Assert.True(Told(JobRunner.SlowNet));
        Assert.All(ids, id => Assert.Equal(JobState.Ready, _ledger.Get(id)!.State));
    }

    /// <summary>Review 25/12: «ابحثي أعمق» twice on one card is one session at Hermes: one run at a time there.</summary>
    [Fact(Timeout = 30_000)]
    public async Task Together_TwoOfOneSession_OneAfterTheOther()
    {
        _daily = 50;
        for (var i = 0; i < 4; i++) _online.Outputs.Add(GoodReport);
        var parent = await RunNew();
        int now = 0, most = 0;
        _online.Wait = async ct => { most = Math.Max(most, Interlocked.Increment(ref now)); await Task.Delay(20, ct); Interlocked.Decrement(ref now); };
        string[] ids = [_runner.StartDeeper(parent.Id, "A", 10)!, _runner.StartDeeper(parent.Id, "B", 10)!];
        await _runner.ResumeAsync(CancellationToken.None).WaitAsync(Soon);
        Assert.Equal(1, most);
        Assert.All(ids, id => Assert.Equal(JobState.Ready, _ledger.Get(id)!.State));
    }

    /// <summary>Review 25/12: the switch goes off while a job waits its turn on her big brain: that is no brain that failed.</summary>
    [Fact(Timeout = 30_000)]
    public async Task Together_KilledWhileWaitingForHerBigBrain_IsNotALoadThatFailed()
    {
        _brains = () => Facts with { HasOnlineKey = false };
        _bigReady = true;
        _local.Script = (_, _) => [FakeHermes.Hang];
        var first = _runner.RunAsync(_runner.Start("q1", 10), CancellationToken.None);
        while (_local.StartCount == 0) await Task.Delay(5);
        var second = _runner.RunAsync(_runner.Start("q2", 10), CancellationToken.None);
        while (_probes < 2) await Task.Delay(5);                                  // past everything but her big brain
        await Task.Delay(30);
        _killed = true;
        var j = await second.WaitAsync(Soon);
        Assert.Equal((JobState.Queued, "killed"), (j.State, j.Error));
        await first.WaitAsync(Soon);
        Assert.Equal(1, _bigLoadCalls);
    }

    /// <summary>25/12 (seen once on CI): the one before it stops for the same switch and lets the big brain go just as the waiting one looks: its turn came,
    /// and there is nothing left to load it for.</summary>
    [Fact(Timeout = 30_000)]
    public async Task Together_ItsTurnOnHerBigBrainCameWithTheSwitch_LoadsNothing()
    {
        for (int i = 0; i < 25; i++)
        {
            (_killed, _bigLoadCalls, _probes) = (false, 0, 0);
            _brains = () => Facts with { HasOnlineKey = false };
            _bigReady = true;
            _local.Script = (_, _) => [FakeHermes.Hang];
            int started = _local.StartCount;
            var first = _runner.RunAsync(_runner.Start("a" + i, 10), CancellationToken.None);
            while (_local.StartCount == started) await Task.Delay(1);
            var second = _runner.RunAsync(_runner.Start("b" + i, 10), CancellationToken.None);
            while (_probes < 2) await Task.Delay(1);
            await Task.Delay(i % 5 * 3);
            _killed = true;
            await Task.WhenAll(first, second).WaitAsync(Soon);
            Assert.Equal(1, _bigLoadCalls);
        }
    }

    /// <summary>Review 25/12, older than the lanes: she was closed in the middle of a search and her Hermes went with her. She starts it
    /// again herself; before, the job stood there for good and no new question ran.</summary>
    [Fact(Timeout = 30_000)]
    public async Task Resume_HerHermesWentWithHer_SheStartsItAgain()
    {
        var job = RunningSince("r9", "s9");
        bool up = false;
        _wake = () => { up = true; return "ok"; };
        _online.StatusBehaviour = (run, _, _) => !up ? throw new HermesException("down") : run == "r9" ? throw new HermesException("http-404")
            : Task.FromResult(new HermesRun("completed", GoodReport, null, [], null));
        await _runner.ResumeAsync(CancellationToken.None).WaitAsync(Soon);
        Assert.True(up);
        var after = _ledger.Get(job.Id)!;
        Assert.Equal((JobState.Ready, 2), (after.State, after.Attempt));
    }

    /// <summary>Hermes down: the first job finds it out, the others are not even asked about.</summary>
    [Fact(Timeout = 30_000)]
    public async Task Together_HermesDown_IsAskedOnce()
    {
        _online.Health = "down";
        for (var i = 0; i < 4; i++) _runner.Start("q" + i, 10);
        await _runner.ResumeAsync(CancellationToken.None).WaitAsync(Soon);
        Assert.Equal(1, _online.HealthCalls);
        Assert.Single(_ledger.All(), j => j.Error == "down");
    }

    // ---- final fix wave M4: a restart during «اكتب يلي عندك» asks the finish run again, never a whole new attempt ----

    [Fact]
    public async Task Finish_RunIdKeptOnTheJob()
    {
        var id = _runner.Start("سؤال", 10);
        _online.OnStart = () => _runner.Finish(id);
        _online.Outputs.Add("");
        _online.Outputs.Add(GoodReport);
        _online.Script = (run, _) => run == "r1" ? [Started("web_search", "d1"), FakeHermes.Hang] : [Done];

        var job = await _runner.RunAsync(id, CancellationToken.None);

        Assert.Equal(JobState.Ready, job.State);
        Assert.Contains(_changes, c => c.State == JobState.Running && c.RunId == "r1" && c.FinishRunId == "r2");
    }

    [Fact(Timeout = 20_000)]
    public async Task Resume_DuringFinish_AsksTheFinishRunAgain()
    {
        var job = RunningSince("r9", "s9", steps: 3, finishRun: "f9");
        _online.StatusOf = run => run switch
        {
            "f9" => new HermesRun("completed", GoodReport, "s9", [], null),
            "r9" => new HermesRun("cancelled", null, "s9", [], null),
            _ => null,
        };

        await _runner.ResumeAsync(CancellationToken.None);

        var after = _ledger.Get(job.Id)!;
        Assert.Equal(JobState.Ready, after.State);
        Assert.Empty(_online.Starts);                    // no new attempt, no second finish run
        Assert.Equal(1, after.Attempt);
        Assert.Equal(3 + 1 + 1, after.Used);             // the steps, the finish run, once
        Assert.Equal(1, _online.Listens("f9"));
        Assert.Equal(0, _online.Listens("r9"));
    }

    /// <summary>A slow page waits up to two timeouts: the pages are fetched together, so one after another never adds up.</summary>
    [Fact]
    public async Task Verify_FetchesThePagesTogether()
    {
        _online.Outputs.Add(GoodReport);
        _online.Script = (_, _) => [Started("web_search", "d1"), Completed("web_search"), Done];
        int waiting = 0;
        var both = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _gate = async ct =>
        {
            if (Interlocked.Increment(ref waiting) == 2) both.SetResult();
            await both.Task.WaitAsync(TimeSpan.FromSeconds(10), ct);
        };
        var job = await RunNew();
        Assert.Equal(JobState.Ready, job.State);
        Assert.Contains($"job: {job.Id} sources verified=1 not-found=1 unreachable=0", _log);
    }

    /// <summary>The report comes from what a model read on the web: hundreds of links open six at a time, and never more than the cap.</summary>
    [Fact]
    public async Task Verify_ManyLinks_SixAtATime_AndCapped()
    {
        var sources = string.Join(',', Enumerable.Range(0, 300).Select(i => $$"""{"url":"https://a.example/{{i}}","quote":"the battery lasts for twelve hours easily"}"""));
        _online.Outputs.Add($$"""{"options":[{"id":"A","title":"أ","summary":"s","pros":[],"cons":[],"sources":[{{sources}}]}],"recommendation":{"option":"A","why":"w"},"gaps":[]}""");
        _online.Script = (_, _) => [Started("web_search", "d1"), Completed("web_search"), Done];
        int now = 0, most = 0, all = 0;
        _gate = async ct =>
        {
            Interlocked.Increment(ref all);
            int n = Interlocked.Increment(ref now);
            lock (_log) most = Math.Max(most, n);
            await Task.Delay(5, ct);
            Interlocked.Decrement(ref now);
        };
        await RunNew();
        Assert.Equal(JobRunner.MaxPages, all);
        Assert.InRange(most, 2, 6);
    }

    /// <summary>Final fix wave I4: the job's log names the per-source counts (verified / not found / unreachable) — numbers and
    /// codes only, never a URL, a host or a quote.</summary>
    [Fact]
    public async Task Verify_LogsThePerSourceCounts_Only()
    {
        _online.Outputs.Add(GoodReport);
        _pages.Remove("https://b.example/page");          // B's page cannot be fetched: unreachable
        _online.Script = (_, _) => [Started("web_search", "d1"), Completed("web_search"), Done];

        var job = await RunNew();

        Assert.Equal(JobState.Ready, job.State);
        string[] lines;
        lock (_log) lines = [.. _log];
        Assert.Contains($"job: {job.Id} sources verified=1 not-found=0 unreachable=1", lines);
        foreach (var l in lines)
        {
            Assert.DoesNotContain("example", l);
            Assert.DoesNotContain("battery", l);
            Assert.DoesNotContain("لابتوب", l);
        }
    }

    [Fact]
    public async Task ThreeInterruptions_Failed()
    {
        var job = _ledger.Add("research", "سؤال", 10);
        _ledger.Move(job.Id, JobState.Running, j => j with { Brain = JobBrain.Online, RunId = "r0", SessionId = "s0", Started = _now });
        _online.StatusOf = _ => new HermesRun("interrupted", null, null, [], null);
        _online.Script = (_, _) => [];

        await _runner.ResumeAsync(CancellationToken.None);

        var after = _ledger.Get(job.Id)!;
        Assert.Equal(JobState.Failed, after.State);
        Assert.Equal("interrupted", after.Error);
        Assert.Equal([$"sahar-{job.Id}-2", $"sahar-{job.Id}-3"], _online.Starts.Select(s => s.Key));   // a new key per attempt
        Assert.Equal(25, _budget.Left + 2);              // each new attempt charged its one request
    }

    [Fact]
    public async Task Offline_Queued_StartsWhenBack()
    {
        _online.Health = "down";
        var job = await RunNew();
        Assert.Equal(JobState.Queued, job.State);

        _online.Health = "ok";                            // the network-back signal
        _online.Outputs.Add(GoodReport);
        await _runner.ResumeAsync(CancellationToken.None);

        var after = _ledger.Get(job.Id)!;
        Assert.Equal(JobState.Ready, after.State);
        Assert.Null(after.Error);
        Assert.Single(_online.Starts);
    }

    [Fact]
    public async Task Decide_OnlyAnExistingOption()
    {
        _online.Outputs.Add(GoodReport);
        var job = await RunNew();

        _runner.Decide(job.Id, "Z");
        Assert.Equal(JobState.Ready, _ledger.Get(job.Id)!.State);
        _runner.Decide(job.Id, "A");
        var after = _ledger.Get(job.Id)!;
        Assert.Equal(JobState.Decided, after.State);
        Assert.Equal("A", after.Choice);
    }

    [Fact(Timeout = 20_000)]   // a hanging stream must fail the test, never hang the suite
    public async Task Stop_AskedDuringRun_StopsTheRun()
    {
        var id = _runner.Start("سؤال", 10);
        _online.OnStart = () => _runner.Stop(id);
        _online.Script = (_, _) => [Started("web_search", "d1"), FakeHermes.Hang];

        var job = await _runner.RunAsync(id, CancellationToken.None);

        Assert.Equal(JobState.Stopped, job.State);
        Assert.Null(job.Error);
        Assert.Equal(["r1"], _online.Stopped);
        Assert.False(_runner.Busy);
    }

    [Fact(Timeout = 20_000)]   // a hanging stream must fail the test, never hang the suite
    public async Task Finish_AskedDuringRun_WritesWhatItHas()
    {
        var id = _runner.Start("سؤال", 10);
        _online.OnStart = () => _runner.Finish(id);
        _online.Outputs.Add("");
        _online.Outputs.Add(GoodReport);
        _online.Script = (run, _) => run == "r1" ? [Started("web_search", "d1"), FakeHermes.Hang] : [Done];

        var job = await _runner.RunAsync(id, CancellationToken.None);

        Assert.Equal(JobState.Ready, job.State);
        Assert.Equal(["r1"], _online.Stopped);
        Assert.Equal(ResearchReport.FinishPrompt, _online.Starts[1].Input);
    }

    /// <summary>Task 17 review ruling 10 (spec §5.5): «ابحثي أعمق بهاد» is a new job in the parent's Hermes session, its goal the chosen option.</summary>
    [Fact]
    public async Task Deeper_NewJobInTheParentsSession_GoalFromTheOption()
    {
        _online.Outputs.Add(GoodReport);
        _online.Outputs.Add(GoodReport);
        var parent = await RunNew();
        Assert.Equal(JobState.Ready, parent.State);

        var id = _runner.StartDeeper(parent.Id, "A", 0);
        Assert.NotNull(id);
        var child = _ledger.Get(id!)!;
        Assert.Equal(JobState.Queued, child.State);
        Assert.Equal(JobRunner.DefaultMinutes, child.Minutes);
        Assert.Equal(parent.SessionId, child.SessionId);
        Assert.Contains("أ", child.Goal);                     // the option's title
        Assert.Contains("أحسن لابتوب للبرمجة؟", child.Goal);   // his question, for context
        Assert.Equal(JobState.Ready, _ledger.Get(parent.Id)!.State);   // the parent is not decided by it

        var done = await _runner.RunAsync(id!, CancellationToken.None);
        Assert.Equal(JobState.Ready, done.State);
        Assert.Equal(2, _online.Starts.Count);
        Assert.Equal(_online.Starts[0].Session, _online.Starts[1].Session);   // same Hermes session
        Assert.Equal(child.Goal, _online.Starts[1].Input);

        // an option it does not have, an unknown or unready parent: nothing is queued
        Assert.Null(_runner.StartDeeper(parent.Id, "Z", 10));
        Assert.Null(_runner.StartDeeper("nope", "A", 10));
        var queued = _runner.Start("سؤال تاني", 10);
        Assert.Null(_runner.StartDeeper(queued, "A", 10));
        Assert.Equal(2 + 1, _ledger.All().Count);
    }

    [Fact]
    public void Start_WithParent_ReusesTheParentSession()
    {
        var parent = _ledger.Add(JobRunner.Type, "q", 10);
        _ledger.Move(parent.Id, JobState.Running, j => j with { SessionId = "sahar-p0" });
        var child = _ledger.Get(_runner.Start("deeper", 10, parent.Id))!;
        Assert.Equal("sahar-p0", child.SessionId);
        var fresh = _ledger.Get(_runner.Start("fresh", 10))!;
        Assert.Null(fresh.SessionId);   // its own session is named when it starts
        var orphan = _ledger.Get(_runner.Start("orphan", 10, "gone"))!;
        Assert.Null(orphan.SessionId);
    }

    [Fact]
    public async Task JobInfo_And_Result_CarryNoTextButTheCard()
    {
        _online.Outputs.Add(GoodReport);
        var job = await RunNew();

        var info = JobInfo.From(job);
        Assert.Equal(new JobInfo(job.Id, "ready", "online", 0, 1, 0, 10, 1, 2, null), info);
        Assert.Equal("paused-quota", JobInfo.StateName(JobState.PausedQuota));
        var line = Sahar.Core.Mind.Protocol.MindWire.Encode(new Sahar.Core.Mind.Protocol.MindMsg { T = "job", JobInfo = info });
        Assert.DoesNotContain("لابتوب", line);
        Assert.DoesNotContain("example", line);
        Assert.Equal(info, Sahar.Core.Mind.Protocol.MindWire.Decode(line)!.JobInfo);
        Assert.NotNull(Sahar.Core.Mind.Protocol.MindWire.Decode(Sahar.Core.Mind.Protocol.MindWire.Encode(new Sahar.Core.Mind.Protocol.MindMsg { T = "job-op", Op = "stop", Id = job.Id })));
        Assert.NotNull(Sahar.Core.Mind.Protocol.MindWire.Decode(Sahar.Core.Mind.Protocol.MindWire.Encode(new Sahar.Core.Mind.Protocol.MindMsg { T = "job-result", Id = job.Id })));

        var back = JobWire.ResultFrom(JobWire.Result(job.Verified!))!;
        Assert.Equal([SourceCheck.Verified], back.Options[0].Checks);
        Assert.Equal("the battery lasts for twelve hours easily", back.Options[0].Option.Sources[0].Quote);
        Assert.Equal("A", back.RecommendOption);
    }

    /// <summary>A scripted Hermes: run ids r1, r2… in start order; each run's events come from <see cref="Script"/> and its
    /// status from <see cref="StatusOf"/> (default: completed with the next of <see cref="Outputs"/>).</summary>
    private sealed class FakeHermes : IHermes
    {
        public static readonly HermesEvent Hang = new("test.hang", null, null);
        public static readonly HermesEvent HookEv = new("test.hook", null, null);
        public static readonly HermesEvent Drop = new("test.drop", null, null);
        public static HermesEvent Jump(TimeSpan d) => new("test.advance", d.TotalSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture), null);

        public string Health = "ok";
        public IReadOnlyList<string> Tools = ["web_search", "web_extract"];
        public Exception? StartError;
        public Action? OnStart;
        public Action<TimeSpan>? Advance;
        public Func<DateTimeOffset> Clock = () => DateTimeOffset.UtcNow;
        public Func<string, int, IReadOnlyList<HermesEvent>> Script = (_, _) => [Done];
        public Func<string, HermesRun?> StatusOf = _ => null;
        public readonly List<string> Outputs = [];
        public readonly List<(string Input, string Instructions, string? Session, string Key)> Starts = [];
        public readonly List<string> Stopped = [];
        public readonly List<(string, HermesControl)> Denied = [];
        public int HealthCalls, Consumed;
        public int StartCount { get { lock (Starts) return Starts.Count; } }
        /// <summary>Awaited once by every run's stream, before its first event (<see cref="Release"/> ends every wait).</summary>
        public Func<CancellationToken, Task>? Wait;
        public Func<string, Exception?> StreamError = _ => null;
        private readonly TaskCompletionSource _go = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void Release() => _go.TrySetResult();
        private readonly Dictionary<string, int> _runIndex = [];
        private readonly Dictionary<string, int> _listens = [];
        public int Listens(string runId) { lock (_listens) return _listens.GetValueOrDefault(runId); }

        public Task<string> HealthAsync(CancellationToken ct) { HealthCalls++; return Task.FromResult(Health); }
        public Action? OnTools, Hook;
        public Task<IReadOnlyList<string>> ToolsAsync(CancellationToken ct) { OnTools?.Invoke(); return Task.FromResult(Tools); }
        public Task<bool> RunsSupportedAsync(CancellationToken ct) => Task.FromResult(true);
        public bool ResolvesUnknown;
        public Exception? ResolveError;
        public readonly List<(string Run, string Admission, int Generation)> Resolved = [];
        public Task<bool> ResolvesUnknownAsync(CancellationToken ct) => Task.FromResult(ResolvesUnknown);
        public Task ResolveUnknownAsync(string runId, string admissionId, int generation, CancellationToken ct)
        {
            lock (Starts) Resolved.Add((runId, admissionId, generation));
            return ResolveError is { } e ? Task.FromException(e) : Task.CompletedTask;
        }

        public Task<string> StartAsync(string input, string instructions, string? sessionId, string idempotencyKey, CancellationToken ct)
        {
            lock (Starts)
            {
                Starts.Add((input, instructions, sessionId, idempotencyKey));
                if (StartError is { } e) throw e;
                OnStart?.Invoke();
                var id = "r" + Starts.Count;
                _runIndex[id] = Starts.Count - 1;
                return Task.FromResult(id);
            }
        }

        /// <summary>When set, answers every status call (n = 1, 2, …): may throw or hang.</summary>
        public Func<string, int, CancellationToken, Task<HermesRun>>? StatusBehaviour;
        private int _statusCalls;
        public static async Task<HermesRun> HangStatus(CancellationToken ct) { await Task.Delay(Timeout.Infinite, ct); throw new OperationCanceledException(ct); }

        public Task<HermesRun> StatusAsync(string runId, CancellationToken ct)
        {
            if (StatusBehaviour is { } b) return b(runId, Interlocked.Increment(ref _statusCalls), ct);
            if (StatusOf(runId) is { } s) return Task.FromResult(s);
            lock (Starts)
            {
                if (Stopped.Contains(runId)) return Task.FromResult(new HermesRun("cancelled", null, null, [], null));
                var i = _runIndex.TryGetValue(runId, out var n) ? n : -1;
                var output = i >= 0 && i < Outputs.Count ? Outputs[i] : null;
                return Task.FromResult(new HermesRun("completed", output, null, [], null));
            }
        }

        public async IAsyncEnumerable<HermesEvent> EventsAsync(string runId, [EnumeratorCancellation] CancellationToken ct)
        {
            int listen;
            lock (_listens) { _listens[runId] = listen = _listens.GetValueOrDefault(runId) + 1; }
            if (listen > 1) yield break;   // a re-listen after the run ended: nothing new
            if (Wait is { } wait) await await Task.WhenAny(wait(ct), _go.Task);
            if (StreamError(runId) is { } broken) throw broken;
            foreach (var ev in Script(runId, listen))
            {
                ct.ThrowIfCancellationRequested();
                if (ev.Type == "test.advance") { Advance?.Invoke(TimeSpan.FromSeconds(double.Parse(ev.Tool!, System.Globalization.CultureInfo.InvariantCulture))); continue; }
                if (ev.Type == "test.hang") { await Task.Delay(Timeout.Infinite, ct); yield break; }
                if (ev.Type == "test.hook") { Hook?.Invoke(); continue; }
                if (ev.Type == "test.drop") throw new IOException("the stream dropped");
                Interlocked.Increment(ref Consumed);
                yield return ev;
                await Task.Yield();
            }
        }

        public Action? OnStop;
        public Task StopAsync(string runId, CancellationToken ct) { lock (Starts) Stopped.Add(runId); OnStop?.Invoke(); return Task.CompletedTask; }
        public Task DenyAsync(string runId, HermesControl control, CancellationToken ct) { lock (Starts) Denied.Add((runId, control)); return Task.CompletedTask; }
    }

    /// <summary>Counts the job records written (a quiet wait writes none).</summary>
    private sealed class CountingBox(ISecretBox inner) : ISecretBox
    {
        public int JobWrites;
        public int FailJobWrites;   // the next n job writes find the box busy
        public byte[]? Read(string name) => inner.Read(name);
        public bool TryRead(string name, out byte[]? data) => inner.TryRead(name, out data);
        public void Write(string name, ReadOnlySpan<byte> data)
        {
            if (name.StartsWith(JobLedger.Prefix, StringComparison.Ordinal))
            {
                if (Interlocked.Decrement(ref FailJobWrites) >= 0) throw new MindStoreException("locked");
                Interlocked.Increment(ref JobWrites);
            }
            inner.Write(name, data);
        }
        public void Delete(string name) => inner.Delete(name);
        public IReadOnlyList<string> Names() => inner.Names();
    }
}
