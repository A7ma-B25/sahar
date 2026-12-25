using Sahar.Core.Jobs.Hermes;
using Sahar.Core.Teams;

namespace Sahar.Core.Jobs;

/// <summary>
/// 0.27 the job loop (spec §5–§10, §7.1; lessons 14-45, 15-12, 15-13, 15-14, 15-16, 14-38): hands his research question to an
/// isolated Hermes profile through its Runs API, watches the run with the caps, and settles the job with verified options.
/// Online jobs run side by side (<see cref="Together"/>, 25/12); one on her own brain runs alone. Every transition is written to the <see cref="JobLedger"/> before the next step (Running → Running records
/// the run id and each tool step), so <see cref="ResumeAsync"/> picks a job up where it was after a restart.
/// <list type="bullet">
/// <item>Before a run: the brain is chosen in code (<see cref="BrainChooser"/>), then the fixed check on that profile — Hermes up,
/// the Runs API there, the tools ⊆ {web_search, web_extract} (<see cref="ToolsetInvariant"/>). Hermes down keeps the job
/// <c>Queued</c> (error <c>down</c>); later kicks only probe the health, writing and sending nothing while it stays down.
/// The kill switch and his stop are checked again right before the big brain loads, before the reservation and before the start.</item>
/// <item>During a run: 5 identical starts (<see cref="LoopBreaker"/>) or more than 8 starts a minute (<see cref="Velocity"/>) stop it;
/// any pending approval is denied and the job fails; the kill switch is checked on every event and on a 1 s tick that never waits
/// for a status call; a dropped stream is followed by the status (listen again, or settle); the time limit (online ≤ 20 min,
/// local 40) or the 12th tool step stops it and asks one «write what you have» run in the same session.</item>
/// <item>After: the report is parsed (one repair run on a bad one, then <c>Failed</c> with the raw text kept), each quote is checked
/// against the page fetched here (<see cref="QuoteCheck"/>), and the job is <c>Ready</c>. The budget reserves 12 per online attempt
/// and is settled once at the attempt's end (tool steps + 1, plus one per extra run, capped at 12).</item>
/// <item>A 429 marks the day's quota and moves on without using one of the 3 tries: local when the big brain can run, else
/// <c>PausedQuota</c>, requeued once the budget day has turned. While others ran beside it a 429 says «too many at once», not «the day is
/// spent»: that job waits a minute and goes on alone (<see cref="Job.Alone"/>). A run that failed, was cancelled, interrupted, unknown or 404 is a
/// new attempt with a new key; after 3 the job fails. An <c>unknown</c> run blocks its Hermes session: it is resolved first when
/// the profile advertises it, else the new attempt gets a new session (final fix wave I5). A restart during «اكتب يلي عندك» asks
/// that finish run again (<see cref="Job.FinishRunId"/>, M4).</item>
/// </list>
/// The ledger and the budget may be locked or unwritable: the loop retries a write a few times, then leaves the job in its last
/// written state for the next resume, and never throws for it. Logs (<see cref="Log"/>) carry the job id, states, counts and
/// error codes only — never the question, a URL, a quote or Hermes' text.
/// </summary>
public sealed class JobRunner(JobLedger ledger, JobBudget budget, Func<JobBrain, IHermes> hermes,
    Func<string, CancellationToken, Task<string?>> fetch, Func<bool> killed,
    Func<CancellationToken, Task<bool>> loadBigModel, Action<Job> changed, Func<DateTimeOffset> now)
{
    public const string Type = "research";
    /// <summary>2د spec §4.3: one staff member's section of a team report — its own instruction (<see cref="TeamSection"/>), checked
    /// per claim, hidden: never re-sent as a result, never rechecked late, no «ادخلي أعمق», never a task.</summary>
    public const string TeamType = "team";
    public const int MaxAttempts = 3;
    public const int DefaultMinutes = 10;
    public const int OnlineMaxMinutes = 20;
    public const int LocalMinutes = 40;
    /// <summary>25/12: online jobs at once: a department's request asks at most this many (<see cref="Teams.TeamPlan.MaxAsks"/>), and one
    /// after another they made him wait four times over for nothing: the work is not on his laptop.</summary>
    public const int Together = TeamPlan.MaxAsks;
    /// <summary>A free provider counts its requests by the minute: after a 429 beside others, the job waits this long and then runs alone.</summary>
    public static readonly TimeSpan CrowdWait = TimeSpan.FromMinutes(1);
    /// <summary>A queued job waits for the others beside it: refused with them (<see cref="Job.NotBefore"/> then), or what is left of today's
    /// quota is in their hands.</summary>
    public const string Crowded = "crowded";
    /// <summary>While others run, a job left waiting (one slow answer of the net, Hermes away for a moment) is tried again after this.</summary>
    public static readonly TimeSpan WaitingAgain = TimeSpan.FromMinutes(2);
    /// <summary>Tool steps per run (spec §7: 12 turns); the profile's <c>agent.max_turns</c> is the second guard.</summary>
    public const int MaxSteps = JobBudget.Reserve;
    /// <summary>How often the watchdog looks at the kill switch, the time limit and his stop (the switch acts within 2 s).</summary>
    public static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);
    /// <summary>A running run's status is asked every this many ticks (pending approvals), never blocking the tick.</summary>
    public const int StatusEvery = 15;
    /// <summary>That background status call gets this long.</summary>
    public static readonly TimeSpan StatusTimeout = TimeSpan.FromSeconds(10);
    /// <summary>Hermes unreachable this many ticks in a row mid-run = the run is interrupted (spec §13: a new attempt when back).</summary>
    public const int DownTicks = 30;
    /// <summary>Polls of «waiting for approval» with an unreadable control before the run fails as «approval» (bug 10).</summary>
    public const int UnreadableApprovalPolls = 3;
    /// <summary>The «write what you have» and repair runs get this long.</summary>
    public static readonly TimeSpan FollowUpLimit = TimeSpan.FromMinutes(5);
    /// <summary>One Hermes call (not the event stream) gets this long; longer = down.</summary>
    public static readonly TimeSpan CallTimeout = TimeSpan.FromSeconds(60);
    private const int RawMax = 16 * 1024;

    /// <summary>Waits (the watchdog's tick, the stop poll, a ledger retry); tests make it instant.</summary>
    public Func<TimeSpan, CancellationToken, Task> Delay { get; init; } = Task.Delay;
    /// <summary>A log line: job id, state, counts and codes only.</summary>
    public Action<string>? Log { get; init; }
    /// <summary>Spec §7.1 «بعد ما تخلص»: called once a local attempt no longer needs the big brain <c>loadBigModel</c> loaded —
    /// right after the run settled (before the pages are checked) or when the flow ends any other way. The caller unloads its
    /// research-only runtime (her own brain is left alone).</summary>
    public Func<Task>? ReleaseBigModel { get; init; }
    /// <summary>0.28 Task 0b: Hermes is down — she starts it (<see cref="HermesGateway"/>). "ok" = it is up now; else the code the
    /// job waits with (<c>no-hermes</c>, <c>not-started</c>, <c>down</c>). Null = nobody starts it here.</summary>
    public Func<CancellationToken, Task<string>>? Wake { get; init; }
    /// <summary>0.28 Task 0b: the network can carry a research now (asked before any quota is spent). Null = not asked.</summary>
    public Func<CancellationToken, Task<bool>>? NetworkOk { get; init; }
    /// <summary>0.32: «محلي فقط» now (<see cref="WebRule.LocalOnlyNow"/>; null = the settings cannot be read). Nothing new goes to the
    /// online brain unless this is a clear false; a run already there is stopped only by a clear true.</summary>
    public required Func<bool?> LocalOnly { get; init; }
    /// <summary>Owner 24/12/2026 («ليش ليرفض إذا أنا عم اطلب؟»): he asked for this search himself: under «محلي فقط» it goes on with a
    /// brain on this laptop, and only the search goes out. False (the exam): nothing of it goes out then.</summary>
    public required Func<Job, bool> His { get; init; }
    /// <summary>0.32: what the brain is chosen from, read before anything is written. May throw <see cref="IOException"/> (the key box
    /// is busy): the job then stays as it is.</summary>
    public required Func<BrainInputs> Brains { get; init; }

    /// <summary>«المقر», the live island: what is really being done on a job this moment — <c>search</c> | <c>read</c> | <c>write</c> (Hermes'
    /// own events) | <c>check</c> (its pages, here) — and null once nothing is. The word only, never what is looked for or read.</summary>
    public Action<string, string?>? Doing { get; init; }

    /// <summary>Codes a queued job waits with: tried again quietly (nothing written, nothing sent) until the reason is gone.</summary>
    public static bool Waits(string? code) => code is "down" or "no-hermes" or "not-started" or SlowNet || Held(code);
    /// <summary>0.32: waits only this job has (no brain may take it): the jobs behind it run, and Hermes is not even asked for its health.</summary>
    public static bool Held(string? code) => code is LocalOnlyCode or BrainChooser.NoBrain or BrainChooser.LocalBusy;
    public const string SlowNet = "slow-net", LocalOnlyCode = "local-only", LocalFailed = "local-failed";

    /// <summary>What is held for one job while it is worked on (all but <see cref="Misses"/> under <see cref="_gate"/>).</summary>
    private sealed class Flow
    {
        public Kind Ask;                          // his stop or «اكتب يلي عندك»
        public CancellationTokenSource? Verify;   // its pages are being checked
        public bool Online;                       // an attempt of it is with the online brain
        public required string Session;           // its Hermes session: one run at a time in each
        public bool Beside;                       // past its start and nobody's way: another job may start beside it
        public bool BigHeld;                      // loadBigModel was asked in this flow and not released yet
        public int Misses;                        // switch reads that failed in a row
    }

    private readonly SemaphoreSlim _lanes = new(Together, Together), _bigOne = new(1, 1);
    private readonly object _gate = new();
    private readonly Dictionary<string, Flow> _flows = new(StringComparer.Ordinal);
    private (string Id, DateTimeOffset At)? _onlineEnded;   // the last online attempt that ended, for «were others beside it?»
    private TaskCompletionSource _news = new(TaskCreationOptions.RunContinuationsAsynchronously);

    /// <summary>A job was added, or one is past its start: the pump looks again whether another may start.</summary>
    private void News() => Interlocked.Exchange(ref _news, new(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult();
    private Flow? FlowOf(string id) { lock (_gate) return _flows.GetValueOrDefault(id); }
    private bool OthersOnline(string id) { lock (_gate) return _flows.Any(f => f.Key != id && f.Value.Online); }
    private static string Session(Job j) => j.SessionId ?? "sahar-" + j.Id;
    private int _nudged;

    /// <summary>The network or Hermes may be back, or a setting changed: a pass that runs now tries again what it left waiting.</summary>
    public void Nudge()
    {
        Interlocked.Exchange(ref _nudged, 1);
        News();
    }

    /// <summary>0.27 Task 19, final fix wave I2: the last fixed check's outcome per profile — "ok", or the code it stopped on
    /// (key-bad, missing-profile, no-runs, tools-extra, tools-empty, down); null before that profile was checked. A code only
    /// (spec §11: «حالة آخر فحص»), never Hermes' text. Shared with her Mind's «افحص هلق» (<see cref="HermesCheck"/>).</summary>
    public HermesChecks Checks { get; init; } = new();

    /// <summary>A job is being worked on right now.</summary>
    public bool Busy { get { lock (_gate) return _flows.Count > 0; } }

    /// <summary>Queues a research job (minutes: default 10, at most 20) and returns its id. The caller runs it
    /// (<see cref="RunAsync"/> / <see cref="ResumeAsync"/>); a short quota ends it <c>PausedQuota</c>, which the caller tells him.
    /// A ledger that cannot write throws (<see cref="IOException"/>).
    /// <para><paramref name="parentId"/> (Task 17 review ruling 10, spec §5.5): the new job runs in the parent's Hermes session (its
    /// <see cref="Job.SessionId"/>, or the one it would get); an unknown parent is ignored (a fresh session).</para>
    /// <para><paramref name="type"/> (2د): <see cref="TeamType"/> for a team section, with its <paramref name="staff"/> member.</para></summary>
    /// <param name="onlineOk">25/12: his yes, for this question only, to the online brain under «محلي فقط».</param>
    public string Start(string goal, int minutes, string? parentId = null, string type = Type, int staff = 0, bool onlineOk = false)
    {
        string? session = null;
        if (parentId is not null && ledger.Get(parentId) is { } parent) session = parent.SessionId ?? "sahar-" + parent.Id;
        var id = ledger.Add(type, goal, minutes <= 0 ? DefaultMinutes : Math.Min(minutes, OnlineMaxMinutes), session, staff, onlineOk).Id;
        News();
        return id;
    }

    /// <summary>«ابحثي أعمق بهاد» (spec §5.5): a new job in the same Hermes session whose goal is the chosen option of a ready (or
    /// decided) research job (2د: never a team section), with his question for context. Null when the parent is unknown or has no such verified option. A ledger
    /// that cannot write throws, as <see cref="Start"/>.</summary>
    public string? StartDeeper(string parentId, string optionId, int minutes, bool onlineOk = false)
    {
        if (ledger.Get(parentId) is not { Type: Type, State: JobState.Ready or JobState.Decided, Verified: { } v } parent) return null;
        if (v.Options.FirstOrDefault(o => o.Option.Id == optionId)?.Option is not { } option) return null;
        return Start(DeeperGoal(parent.Goal, option), minutes, parentId, onlineOk: onlineOk);   // its own leave, never its parent's
    }

    /// <summary>The follow-up's goal: the chosen option (its title and summary) and his first question. Plain words, no URL.</summary>
    public static string DeeperGoal(string question, ReportOption option) =>
        $"ابحث أعمق عن هالخيار بس: «{option.Title}»{(option.Summary.Length > 0 ? " — " + option.Summary : "")}. السؤال الأصلي كان: «{question}». بدي تفاصيل أكتر، ومقارنة أدق، ومصادر جديدة.";

    /// <summary>The whole flow for one job (spec §5–§9), from whatever state it is in; returns it as it was left.</summary>
    public async Task<Job> RunAsync(string jobId, CancellationToken ct)
    {
        await _lanes.WaitAsync(ct);
        try { return await RunCoreAsync(jobId, ct); }
        finally { _lanes.Release(); }
    }

    /// <summary>Spec §8 at her start (and when the network or Hermes is back, and every few minutes while a job waits): paused
    /// jobs go back to the queue once the budget day has turned; every <c>Running</c>/<c>Verifying</c> job is asked about and
    /// carried on, then the queued ones run, each once. A job starts beside others only when all of them are past their start and it
    /// goes online too (<see cref="MayStart"/>); so today's quota is known when it is chosen, and a Hermes that is down is asked once.
    /// No new one starts after a job was left waiting for something every job needs (Hermes down, the switch off); one held for itself
    /// (<see cref="Held"/>, <see cref="Job.NotBefore"/>) is passed over. Returns when the last one ended.</summary>
    public async Task ResumeAsync(CancellationToken ct)
    {
        var live = new List<Task<Job>>();
        var visited = new HashSet<string>(StringComparer.Ordinal);
        var waiting = new List<string>();   // left waiting for something every job needs: no new one starts until it is tried again
        Task? again = null;
        bool halt = false;
        void Waits(Exception e)
        {
            halt = true;
            Log?.Invoke($"job: resume waits ({e.GetType().Name})");   // the ledger is busy or locked: the next signal tries again
        }
        try { await RequeuePausedAsync(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { Waits(e); }
        try
        {
            while (true)
            {
                var news = Volatile.Read(ref _news).Task;   // taken before the look: what comes after it wakes this
                try
                {
                    // one that ended already is heard first: it may say nothing can run
                    while (!halt && !live.Any(t => t.IsCompleted) && Next(visited) is { } next)
                    {
                        visited.Add(next);
                        live.Add(RunAsync(next, ct));
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { Waits(e); }
                if (live.Count == 0) return;
                if (halt) again ??= Delay(WaitingAgain, ct);
                await Task.WhenAny([.. live, news, .. again is null ? Array.Empty<Task>() : [again]]);
                ct.ThrowIfCancellationRequested();
                if (Interlocked.Exchange(ref _nudged, 0) == 1 || again is { IsCompleted: true })
                {
                    (halt, again) = (false, null);
                    visited.ExceptWith(waiting);
                    waiting.Clear();
                }
                foreach (var done in live.Where(t => t.IsCompleted).ToList())
                {
                    live.Remove(done);
                    try
                    {
                        var j = await done;
                        if (j is { State: JobState.Queued, Error: Crowded } && !Later(j)) visited.Remove(j.Id);   // it runs once there is room
                        else if (Waiting(j)) { halt = true; waiting.Add(j.Id); }
                    }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { Waits(e); }
                }
            }
        }
        finally
        {
            // she quits: every flow is let end before the pump does
            try { await Task.WhenAll(live); }
            catch (Exception) { }
        }
    }

    private string? Next(HashSet<string> visited)
    {
        bool alone;
        lock (_gate)
        {
            alone = _flows.Count == 0;
            if (_flows.Count >= Together || _flows.Values.Any(f => !f.Beside)) return null;
        }
        var all = ledger.All().Where(j => !visited.Contains(j.Id)).ToList();
        return all.Where(j => j.State is JobState.Running or JobState.Verifying).Concat(all.Where(j => j.State == JobState.Queued))
            .FirstOrDefault(j => alone || MayStart(j))?.Id;
    }

    /// <summary>Beside the jobs that run now: only its pages are left to check, or it goes to the online brain (what the others hold of
    /// today's quota is counted). Any other waits until it is the only one, and then its brain is chosen anew: what they gave back may
    /// be enough by then.</summary>
    private bool MayStart(Job j)
    {
        if (j.State == JobState.Verifying) return true;
        if (j.Alone || Later(j)) return false;
        lock (_gate) if (_flows.Values.Any(f => f.Session == Session(j))) return false;   // two «ابحثي أعمق» of one card: one after the other
        try { return (Holding(j) ? j.Brain : BrainChooser.Choose(Facts(j))) == JobBrain.Online; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private bool Waiting(Job j) => j.State == JobState.Running || j.State == JobState.Queued && !Held(j.Error) && !Later(j);

    private bool Later(Job j) => j.NotBefore is { } at && now() < at;

    /// <summary>Spec §7 «بكرا»: a paused job is queued again once the online budget is there (the UTC day turned, 03:00 Damascus); one
    /// whose big brain did not load, once its own day has passed (0.32: never again the same day, whatever the quota).</summary>
    private async Task RequeuePausedAsync()
    {
        var paused = ledger.All().Where(j => j.State == JobState.PausedQuota).ToList();
        if (paused.Count == 0) return;
        var quotaBack = !budget.QuotaHitToday && budget.Left >= JobBudget.Reserve;
        foreach (var p in paused.Where(p => p.Error == LocalFailed ? !Later(p) : quotaBack))
        {
            try { await MoveAsync(p, JobState.Queued, j => j with { Error = null, NotBefore = null }); }
            catch (Halt) { }
        }
    }

    /// <summary>«وقّف»: the running job stops (its run is stopped first); a queued or paused one, and one whose pages are being
    /// checked (0.32), is stopped at once. Any attempt it held is settled, never left open.</summary>
    public void Stop(string id)
    {
        Job? stopped = null;
        // the gate is held through the ledger move: the pump can never become active on this job in between
        lock (_gate)
        {
            if (_flows.TryGetValue(id, out var flow))
            {
                flow.Ask = Kind.Stop;
                if (flow.Verify is null) return;   // the flow looks at the ask itself (before the check too, so «verifying» is told before «stopped»)
            }
            try
            {
                var j = ledger.Get(id);
                if (j is null) return;
                if (j.State is JobState.Queued or JobState.PausedQuota) stopped = ledger.Move(id, JobState.Stopped, x => Settled(x, 0) with { Error = null });
                else if (j.State == JobState.Running)
                {
                    // left running while Hermes was down: stop it there when it answers, settle what it may have used
                    if (j.RunId is { } run) _ = BestEffort(h => h.StopAsync(run, CancellationToken.None), j.Brain ?? JobBrain.Online);
                    stopped = ledger.Move(id, JobState.Stopped, x => Settled(x, 0) with { Error = null });
                }
                else if (j.State == JobState.Verifying) stopped = ledger.Move(id, JobState.Stopped, x => x with { Error = null });
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { Log?.Invoke($"job: {id} stop not written ({e.GetType().Name})"); }
            finally
            {
                // not Cancel(): its callbacks run the flow on this thread, under the gate. A stop not written above is written by the flow.
                _ = flow?.Verify?.CancelAsync();
            }
        }
        if (stopped is not null) Notify(stopped);
    }

    /// <summary>«اكتب يلي عندك»: the running job's run is stopped and one run in the same session writes the report from what it found.</summary>
    public void Finish(string id)
    {
        lock (_gate)
            if (_flows.TryGetValue(id, out var flow) && flow.Ask != Kind.Stop) flow.Ask = Kind.Finish;   // bug 3: a stop asked first wins
    }

    /// <summary>«اختار هاد» (spec §5.5): a ready job becomes <c>Decided</c> with an option it really has; anything else is ignored.</summary>
    public void Decide(string id, string optionId)
    {
        try
        {
            if (ledger.Get(id) is not { State: JobState.Ready, Verified: { } v } || !v.Options.Any(o => o.Option.Id == optionId)) return;
            Notify(ledger.Move(id, JobState.Decided, j => j with { Choice = optionId }));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { Log?.Invoke($"job: {id} decide not written ({e.GetType().Name})"); }
    }

    // ---- the flow ----

    private async Task<Job> RunCoreAsync(string jobId, CancellationToken ct)
    {
        // active before the job is read: a Stop from now on is an ask the flow honours, never a ledger move under it
        var flow = new Flow { Session = Session(ledger.Get(jobId) ?? throw new InvalidOperationException("job-unknown")) };
        lock (_gate)
            if (!_flows.TryAdd(jobId, flow)) return ledger.Get(jobId) ?? throw new InvalidOperationException("job-unknown");   // it is worked on already
        try
        {
            BrainInputs? facts = null;
            var job = ledger.Get(jobId) ?? throw new InvalidOperationException("job-unknown");   // a busy box throws (IOException): retried later
            for (var guard = 0; guard < 4 * MaxAttempts; guard++)
            {
                switch (job.State)
                {
                    case JobState.Queued:
                        Ended(jobId, flow);
                        lock (_gate) flow.Beside = false;
                        Doing?.Invoke(jobId, null);   // a new try: the last one's word is over
                        if (Asked(jobId) == Kind.Stop) return await ParkAsync(job, JobState.Stopped, null);
                        if (Killed(jobId, strict: true)) return job;   // the switch is off: nothing new starts
                        if (Later(job)) return job;
                        // 24/12: an online attempt it held is over under «محلي فقط»: settled first, then a brain here may take it.
                        if (Holding(job) && job.Brain == JobBrain.Online && !job.OnlineOk && LocalOnly() == true) job = ledger.WaitsFor(jobId, job.Error, Released) ?? job;
                        facts = Holding(job) ? null : Facts(job);
                        if (facts is not null && BrainChooser.OnlyShort(facts))
                        {
                            if (OthersOnline(jobId)) return Hold(job, Crowded);
                            facts = Facts(job);   // the last of them may have given its part back since the look
                        }
                        if (HeldCode(job, facts) is { } held) return Hold(job, held);
                        if (Waits(job.Error) && !await ReadyAgainAsync(job.Error!, ct)) return job;   // still so: nothing written, nothing sent
                        job = await MoveAsync(job, JobState.Running, j => j with { Error = null, NotBefore = null });
                        break;
                    case JobState.Running:
                        job = await AttemptAsync(job, facts, ct);
                        facts = null;   // used: a new attempt reads them again
                        if (job.State == JobState.Running || job.State == JobState.Queued && (Waits(job.Error) || job.Error is "killed" or Crowded)) return job;
                        break;
                    case JobState.Verifying:
                        return await VerifyAsync(job, ct);
                    default:
                        return job;
                }
            }
            return job;
        }
        catch (Halt h) { return h.Job; }
        finally
        {
            await ReleaseBigAsync(jobId);
            Ended(jobId, flow);
            Kind left;
            lock (_gate)
            {
                _flows.Remove(jobId);
                left = flow.Ask;
            }
            Doing?.Invoke(jobId, null);
            if (left == Kind.Stop) Stop(jobId);   // asked while no run was being watched (the check, Hermes down): stopped now
        }
    }

    /// <summary>Its online attempt is over (kept for the next 429: were others beside it?).</summary>
    private void Ended(string id, Flow flow)
    {
        lock (_gate)
        {
            if (!flow.Online) return;
            flow.Online = false;
            _onlineEnded = (id, now());
        }
    }

    /// <summary>The job is past its start: its share of the quota is held and its run is there, or it needs neither any more.</summary>
    private void Started(Job job)
    {
        lock (_gate)
            if (_flows.TryGetValue(job.Id, out var f)) f.Beside = !job.Alone && job.Brain == JobBrain.Online || job.State == JobState.Verifying;
        News();
    }

    /// <summary>The job holds an attempt already (Hermes went down before the run id came): it goes on with that brain.</summary>
    private static bool Holding(Job job) => job.Reserved > 0 && job.Brain is not null;

    private string? HeldCode(Job job, BrainInputs? facts)
    {
        var brain = facts is null ? job.Brain : BrainChooser.Choose(facts);
        if (Shut(job, brain)) return LocalOnlyCode;
        return brain is null && facts is not null && BrainChooser.Why(facts) is var why && Held(why) ? why : null;
    }

    /// <summary>0.32: a queued job that cannot run here now: its code is written and told once; then nothing is written, sent or asked
    /// (no probe, no Hermes call).</summary>
    private Job Hold(Job job, string code)
    {
        if (job.Error == code || ledger.WaitsFor(job.Id, code) is not { } held) return job;
        Log?.Invoke($"job: {held.Id} queued {code} attempt={held.Attempt} steps={held.Steps}");
        Notify(held);
        return held;
    }

    private async Task<bool> ReadyAgainAsync(string code, CancellationToken ct)
    {
        if (Held(code)) return true;   // no longer held, or it would not have come here
        if (code == SlowNet) return await NetOkAsync(ct);
        string health;
        try { health = await Call(hermes(JobBrain.Online).HealthAsync, ct); }
        catch (HermesException) { health = "down"; }
        return health == "ok" || await WakeAsync(ct) == "ok";
    }

    private async Task<string> WakeAsync(CancellationToken ct)
    {
        if (Wake is null) return "down";
        try { return await Wake(ct); }
        catch (Exception) when (!ct.IsCancellationRequested) { return "down"; }
    }

    private async Task<bool> NetOkAsync(CancellationToken ct)
    {
        if (NetworkOk is null) return true;
        try { return await NetworkOk(ct); }
        catch (Exception) when (!ct.IsCancellationRequested) { return false; }
    }

    /// <summary>Nothing new of this job may go out: «محلي فقط» with the online brain or a job he did not ask for, or settings that
    /// cannot be read. <paramref name="brain"/>: null = not chosen yet.</summary>
    private bool Shut(Job job, JobBrain? brain) => LocalOnly() switch { false => false, true => Barred(job, brain), null => true };

    /// <summary>What «محلي فقط» stops: a job he did not ask for, and the online brain without his leave for this very question.</summary>
    private bool Barred(Job job, JobBrain? brain) => brain == JobBrain.Online && !job.OnlineOk || !His(job);

    /// <summary>What this job's brain is chosen from: with his leave, as with «محلي فقط» off, but only while nothing here can do it.</summary>
    private BrainInputs Facts(Job job) => Brains() is var i && job.OnlineOk && BrainChooser.Choose(i) is null ? i with { LocalOnly = false } : i;

    /// <summary>A run that is there already: only a clear «محلي فقط» stops it.</summary>
    private bool Cut(Job job) => LocalOnly() == true && Barred(job, job.Brain ?? JobBrain.Online);

    /// <summary>The switch, his stop and «محلي فقط», checked again at each step before a run exists (1 s can pass between them). Null =
    /// go on; else the job as parked: the switch and «محلي فقط» keep it queued, his stop stops it; any attempt it held is settled.</summary>
    private async Task<Job?> GateAsync(Job job, JobBrain? brain)
    {
        if (Killed(job.Id, strict: true)) return await MoveAsync(job, JobState.Queued, j => Released(j) with { Error = "killed" });
        if (Asked(job.Id) == Kind.Stop) return await ParkAsync(job, JobState.Stopped, null);
        if (Shut(job, brain)) return await MoveAsync(job, JobState.Queued, j => Released(j) with { Error = LocalOnlyCode });
        return null;
    }

    /// <summary>No quota for this attempt: till tomorrow, unless it is only that others hold it now.</summary>
    private Task<Job> ShortAsync(Job job, string why) => why == "quota-short" && OthersOnline(job.Id)
        ? MoveAsync(job, JobState.Queued, j => j with { Error = Crowded }) : ParkAsync(job, JobState.PausedQuota, why);

    /// <summary>One attempt of a <c>Running</c> job: a fresh start, or the run it already has.</summary>
    /// <param name="facts">read before the job was moved to running; null: read here (a job left running with no run).</param>
    private async Task<Job> AttemptAsync(Job job, BrainInputs? facts, CancellationToken ct)
    {
        if (job.RunId is { } existing) return await ContinueAsync(job, existing, ct);

        if (await GateAsync(job, Holding(job) ? job.Brain : null) is { } gated) return gated;   // else the brain of an attempt that is over
        if (!Holding(job)) facts ??= Facts(job);
        if ((Holding(job) ? job.Brain : BrainChooser.Choose(facts!)) is not { } b)
        {
            var why = BrainChooser.Why(facts!);
            return Held(why) ? await MoveAsync(job, JobState.Queued, j => j with { Error = why }) : await ShortAsync(job, why);
        }
        var h = hermes(b);
        lock (_gate) if (_flows.TryGetValue(job.Id, out var flow)) flow.Online = b == JobBrain.Online;

        // the fixed check (spec §6), by code the agent cannot edit (lesson 15-08); its code is kept per profile (I2)
        try
        {
            // down keeps the job queued (any attempt it holds stays held: the same key on resume)
            if (await Call(h.HealthAsync, ct) is not "ok" and var health)
            {
                var woken = health == "down" ? await WakeAsync(ct) : health;
                if (woken != "ok")
                {
                    Checks.Set(b, health);
                    return health == "down" ? await MoveAsync(job, JobState.Queued, j => j with { Error = woken }) : await FailAsync(job, health);
                }
            }
            if (!await Call(h.RunsSupportedAsync, ct)) { Checks.Set(b, "no-runs"); return await FailAsync(job, "no-runs"); }
            if (ToolsetInvariant.Problem(await Call(h.ToolsAsync, ct)) is { } problem) { Checks.Set(b, "tools-" + problem); return await FailAsync(job, "tools-" + problem); }
            Checks.Set(b, "ok");
        }
        catch (HermesQuota) { return await QuotaAsync(job); }
        catch (HermesException e) when (e.Code == "down") { Checks.Set(b, "down"); return await MoveAsync(job, JobState.Queued, j => j with { Error = "down" }); }
        catch (HermesException e) { Checks.Set(b, e.Code); return await FailAsync(job, e.Code); }

        if (await GateAsync(job, b) is { } beforeProbe) return beforeProbe;
        // a job that already holds an attempt goes on with its key; only a fresh one waits for a better line
        if (job.Reserved == 0 && !await NetOkAsync(ct)) return await MoveAsync(job, JobState.Queued, j => j with { Error = SlowNet });
        if (await GateAsync(job, b) is { } beforeLoad) return beforeLoad;
        // the 0.18 guard passed (chooser) but the load failed: «بكرا» like §7 case 3, with its own code so she can say why
        if (b == JobBrain.Local && !await LoadBigAsync(job.Id, ct))
        {
            if (await GateAsync(job, b) is { } whileLoading) return whileLoading;   // the switch or his stop, not a brain that failed
            return await MoveAsync(job, JobState.PausedQuota, j => Settled(j, 0, job.Steps) with
            {
                Error = LocalFailed, NotBefore = new DateTimeOffset(now().UtcDateTime.Date.AddDays(1), TimeSpan.Zero),
            });
        }
        if (await GateAsync(job, b) is { } beforeReserve) return beforeReserve;
        if (b == JobBrain.Online && !budget.TryReserve(job.Id)) return await ShortAsync(job, budget.QuotaHitToday ? "quota" : "quota-short");
        // Reserved marks the attempt's 12 as held (online: in the budget; local: counted only, spec §7.1) until settled once
        job = await MoveAsync(job, JobState.Running, j => j with
        {
            Brain = b, Reserved = JobBudget.Reserve, Steps = 0, Error = null,
            QuotaOut = facts is null ? j.QuotaOut : b == JobBrain.Local && facts.HasOnlineKey && !facts.LocalFirst && !facts.LocalOnly,
            SessionId = j.SessionId ?? "sahar-" + j.Id,
        });
        if (await GateAsync(job, b) is { } beforeStart) return beforeStart;   // settles the reservation just made

        string run;
        try { run = await Call(c => h.StartAsync(job.Goal, Instructions(job), job.SessionId, job.IdempotencyKey, c), ct); }
        catch (HermesQuota) { return await QuotaAsync(job); }
        catch (HermesException e) when (e.Code == "down") { return job; }   // maybe started: the same key finds it on resume
        catch (HermesException e) when (e.Code is "key-bad" or "missing-profile") { return await FailAsync(job, e.Code); }
        catch (HermesException) { return await RetryAsync(await SettleAsync(job), "interrupted"); }
        job = await MoveAsync(job, JobState.Running, j => j with { RunId = run, Started = now() });
        Started(job);

        if (Killed(job.Id, strict: true)) { await StopRunAsync(h, run, ct); return await ParkAsync(job, JobState.Stopped, "killed"); }
        return await WatchMainAsync(job, h, run, ct);
    }

    /// <summary>Spec §8: a run it already had (a restart, or Hermes was down for a while).</summary>
    private async Task<Job> ContinueAsync(Job job, string run, CancellationToken ct)
    {
        var h = hermes(job.Brain ?? JobBrain.Online);
        lock (_gate) if (_flows.TryGetValue(job.Id, out var flow)) flow.Online = job.Brain != JobBrain.Local;
        Started(job);
        if (job.FinishRunId is { } finishing)
        {
            // final fix wave M4: she restarted during «اكتب يلي عندك» — that finish run is asked about again (same key, same run),
            // never a whole new attempt
            var (f, output, ok) = await FollowUpAsync(job, h, ResearchReport.FinishPrompt, "finish", ct, finishing);
            return ok ? await ReportAsync(f, h, output, 1, ct) : f;
        }
        if (Check(job, DateTimeOffset.MaxValue, main: true) is { Kind: Kind.Kill or Kind.Stop or Kind.LocalOnly } early) return await EndAsync(job, h, run, early, ct);
        HermesRun? st = null;
        for (var woken = false; st is null; woken = true)
        {
            try
            {
                var (answer, stop) = await RaceAsync(c => h.StatusAsync(run, c), job, DateTimeOffset.MaxValue, main: true, ct);
                if (stop is { Kind: Kind.Kill or Kind.Stop or Kind.LocalOnly }) return await EndAsync(job, h, run, stop, ct);
                if (stop is not null) return await WatchMainAsync(job, h, run, ct);   // «اكتب يلي عندك» pressed meanwhile: the watch takes it
                st = answer!;
            }
            catch (HermesQuota) { return await QuotaAsync(job); }
            catch (HermesException e) when (e.Code == "down")
            {
                // 25/12: a Hermes she started went with her (she was closed in the middle): nobody else brings it back, and the job stood here for good
                if (woken || await WakeAsync(ct) != "ok") return job;   // still away: the waiting loop asks again
            }
            catch (HermesException e) when (e.Code is "key-bad" or "missing-profile") { return await FailAsync(job, e.Code); }
            catch (HermesException) { return await RetryAsync(await SettleAsync(job), "interrupted"); }   // 404 and the rest: a new attempt
        }
        if (st.Pending.Count > 0) return await EndAsync(job, h, run, new Outcome(Kind.Approval, Pending: st.Pending), ct);
        switch (st.Status)
        {
            case "completed":
                return await ReportAsync(job, h, st.Output, 0, ct);
            case "started" or "running" or "stopping" or "waiting_for_approval" or "queued" or "pending":
                if (job.Brain == JobBrain.Local) await LoadBigAsync(job.Id, ct);   // only when it will be watched
                return await WatchMainAsync(job, h, run, ct);
            case "unknown":
                return await UnknownAsync(job, h, run, st, ct);
            default:
                return await RetryAsync(await SettleAsync(job), "interrupted");
        }
    }

    private async Task<Job> WatchMainAsync(Job job, IHermes h, string run, CancellationToken ct)
    {
        var limit = TimeSpan.FromMinutes(job.Brain == JobBrain.Local ? LocalMinutes : Math.Clamp(job.Minutes, 1, OnlineMaxMinutes));
        var (o, watched) = await WatchAsync(job, h, run, (job.Started ?? now()) + limit, main: true, ct);
        job = watched;
        if (o.Kind == Kind.Completed) return await ReportAsync(job, h, o.Output, 0, ct);
        if (o.Kind is not (Kind.Finish or Kind.Timeout or Kind.Cap)) return await EndAsync(job, h, run, o, ct);

        // «اكتب يلي عندك» (spec §7.2), the time limit and the 12-step cap: stop it, then one run in the same session without tools
        lock (_gate)
            if (_flows.TryGetValue(job.Id, out var flow) && flow.Ask == Kind.Finish) flow.Ask = Kind.None;   // used: a second press does not cut the finish run
        await StopRunAsync(h, run, ct);
        await WaitStoppedAsync(job, h, run, ct);
        var (f, output, ok) = await FollowUpAsync(job, h, ResearchReport.FinishPrompt, "finish", ct);
        return ok ? await ReportAsync(f, h, output, 1, ct) : f;
    }

    /// <summary>Parses the report; on a bad one asks one repair run in the same session; then settles and verifies.</summary>
    private async Task<Job> ReportAsync(Job job, IHermes h, string? output, int extraRuns, CancellationToken ct)
    {
        var report = Parse(job, output ?? "");
        if (report is null)
        {
            var (r, repaired, ok) = await FollowUpAsync(job, h, ResearchReport.RepairPrompt, "repair", ct);
            if (!ok) return r;
            job = r;
            extraRuns++;
            report = Parse(job, repaired ?? "");
            if (report is null)
            {
                var raw = !string.IsNullOrWhiteSpace(repaired) ? repaired : output;
                if (raw is { Length: > RawMax }) raw = raw[..RawMax];
                return await MoveAsync(job, JobState.Failed, j => Settled(j, extraRuns, job.Steps) with { Error = "bad-report", Raw = raw });
            }
        }
        job = await MoveAsync(job, JobState.Verifying, j => Settled(j, extraRuns, job.Steps) with { Report = report, Raw = null });
        return await VerifyAsync(job, ct);
    }

    /// <summary>2د: a team section gets its member's fixed instruction (the research leader's when the number is unknown).</summary>
    private static string Instructions(Job job) => job.Type == TeamType
        ? TeamSection.Instructions(StaffRegistry.Get(job.Staff) ?? StaffRegistry.Leader(StaffRegistry.Research))
        : ResearchReport.Instructions;

    private static ResearchReport? Parse(Job job, string text) => job.Type == TeamType ? TeamSection.Parse(text) : ResearchReport.Parse(text);

    /// <summary>Spec §9: each cited page fetched here, each quote looked for on it; the result is shown, never edits the report.</summary>
    public const int MaxPages = 24;

    private async Task<Job> VerifyAsync(Job job, CancellationToken ct)
    {
        using var own = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var flow = FlowOf(job.Id)!;   // only ever inside one
        Ended(job.Id, flow);
        lock (_gate)
        {
            flow.Verify = own;   // from here «وقّف» writes the stop itself; one that came before is seen here
            if (Asked(job.Id) == Kind.Stop) own.Cancel();
        }
        try
        {
            await ReleaseBigAsync(job.Id);   // the run is settled: checking pages needs no brain
            Started(job);
            own.Token.ThrowIfCancellationRequested();
            Doing?.Invoke(job.Id, "check");
            return await CheckPagesAsync(job, own.Token);
        }
        catch (OperationCanceledException) when (own.IsCancellationRequested && !ct.IsCancellationRequested)
        {
            return await MoveAsync(job, JobState.Stopped, j => j with { Error = null });   // already written: the move is illegal and ends the flow
        }
        finally { lock (_gate) flow.Verify = null; }   // held through the «ready» write: a stop before it wins
    }

    private async Task<Job> CheckPagesAsync(Job job, CancellationToken ct)
    {
        if (job.Report is not { } report) return await MoveAsync(job, JobState.Failed, j => j with { Error = "bad-report" });
        // all at once: a dead page costs up to two timeouts, and one after another they would add up to minutes
        using var slots = new SemaphoreSlim(6);
        async Task<(string Url, string? Text)> Page(string u)
        {
            await slots.WaitAsync(ct);
            try { return (u, await PageAsync(job, u, ct)); }
            finally { slots.Release(); }
        }
        // a report comes from what a model read on the web: never more than MaxPages, the rest count as unreachable
        var pages = (await Task.WhenAll(report.Options.SelectMany(o => o.Sources).Select(s => s.Url).Distinct(StringComparer.Ordinal).Take(MaxPages).Select(Page)))
            .ToDictionary(p => p.Url, p => p.Text, StringComparer.Ordinal);
        var checks = new List<IReadOnlyList<SourceCheck>>(report.Options.Count);
        foreach (var option in report.Options)
        {
            var list = new List<SourceCheck>(option.Sources.Count);
            foreach (var s in option.Sources) list.Add(QuoteCheck.Check(s.Quote, pages.GetValueOrDefault(s.Url)));
            checks.Add(list);
        }
        var verified = QuoteCheck.Verify(report, checks);
        Log?.Invoke($"job: {job.Id} verified {verified.Options.Count(o => o.Confirmed)}/{verified.Options.Count}");
        // final fix wave I4: the per-source outcome counts, so the laptop trial can tell blocked pages from wrong quotes (numbers only)
        var all = checks.SelectMany(c => c).ToList();
        Log?.Invoke($"job: {job.Id} sources verified={all.Count(c => c == SourceCheck.Verified)} not-found={all.Count(c => c == SourceCheck.NotFound)} unreachable={all.Count(c => c == SourceCheck.Unreachable)}");
        ct.ThrowIfCancellationRequested();
        return await MoveAsync(job, JobState.Ready, j => j with { Verified = verified, CheckedAt = now() });
    }

    // ---- 0.28 Task 0b: pages that did not answer are asked again by herself (no new request) ----

    public const int MaxRechecks = 2;
    public static readonly TimeSpan RecheckAfter = TimeSpan.FromMinutes(15), RecheckUntil = TimeSpan.FromHours(6);

    private bool MayRecheck(Job j) => j is { Type: Type, State: JobState.Ready, Verified: { } v, CheckedAt: { } at, Rechecks: < MaxRechecks }
        && now() - at < RecheckUntil && v.Options.Any(o => o.Checks.Contains(SourceCheck.Unreachable));

    /// <summary>A ready job still has pages to ask again (her Mind stays up for it).</summary>
    public bool RecheckWaits() => ledger.All().Any(MayRecheck);

    /// <summary>The pages of ready jobs that did not answer, asked again (twice at most, a quarter of an hour apart). Returns the
    /// jobs whose result changed. A source that answered before is never asked again and never changes.</summary>
    public async Task<IReadOnlyList<Job>> RecheckAsync(CancellationToken ct)
    {
        var changedJobs = new List<Job>();
        foreach (var j in ledger.All().Where(j => MayRecheck(j) && now() - j.CheckedAt >= RecheckAfter).ToList())
        {
            if (!Web(j)) return changedJobs;   // no page may be opened: the try is not used up
            var v = j.Verified!;
            var pages = new Dictionary<string, string?>(StringComparer.Ordinal);
            bool news = false;
            var options = new List<VerifiedOption>(v.Options.Count);
            foreach (var o in v.Options)
            {
                var checks = o.Checks.ToArray();
                for (var i = 0; i < checks.Length && i < o.Option.Sources.Count; i++)
                {
                    if (checks[i] != SourceCheck.Unreachable) continue;
                    var s = o.Option.Sources[i];
                    if (!pages.TryGetValue(s.Url, out var text))
                    {
                        if (pages.Count >= MaxPages) continue;
                        pages[s.Url] = text = await PageAsync(j, s.Url, ct);
                    }
                    checks[i] = QuoteCheck.Check(s.Quote, text);
                    news |= checks[i] != SourceCheck.Unreachable;
                }
                options.Add(o with { Checks = checks, Confirmed = checks.Contains(SourceCheck.Verified) });
            }
            if (!Web(j)) return changedJobs;   // turned off in the middle of it
            try
            {
                if (ledger.Reverified(j.Id, v with { Options = options }, now()) is not { } kept) continue;
                Log?.Invoke($"job: {j.Id} pages asked again {kept.Rechecks}/{MaxRechecks}{(news ? ", changed" : "")}");
                if (news) changedJobs.Add(kept);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log?.Invoke($"job: {j.Id} recheck not written ({e.GetType().Name})"); }
        }
        return changedJobs;
    }

    /// <summary>Pages may be opened for this job now.</summary>
    private bool Web(Job job) => LocalOnly() switch { false => true, true => His(job), null => false };

    private async Task<string?> PageAsync(Job job, string url, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();   // a slot freed by the cancel itself opens no page
        if (!Web(job)) return null;
        try { return await fetch(url, ct); }
        catch (Exception) when (!ct.IsCancellationRequested) { return null; }   // unreachable, never not-found
    }

    /// <summary>The finish or repair run: same session, its own key, a short limit. Ok: the job is still <c>Running</c> and
    /// the output is the run's; else the job was already moved (stopped, failed, a new attempt).</summary>
    /// <param name="existing">final fix wave M4: the finish run already started before a restart — watched again, not started.</param>
    private async Task<(Job Job, string? Output, bool Ok)> FollowUpAsync(Job job, IHermes h, string prompt, string tag, CancellationToken ct, string? existing = null)
    {
        // the main run is already over: a kill or his stop here ends the job (no later attempt, nothing queued)
        if (Killed(job.Id, strict: true)) return (await ParkAsync(job, JobState.Stopped, "killed"), null, false);
        if (Asked(job.Id) == Kind.Stop) return (await ParkAsync(job, JobState.Stopped, null), null, false);
        if (Cut(job))
        {
            if (existing is not null) await StopRunAsync(h, existing, ct);
            return (await RetryAsync(await SettleAsync(job), LocalOnlyCode, quota: true), null, false);
        }
        if (job.Brain == JobBrain.Local && FlowOf(job.Id) is { BigHeld: false }) await LoadBigAsync(job.Id, ct);   // a resumed local job: only now it needs the brain
        string run;
        if (existing is not null) run = existing;
        else
        {
            try { run = await Call(c => h.StartAsync(prompt, Instructions(job), job.SessionId, job.IdempotencyKey + "-" + tag, c), ct); }
            catch (HermesQuota) { return (await QuotaAsync(job), null, false); }
            catch (HermesException e) when (e.Code is "key-bad" or "missing-profile") { return (await FailAsync(job, e.Code), null, false); }
            catch (HermesException) { return (await RetryAsync(await SettleAsync(job), "interrupted"), null, false); }   // down too: settled, never left unwatched
            // M4: the finish run's id is written before it is watched (a restart from here asks it again)
            if (tag == "finish") job = await MoveAsync(job, JobState.Running, j => j with { FinishRunId = run });
        }
        if (Killed(job.Id, strict: true)) { await StopRunAsync(h, run, ct); return (await MoveAsync(job, JobState.Stopped, j => Settled(j, 1, job.Steps) with { Error = "killed" }), null, false); }
        var (o, watched) = await WatchAsync(job, h, run, now() + FollowUpLimit, main: false, ct);
        if (o.Kind == Kind.Completed) return (watched, o.Output, true);
        if (o.Kind is Kind.Finish or Kind.Timeout)
        {
            await StopRunAsync(h, run, ct);
            return (await MoveAsync(watched, JobState.Failed, j => Settled(j, 1, watched.Steps) with { Error = "timeout" }), null, false);
        }
        return (await EndAsync(watched, h, run, o, ct), null, false);
    }

    /// <summary>Every way a run ends other than a report (the attempt's budget is settled here).</summary>
    private async Task<Job> EndAsync(Job job, IHermes h, string run, Outcome o, CancellationToken ct)
    {
        switch (o.Kind)
        {
            case Kind.Kill:
                await StopRunAsync(h, run, ct);
                return await ParkAsync(job, JobState.Stopped, "killed");
            case Kind.Stop:
                await StopRunAsync(h, run, ct);
                return await ParkAsync(job, JobState.Stopped, null);
            case Kind.LocalOnly:
                // a new attempt number, not one of the 3 tries: with the old key Hermes would answer with the run just stopped
                await StopRunAsync(h, run, ct);
                return await RetryAsync(await SettleAsync(job), LocalOnlyCode, quota: true);
            case Kind.Loop or Kind.Velocity:
                await StopRunAsync(h, run, ct);
                return await FailAsync(job, o.Kind == Kind.Loop ? "loop" : "velocity");
            case Kind.Approval:
                // spec §6: a research run never asks; deny it, stop the run, he is told the profile is set up wrong
                foreach (var c in o.Pending ?? [])
                    await BestEffortAsync(x => h.DenyAsync(run, c, x), ct);
                await StopRunAsync(h, run, ct);
                return await FailAsync(job, "approval");
            case Kind.Quota:
                await StopRunAsync(h, run, ct);
                return await QuotaAsync(job);
            case Kind.Denied:
                await StopRunAsync(h, run, ct);
                return await FailAsync(job, o.Code ?? "key-bad");
            case Kind.Unknown:
                return await UnknownAsync(job, h, run, o.Run!, ct);
            default:
                return await RetryAsync(await SettleAsync(job), "interrupted");
        }
    }

    // ---- watching a run ----

    private enum Kind { None, Completed, Kill, Stop, Finish, Timeout, Cap, Loop, Velocity, Approval, Quota, Denied, Interrupted, Unknown, LocalOnly }

    private sealed record Outcome(Kind Kind, string? Output = null, IReadOnlyList<HermesControl>? Pending = null, string? Code = null, HermesRun? Run = null);

    /// <summary>Final fix wave I5 (the docs: <c>unknown</c> is not terminal, and later turns in its session wait until it is
    /// acknowledged): before the new attempt (spec §8), <c>POST …/resolve-unknown</c> with the run's exact admission id and
    /// generation when the profile advertises <c>run_unknown_resolution</c> (best effort, codes only) — the attempt then stays in
    /// its session; otherwise (not advertised, no identity, refused) the new attempt starts in a NEW session id, so it and
    /// «ابحثي أعمق» are never stuck behind the lost turn.</summary>
    private async Task<Job> UnknownAsync(Job job, IHermes h, string run, HermesRun st, CancellationToken ct)
    {
        string how = "no-admission";
        if (st.AdmissionId is { Length: > 0 } admission && st.Generation is { } generation)
        {
            try
            {
                if (await Call(h.ResolvesUnknownAsync, ct))
                {
                    await Call(async c => { await h.ResolveUnknownAsync(run, admission, generation, c); return true; }, ct);
                    how = "resolved";
                }
                else how = "not-advertised";
            }
            catch (HermesException e) { how = e.Code; }
        }
        var resolved = how == "resolved";
        Log?.Invoke($"job: {job.Id} unknown {(resolved ? "resolved" : "new-session " + how)}");
        return await RetryAsync(await SettleAsync(job), "interrupted", newSession: !resolved);
    }

    /// <summary>Consumes the run's events with the caps while the watchdog checks the switch, his stop and the time every tick.
    /// A stream that ends or drops (IO error, Hermes away) is followed by the run's status: listen again while it runs, a
    /// report when completed, a new attempt when it is gone or Hermes stays away (<see cref="DownTicks"/>) — the job is always
    /// watched or settled. Returns how it ended and the job as written.</summary>
    private async Task<(Outcome, Job)> WatchAsync(Job job, IHermes h, string run, DateTimeOffset deadline, bool main, CancellationToken ct)
    {
        var loop = new LoopBreaker();
        var velocity = new Velocity();
        var steps = job.Steps;
        var away = 0;
        var unreadable = 0;   // consecutive polls of «waiting for approval» whose control could not be read
        var doing = main ? "search" : "write";   // until Hermes says more: a run searches; a finish or repair run only writes
        Doing?.Invoke(job.Id, doing);
        while (true)
        {
            if (Check(job, deadline, main) is { } early) return (early, job);
            if (main && steps >= MaxSteps) return (new(Kind.Cap), job);   // a resumed run already at 12: never a 13th
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            Outcome? fired = null;
            var dog = WatchdogAsync(job, h, run, deadline, main, o => { Interlocked.CompareExchange(ref fired, o, null); cts.Cancel(); }, cts.Token);
            Outcome? result = null;
            try
            {
                await foreach (var ev in h.EventsAsync(run, cts.Token))
                {
                    away = 0;
                    if ((result = Check(job, deadline, main)) is not null) break;
                    if (Word(ev) is { } word) Doing?.Invoke(job.Id, doing = word);
                    if (ev.Type == "tool.started")
                    {
                        // C2: a start without any argument field is not «the same call» — never fed to the breaker
                        if (ev.ArgsDigest is { } digest && loop.Add(ev.Tool ?? "", digest)) { result = new(Kind.Loop); break; }
                        if (velocity.Add(now())) { result = new(Kind.Velocity); break; }
                    }
                    else if (ev.Type == "tool.completed" && main)
                    {
                        steps++;
                        job = await MoveAsync(job, JobState.Running, j => j with { Steps = steps }, soft: true);
                        if (steps >= MaxSteps) { result = new(Kind.Cap); break; }
                    }
                    else if (ev.Type.Contains("approval", StringComparison.Ordinal) || ev.Type.Contains("control", StringComparison.Ordinal))
                        break;   // the status below holds the pending control
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
            catch (HermesQuota) { result = new(Kind.Quota); }
            catch (HermesException e) when (e.Code is "key-bad" or "missing-profile") { result = new(Kind.Denied, Code: e.Code); }
            catch (Exception e) when (e is HermesException or IOException or HttpRequestException) { }   // the stream dropped: ask the status
            finally
            {
                cts.Cancel();
                try { await dog; } catch (OperationCanceledException) { }
            }
            result ??= Volatile.Read(ref fired);
            if (result is { Kind: Kind.None }) result = null;   // the watchdog only woke the stream: the status poll below decides
            if (result is not null) return (result, job);
            ct.ThrowIfCancellationRequested();

            HermesRun st;
            try
            {
                // raced against the 1 s check: a hanging Hermes never holds the switch or his stop off
                var (answer, stop) = await RaceAsync(c => h.StatusAsync(run, c), job, deadline, main, ct);
                if (stop is not null) return (stop, job);
                st = answer!;
            }
            catch (HermesQuota) { return (new(Kind.Quota), job); }
            catch (HermesException e) when (e.Code is "key-bad" or "missing-profile") { return (new(Kind.Denied, Code: e.Code), job); }
            catch (HermesException e) when (e.Code == "down")
            {
                Doing?.Invoke(job.Id, null);   // Hermes fell: nothing is done until it answers again
                if (++away > DownTicks) return (new(Kind.Interrupted), job);   // §13: away too long — a new attempt when it is back
                await Delay(Tick, ct);
                continue;
            }
            catch (HermesException) { return (new(Kind.Interrupted), job); }   // 404 and the rest
            if (st.Pending.Count > 0) return (new(Kind.Approval, Pending: st.Pending), job);
            // bug 10: a control we cannot read can never be denied or answered; after a short grace it takes the Approval path
            // (nothing to deny, stop the run, fail «approval») instead of waiting to the deadline
            // a waiting run with no controls at all (Unreadable == 0) is left to the deadline on purpose: ticks are ~1 s and Hermes may still be posting its control
            unreadable = st.Status == "waiting_for_approval" && st.Unreadable > 0 ? unreadable + 1 : 0;
            if (unreadable >= UnreadableApprovalPolls) return (new(Kind.Approval, Pending: []), job);
            switch (st.Status)
            {
                case "completed": return (new(Kind.Completed, st.Output), job);
                case "started" or "running" or "stopping" or "waiting_for_approval" or "queued" or "pending":
                    Doing?.Invoke(job.Id, doing);   // it goes on where it was
                    await Delay(Tick, ct);
                    continue;   // listen again
                case "unknown": return (new(Kind.Unknown, Run: st), job);   // non-terminal, and it blocks its session (I5)
                default: return (new(Kind.Interrupted), job);
            }
        }
    }

    /// <summary>What an event says he does now; null: nothing new (its two tools are all a profile may have, <see cref="ToolsetInvariant"/>).</summary>
    private static string? Word(HermesEvent ev) => ev switch
    {
        { Type: "tool.started", Tool: "web_search" } => "search",
        { Type: "tool.started", Tool: "web_extract" } => "read",
        { Type: "message.delta" } => "write",
        _ => null,
    };

    /// <summary>The 1 s tick: the switch, his stop and the time, always. Every <see cref="StatusEvery"/> ticks a status call starts
    /// in the background (its own short timeout) and its answer is looked at on a later tick — the tick never waits for it.</summary>
    private async Task WatchdogAsync(Job job, IHermes h, string run, DateTimeOffset deadline, bool main, Action<Outcome> fire, CancellationToken ct)
    {
        Task<Outcome?>? poll = null;
        try
        {
            for (var n = 1; ; n++)
            {
                await Delay(Tick, ct);
                if (Check(job, deadline, main) is { } o) { fire(o); return; }
                if (poll is { IsCompleted: true })
                {
                    var answer = await poll;
                    poll = null;
                    if (answer is not null) { fire(answer); return; }
                }
                if (poll is null && n % StatusEvery == 0) poll = PollAsync(h, run, ct);
            }
        }
        catch (OperationCanceledException) { }
    }

    private static async Task<Outcome?> PollAsync(IHermes h, string run, CancellationToken ct)
    {
        try
        {
            using var t = CancellationTokenSource.CreateLinkedTokenSource(ct);
            t.CancelAfter(StatusTimeout);
            var st = await h.StatusAsync(run, t.Token);
            if (st.Pending.Count > 0) return new(Kind.Approval, Pending: st.Pending);
            // an unreadable control on a silent stream: wake the stream so the outer loop's status poll counts it (Kind.None is never an outcome)
            return st.Status == "waiting_for_approval" && st.Unreadable > 0 ? new(Kind.None) : null;
        }
        catch (HermesQuota) { return new(Kind.Quota); }
        catch (Exception) { return null; }   // the stream will tell
    }

    /// <summary>The switch, then his stop / finish (finish only means something on the main run), then «محلي فقط» (a clear yes; a
    /// file that cannot be read is the switch's case), then the time.</summary>
    private Outcome? Check(Job job, DateTimeOffset deadline, bool main)
    {
        if (Killed(job.Id)) return new(Kind.Kill);
        if (Asked(job.Id) is { } ask and not Kind.None && (main || ask != Kind.Finish)) return new(ask);
        if (Cut(job)) return new(Kind.LocalOnly);
        return now() >= deadline ? new(Kind.Timeout) : null;
    }

    private Kind? Asked(string id)
    {
        lock (_gate) return _flows.TryGetValue(id, out var f) && f.Ask != Kind.None ? f.Ask : null;
    }

    /// <summary>Spec §10: the switch is a safety control — a switch that cannot be read counts as off (fails closed). Review
    /// ruling: before a start one failed read is enough (<paramref name="strict"/>); mid-run, 2 failed reads in a row (still
    /// inside the 2 s window), so one busy moment of the settings file does not end a run for good. Counted per job: four jobs that
    /// look in the same busy moment are one miss each.</summary>
    private bool Killed(string id, bool strict = false)
    {
        var flow = FlowOf(id);
        try
        {
            var off = killed();
            if (flow is not null) Interlocked.Exchange(ref flow.Misses, 0);
            return off;
        }
        catch (Exception)
        {
            return strict || flow is null || Interlocked.Increment(ref flow.Misses) >= 2;
        }
    }

    /// <summary>Stops a run (best effort, its own short timeout: a hanging Hermes never holds the job's settling up long).</summary>
    private async Task StopRunAsync(IHermes h, string run, CancellationToken ct)
    {
        using var t = CancellationTokenSource.CreateLinkedTokenSource(ct);
        t.CancelAfter(StatusTimeout);
        try { await BestEffortAsync(c => h.StopAsync(run, c), t.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { Log?.Invoke("job: hermes stop not done (timeout)"); }
    }

    /// <summary>After a stop, the session is free once the run is no longer running (≤ 10 looks); a kill or his stop meanwhile
    /// ends the wait at once (the follow-up's gate then settles the job).</summary>
    private async Task WaitStoppedAsync(Job job, IHermes h, string run, CancellationToken ct)
    {
        for (var i = 0; i < 10; i++)
        {
            try
            {
                var (answer, stop) = await RaceAsync(c => h.StatusAsync(run, c), job, DateTimeOffset.MaxValue, main: false, ct);
                if (stop is not null || answer is not { Status: "running" or "stopping" }) return;
            }
            catch (HermesException) { return; }
            await Delay(Tick, ct);
        }
    }

    /// <summary>A Hermes call made while a run is live, raced against the 1 s check (the switch, his stop, the time): the first
    /// to come wins. A check that fires cancels the call (its late failure is observed and dropped) and is returned instead.</summary>
    private async Task<(T? Answer, Outcome? Stop)> RaceAsync<T>(Func<CancellationToken, Task<T>> f, Job job, DateTimeOffset deadline, bool main, CancellationToken ct)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var call = Call(f, cts.Token);
        try
        {
            while (true)
            {
                var tick = Delay(Tick, ct);
                if (await Task.WhenAny(call, tick) == call) return (await call, null);
                await tick;
                if (Check(job, deadline, main) is { } o)
                {
                    cts.Cancel();
                    _ = call.ContinueWith(t => _ = t.Exception, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted, TaskScheduler.Default);
                    return (default, o);
                }
            }
        }
        finally
        {
            if (call.IsCompleted) cts.Dispose();
            else _ = call.ContinueWith(_ => cts.Dispose(), CancellationToken.None, TaskContinuationOptions.None, TaskScheduler.Default);
        }
    }

    private async Task BestEffortAsync(Func<CancellationToken, Task> f, CancellationToken ct)
    {
        try { await Call(async c => { await f(c); return true; }, ct); }
        catch (HermesException e) { Log?.Invoke($"job: hermes call not done ({e.Code})"); }
        catch (Exception e) when (e is IOException or HttpRequestException) { Log?.Invoke($"job: hermes call not done ({e.GetType().Name})"); }
    }

    private async Task BestEffort(Func<IHermes, Task> f, JobBrain brain)
    {
        try { await f(hermes(brain)); }
        catch (Exception) { }   // fire and forget: Hermes may still be down
    }

    private async Task<bool> LoadBigAsync(string id, CancellationToken ct)
    {
        if (FlowOf(id) is not { } flow) return false;
        if (!flow.BigHeld)
        {
            // Two jobs on it at once cannot be (Next), but for a quota that went between the look and the choice: the second waits its turn.
            while (!await _bigOne.WaitAsync(TimeSpan.Zero, ct))
            {
                if (Asked(id) == Kind.Stop || Killed(id)) return false;
                await Delay(Tick, ct);
            }
            flow.BigHeld = true;   // a failed load may leave a half-started server: released too
            if (Asked(id) == Kind.Stop || Killed(id)) return false;   // its turn came because the one before it was stopped by the same switch
        }
        try { return await loadBigModel(ct); }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested) { return false; }
    }

    private async Task ReleaseBigAsync(string id)
    {
        if (FlowOf(id) is not { BigHeld: true } flow) return;
        flow.BigHeld = false;
        try { if (ReleaseBigModel is not null) await ReleaseBigModel(); }
        catch (Exception e) { Log?.Invoke($"job: big brain not released ({e.GetType().Name})"); }
        finally { _bigOne.Release(); }
    }

    private static async Task<T> Call<T>(Func<CancellationToken, Task<T>> f, CancellationToken ct)
    {
        using var t = CancellationTokenSource.CreateLinkedTokenSource(ct);
        t.CancelAfter(CallTimeout);
        try { return await f(t.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { throw new HermesException("down"); }
    }

    // ---- the ledger and the budget ----

    /// <summary>The attempt's held 12 closed once (only while <see cref="Job.Reserved"/> holds them): tool steps + 1 (+ the extra
    /// runs), capped at 12, added to <see cref="Job.Used"/>; online, the budget gives the rest back.</summary>
    /// <param name="seen">the steps counted in memory (a soft step write may have failed): the higher count is charged.</param>
    private Job Settled(Job j, int extraRuns, int seen = 0)
    {
        if (j.Reserved <= 0) return j;
        var steps = Math.Max(j.Steps, seen);
        if (j.Brain == JobBrain.Online)
        {
            try { budget.Settle(j.Id, steps + extraRuns); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // the budget keeps it pending itself
        }
        return j with { Steps = steps, Used = j.Used + Math.Clamp(steps + extraRuns + 1, 1, JobBudget.Reserve), Reserved = 0 };
    }

    /// <summary>An attempt that never got a run: settled, and its brain goes with it (the next one chooses again). 25/12: one it held may have
    /// started all the same, and its key would bring that run back: the next one has its own (not one of the 3 tries).</summary>
    private Job Released(Job j) => Settled(j, 0) with { Brain = null, Attempt = j.Attempt + (j.Reserved > 0 ? 1 : 0), QuotaRetries = j.QuotaRetries + (j.Reserved > 0 ? 1 : 0) };

    private async Task<Job> SettleAsync(Job job) => job.Reserved > 0 ? await MoveAsync(job, JobState.Running, j => Settled(j, 0, job.Steps)) : job;

    private Task<Job> FailAsync(Job job, string code) => ParkAsync(job, JobState.Failed, code);

    /// <summary>Ends the attempt in <paramref name="to"/> with a code (an attempt it held is settled).</summary>
    private Task<Job> ParkAsync(Job job, JobState to, string? code) => MoveAsync(job, to, j => Settled(j, 0, job.Steps) with { Error = code });

    /// <summary>A new attempt with a new key (spec §8). A spent quota moving on (<paramref name="quota"/>) is not one of the 3
    /// tries; a 4th real try is never made: the job fails. <paramref name="newSession"/> (I5): the attempt gets its own Hermes
    /// session (<c>sahar-&lt;job&gt;-&lt;attempt&gt;</c>), its follow-ups too.</summary>
    private Task<Job> RetryAsync(Job job, string code, bool quota = false, bool newSession = false)
    {
        if (!quota && job.Attempt - job.QuotaRetries + 1 > MaxAttempts) return MoveAsync(job, JobState.Failed, j => j with { Error = code, FinishRunId = null });
        return MoveAsync(job, JobState.Queued, j => Again(j, code, quota, newSession));
    }

    private static Job Again(Job j, string code, bool quota, bool newSession = false) => j with
    {
        Attempt = j.Attempt + 1, QuotaRetries = j.QuotaRetries + (quota ? 1 : 0),
        RunId = null, FinishRunId = null, Started = null, Steps = 0, Reserved = 0, Brain = null, Error = code,
        SessionId = newSession ? $"sahar-{j.Id}-{j.Attempt + 1}" : j.SessionId,
    };

    /// <summary>A 429. Alone, today's quota is spent (spec §7). While another online attempt runs, or one ended less than a minute ago (the
    /// provider counts by the minute, whoever asked), it says only that they asked too fast together: the day is not marked, and this job waits <see cref="CrowdWait"/> and runs alone from then on; a 429
    /// then is the day's.</summary>
    private async Task<Job> QuotaAsync(Job job)
    {
        bool crowded;
        lock (_gate)
            crowded = _flows.Any(f => f.Key != job.Id && f.Value.Online) || _onlineEnded is { } last && last.Id != job.Id && now() - last.At < CrowdWait;
        if (!crowded)
        {
            budget.MarkQuotaHit();
            return await RetryAsync(await SettleAsync(job), "quota", quota: true);
        }
        return await MoveAsync(await SettleAsync(job), JobState.Queued, j => Again(j, Crowded, quota: true) with { Alone = true, NotBefore = now() + CrowdWait });
    }

    /// <summary>Writes a move (a few tries while the box is busy, waiting without holding a thread). A box that stays locked
    /// ends the flow (<see cref="Halt"/>) with the job as last written — the next resume carries on; a <paramref name="soft"/>
    /// write (a step count) instead goes on with the change kept in memory. A job moved elsewhere meanwhile ends the flow too.</summary>
    private async Task<Job> MoveAsync(Job job, JobState to, Func<Job, Job>? change = null, bool soft = false)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                var next = ledger.Move(job.Id, to, change);
                if (next.State != job.State || next.Error != job.Error)
                    Log?.Invoke($"job: {next.Id} {JobInfo.StateName(next.State)}{(next.Error is { } e ? " " + e : "")} attempt={next.Attempt} steps={next.Steps}");
                Notify(next);
                return next;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (attempt >= 3)
                {
                    Log?.Invoke($"job: {job.Id} not written ({e.GetType().Name})");
                    if (soft) return change?.Invoke(job) ?? job;
                    throw new Halt(job);
                }
                try { await Delay(Tick, CancellationToken.None); } catch (Exception) { }
            }
            catch (InvalidOperationException)
            {
                // moved from outside meanwhile (or gone): what the ledger holds wins
                Job? held = null;
                try { held = ledger.Get(job.Id); } catch (Exception x) when (x is IOException or UnauthorizedAccessException) { }
                throw new Halt(held ?? job);
            }
        }
    }

    private void Notify(Job j)
    {
        try { changed(j); }
        catch (Exception e) { Log?.Invoke($"job: {j.Id} changed handler failed ({e.GetType().Name})"); }
    }

    private sealed class Halt(Job job) : Exception("halt") { public Job Job { get; } = job; }
}
