using Sahar.Core.Jobs.Hermes;

namespace Sahar.Core.Jobs;

/// <summary>
/// 0.27 the job loop (spec §5–§10, §7.1; lessons 14-45, 15-12, 15-13, 15-14, 15-16, 14-38): hands his research question to an
/// isolated Hermes profile through its Runs API, watches the run with the caps, and settles the job with verified options.
/// One job at a time. Every transition is written to the <see cref="JobLedger"/> before the next step (Running → Running records
/// the run id and each tool step), so <see cref="ResumeAsync"/> picks a job up where it was after a restart.
/// <list type="bullet">
/// <item>Before a run: the brain is chosen in code (<see cref="BrainChooser"/>), then the fixed check on that profile — Hermes up,
/// the Runs API there, the tools ⊆ {web_search, web_extract} (<see cref="ToolsetInvariant"/>). Hermes down keeps the job
/// <c>Queued</c> (error <c>down</c>; nothing retries by itself: the caller resumes on a signal).</item>
/// <item>During a run: 5 identical starts (<see cref="LoopBreaker"/>) or more than 8 starts a minute (<see cref="Velocity"/>) stop it;
/// any pending approval is denied and the job fails; the kill switch is polled on every event and every second; the time limit
/// (online ≤ 20 min, local 40) stops it and asks one «write what you have» run in the same session.</item>
/// <item>After: the report is parsed (one repair run on a bad one, then <c>Failed</c> with the raw text kept), each quote is checked
/// against the page fetched here (<see cref="QuoteCheck"/>), and the job is <c>Ready</c>. The budget reserves 12 per online attempt
/// and is settled once at the attempt's end (tool steps + 1, plus one per extra run, capped at 12).</item>
/// <item>A 429 marks the day's quota and the next attempt goes local when the big brain can run, else <c>PausedQuota</c>. A run that
/// failed, was cancelled, interrupted, unknown or 404 is a new attempt with a new key; after 3 attempts the job fails.</item>
/// </list>
/// The ledger and the budget may be locked or unwritable: the loop retries a write a few times, then leaves the job in its last
/// written state for the next resume, and never throws for it. Logs (<see cref="Log"/>) carry the job id, states, counts and
/// error codes only — never the question, a URL, a quote or Hermes' text.
/// </summary>
public sealed class JobRunner(JobLedger ledger, JobBudget budget, Func<JobBrain, IHermes> hermes,
    Func<string, CancellationToken, Task<string?>> fetch, Func<bool> killed, Func<bool> bigModelReady,
    Func<CancellationToken, Task<bool>> loadBigModel, Action<Job> changed, Func<DateTimeOffset> now)
{
    public const string Type = "research";
    public const int MaxAttempts = 3;
    public const int DefaultMinutes = 10;
    public const int OnlineMaxMinutes = 20;
    public const int LocalMinutes = 40;
    /// <summary>How often the watchdog looks at the kill switch, the time limit and his stop (the switch acts within 2 s).</summary>
    public static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);
    /// <summary>A running run's status is asked every this many ticks (pending approvals), not more often.</summary>
    public const int StatusEvery = 15;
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

    private readonly SemaphoreSlim _one = new(1, 1);
    private readonly object _gate = new();
    private string? _active;
    private bool _bigHeld;   // loadBigModel answered true in this flow and it was not released yet
    private (string Id, Kind Ask)? _ask;

    /// <summary>A job is being worked on right now.</summary>
    public bool Busy => Volatile.Read(ref _active) is not null;

    /// <summary>Queues a research job (minutes: default 10, at most 20) and returns its id. The caller runs it
    /// (<see cref="RunAsync"/> / <see cref="ResumeAsync"/>); a short quota ends it <c>PausedQuota</c>, which the caller tells him.
    /// A ledger that cannot write throws (<see cref="IOException"/>).</summary>
    public string Start(string goal, int minutes) =>
        ledger.Add(Type, goal, minutes <= 0 ? DefaultMinutes : Math.Min(minutes, OnlineMaxMinutes)).Id;

    /// <summary>The whole flow for one job (spec §5–§9), from whatever state it is in; returns it as it was left.</summary>
    public async Task<Job> RunAsync(string jobId, CancellationToken ct)
    {
        await _one.WaitAsync(ct);
        try { return await RunCoreAsync(jobId, ct); }
        finally { _one.Release(); }
    }

    /// <summary>Spec §8 at her start (and when the network or Hermes is back): every <c>Running</c>/<c>Verifying</c> job is
    /// asked about and carried on, then the queued jobs run one by one. Stops at the first job left waiting (Hermes down,
    /// the switch off).</summary>
    public async Task ResumeAsync(CancellationToken ct)
    {
        try
        {
            var all = ledger.All();
            foreach (var j in all.Where(j => j.State is JobState.Running or JobState.Verifying))
                if (Waiting(await RunAsync(j.Id, ct))) return;
            for (var n = 0; n < all.Count; n++)
            {
                var next = ledger.All().FirstOrDefault(j => j.State == JobState.Queued);
                if (next is null || Waiting(await RunAsync(next.Id, ct))) return;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException)
        {
            Log?.Invoke($"job: resume waits ({e.GetType().Name})");   // the ledger is busy or locked: the next signal tries again
        }
    }

    private static bool Waiting(Job j) => j.State is JobState.Queued or JobState.Running;

    /// <summary>«وقّف»: the running job stops (its run is stopped first); a queued or paused one is stopped at once.</summary>
    public void Stop(string id)
    {
        lock (_gate)
            if (_active == id) { _ask = (id, Kind.Stop); return; }
        try
        {
            var j = ledger.Get(id);
            if (j is null) return;
            if (j.State is JobState.Queued or JobState.PausedQuota) Notify(ledger.Move(id, JobState.Stopped, x => x with { Error = null }));
            else if (j.State == JobState.Running)
            {
                // left running while Hermes was down: stop it there when it answers, settle what it may have used
                if (j.RunId is { } run) _ = BestEffort(h => h.StopAsync(run, CancellationToken.None), j.Brain ?? JobBrain.Online);
                Notify(ledger.Move(id, JobState.Stopped, x => Settled(x, 0) with { Error = null }));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidOperationException) { Log?.Invoke($"job: {id} stop not written ({e.GetType().Name})"); }
    }

    /// <summary>«اكتب يلي عندك»: the running job's run is stopped and one run in the same session writes the report from what it found.</summary>
    public void Finish(string id)
    {
        lock (_gate)
            if (_active == id) _ask = (id, Kind.Finish);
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
        var job = ledger.Get(jobId) ?? throw new InvalidOperationException("job-unknown");   // a busy box throws (IOException): the caller retries later
        lock (_gate) { _active = jobId; if (_ask?.Id != jobId) _ask = null; }
        try
        {
            for (var guard = 0; guard < 4 * MaxAttempts; guard++)
            {
                switch (job.State)
                {
                    case JobState.Queued:
                        if (Asked(jobId) == Kind.Stop) return Move(job, JobState.Stopped, j => j with { Error = null });
                        if (Killed()) return job;   // the switch is off: nothing new starts
                        job = Move(job, JobState.Running, j => j with { Error = null });
                        break;
                    case JobState.Running:
                        job = await AttemptAsync(job, ct);
                        if (job.State == JobState.Running || job.State == JobState.Queued && job.Error is "down" or "killed") return job;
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
            await ReleaseBigAsync();
            Kind? left = null;
            lock (_gate)
            {
                _active = null;
                if (_ask?.Id == jobId) { left = _ask.Value.Ask; _ask = null; }
            }
            if (left == Kind.Stop) Stop(jobId);   // asked while no run was being watched (the check, Hermes down): stopped now
        }
    }

    /// <summary>One attempt of a <c>Running</c> job: a fresh start, or the run it already has.</summary>
    private async Task<Job> AttemptAsync(Job job, CancellationToken ct)
    {
        if (job.RunId is { } existing) return await ContinueAsync(job, existing, ct);

        if (Killed()) return Move(job, JobState.Queued, j => j with { Error = "killed" });
        var brain = job.Reserved > 0 && job.Brain is { } held ? held   // an attempt it already holds (Hermes went down before the run id came)
            : BrainChooser.Choose(budget.Left, budget.QuotaHitToday, bigModelReady(), ramGuardOk: true);
        if (brain is not { } b) return Park(job, JobState.PausedQuota, "quota");
        var h = hermes(b);

        // the fixed check (spec §6), by code the agent cannot edit (lesson 15-08)
        try
        {
            // down keeps the job queued (any attempt it holds stays held: the same key on resume)
            if (await Call(h.HealthAsync, ct) is not "ok" and var health)
                return health == "down" ? Move(job, JobState.Queued, j => j with { Error = "down" }) : Fail(job, health);
            if (!await Call(h.RunsSupportedAsync, ct)) return Fail(job, "no-runs");
            if (ToolsetInvariant.Problem(await Call(h.ToolsAsync, ct)) is { } problem) return Fail(job, "tools-" + problem);
        }
        catch (HermesQuota) { budget.MarkQuotaHit(); return Retry(Settle(job), "quota"); }
        catch (HermesException e) when (e.Code == "down") { return Move(job, JobState.Queued, j => j with { Error = "down" }); }
        catch (HermesException e) { return Fail(job, e.Code); }

        // the 0.18 guard passed (chooser) but the load failed: «بكرا» like §7 case 3, with its own code so she can say why
        if (b == JobBrain.Local && !await LoadBigAsync(ct)) return Park(job, JobState.PausedQuota, "local-failed");
        if (b == JobBrain.Online && !budget.TryReserve(job.Id)) return Park(job, JobState.PausedQuota, "quota");
        // Reserved marks the attempt's 12 as held (online: in the budget; local: counted only, spec §7.1) until settled once
        job = Move(job, JobState.Running, j => j with
        {
            Brain = b, Reserved = JobBudget.Reserve, Steps = 0, Error = null,
            SessionId = j.SessionId ?? "sahar-" + j.Id,
        });

        string run;
        try { run = await Call(c => h.StartAsync(job.Goal, ResearchReport.Instructions, job.SessionId, job.IdempotencyKey, c), ct); }
        catch (HermesQuota) { budget.MarkQuotaHit(); return Retry(Settle(job), "quota"); }
        catch (HermesException e) when (e.Code == "down") { return job; }   // maybe started: the same key finds it on resume
        catch (HermesException e) when (e.Code is "key-bad" or "missing-profile") { return Fail(job, e.Code); }
        catch (HermesException) { return Retry(Settle(job), "interrupted"); }
        job = Move(job, JobState.Running, j => j with { RunId = run, Started = now() });

        if (Killed()) { await StopRunAsync(h, run, ct); return Move(job, JobState.Stopped, j => Settled(j, 0) with { Error = "killed" }); }
        return await WatchMainAsync(job, h, run, ct);
    }

    /// <summary>Spec §8: a run it already had (a restart, or Hermes was down for a while).</summary>
    private async Task<Job> ContinueAsync(Job job, string run, CancellationToken ct)
    {
        var h = hermes(job.Brain ?? JobBrain.Online);
        if (Killed()) { await StopRunAsync(h, run, ct); return Move(job, JobState.Stopped, j => Settled(j, 0) with { Error = "killed" }); }
        if (job.Brain == JobBrain.Local) await LoadBigAsync(ct);
        HermesRun st;
        try { st = await Call(c => h.StatusAsync(run, c), ct); }
        catch (HermesQuota) { budget.MarkQuotaHit(); return Retry(Settle(job), "quota"); }
        catch (HermesException e) when (e.Code == "down") { return job; }
        catch (HermesException e) when (e.Code is "key-bad" or "missing-profile") { return Fail(job, e.Code); }
        catch (HermesException) { return Retry(Settle(job), "interrupted"); }   // 404 and the rest: a new attempt
        if (st.Pending.Count > 0) return await EndAsync(job, h, run, new Outcome(Kind.Approval, Pending: st.Pending), ct);
        return st.Status switch
        {
            "completed" => await ReportAsync(job, h, st.Output, 0, ct),
            "running" or "stopping" or "queued" or "pending" => await WatchMainAsync(job, h, run, ct),
            _ => Retry(Settle(job), "interrupted"),
        };
    }

    private async Task<Job> WatchMainAsync(Job job, IHermes h, string run, CancellationToken ct)
    {
        var limit = TimeSpan.FromMinutes(job.Brain == JobBrain.Local ? LocalMinutes : Math.Clamp(job.Minutes, 1, OnlineMaxMinutes));
        var (o, watched) = await WatchAsync(job, h, run, (job.Started ?? now()) + limit, main: true, ct);
        job = watched;
        if (o.Kind == Kind.Completed) return await ReportAsync(job, h, o.Output, 0, ct);
        if (o.Kind is not (Kind.Finish or Kind.Timeout)) return await EndAsync(job, h, run, o, ct);

        // «اكتب يلي عندك» (spec §7.2) and the time limit: stop it, then one run in the same session without tools
        lock (_gate)
            if (_ask is { Ask: Kind.Finish } a && a.Id == job.Id) _ask = null;   // used: a second press does not cut the finish run
        await StopRunAsync(h, run, ct);
        await WaitStoppedAsync(h, run, ct);
        var (f, output, ok) = await FollowUpAsync(job, h, ResearchReport.FinishPrompt, "finish", ct);
        return ok ? await ReportAsync(f, h, output, 1, ct) : f;
    }

    /// <summary>Parses the report; on a bad one asks one repair run in the same session; then settles and verifies.</summary>
    private async Task<Job> ReportAsync(Job job, IHermes h, string? output, int extraRuns, CancellationToken ct)
    {
        var report = ResearchReport.Parse(output ?? "");
        if (report is null)
        {
            var (r, repaired, ok) = await FollowUpAsync(job, h, ResearchReport.RepairPrompt, "repair", ct);
            if (!ok) return r;
            job = r;
            extraRuns++;
            report = ResearchReport.Parse(repaired ?? "");
            if (report is null)
            {
                var raw = !string.IsNullOrWhiteSpace(repaired) ? repaired : output;
                if (raw is { Length: > RawMax }) raw = raw[..RawMax];
                return Move(job, JobState.Failed, j => Settled(j, extraRuns) with { Error = "bad-report", Raw = raw });
            }
        }
        job = Move(job, JobState.Verifying, j => Settled(j, extraRuns) with { Report = report, Raw = null });
        await ReleaseBigAsync();   // the run is settled: checking pages needs no brain
        return await VerifyAsync(job, ct);
    }

    /// <summary>Spec §9: each cited page fetched here, each quote looked for on it; the result is shown, never edits the report.</summary>
    private async Task<Job> VerifyAsync(Job job, CancellationToken ct)
    {
        if (job.Report is not { } report) return Move(job, JobState.Failed, j => j with { Error = "bad-report" });
        var pages = new Dictionary<string, string?>(StringComparer.Ordinal);
        var checks = new List<IReadOnlyList<SourceCheck>>(report.Options.Count);
        foreach (var option in report.Options)
        {
            var list = new List<SourceCheck>(option.Sources.Count);
            foreach (var s in option.Sources)
            {
                if (!pages.TryGetValue(s.Url, out var text)) pages[s.Url] = text = await PageAsync(s.Url, ct);
                list.Add(QuoteCheck.Check(s.Quote, text));
            }
            checks.Add(list);
        }
        var verified = QuoteCheck.Verify(report, checks);
        Log?.Invoke($"job: {job.Id} verified {verified.Options.Count(o => o.Confirmed)}/{verified.Options.Count}");
        return Move(job, JobState.Ready, j => j with { Verified = verified });
    }

    private async Task<string?> PageAsync(string url, CancellationToken ct)
    {
        try { return await fetch(url, ct); }
        catch (Exception) when (!ct.IsCancellationRequested) { return null; }   // unreachable, never not-found
    }

    /// <summary>The finish or repair run: same session, its own key, a short limit. Ok: the job is still <c>Running</c> and
    /// the output is the run's; else the job was already moved (stopped, failed, a new attempt) or left for resume (Hermes down).</summary>
    private async Task<(Job Job, string? Output, bool Ok)> FollowUpAsync(Job job, IHermes h, string prompt, string tag, CancellationToken ct)
    {
        string run;
        try { run = await Call(c => h.StartAsync(prompt, ResearchReport.Instructions, job.SessionId, job.IdempotencyKey + "-" + tag, c), ct); }
        catch (HermesQuota) { budget.MarkQuotaHit(); return (Retry(Settle(job), "quota"), null, false); }
        catch (HermesException e) when (e.Code == "down") { return (job, null, false); }
        catch (HermesException e) when (e.Code is "key-bad" or "missing-profile") { return (Fail(job, e.Code), null, false); }
        catch (HermesException) { return (Retry(Settle(job), "interrupted"), null, false); }
        if (Killed()) { await StopRunAsync(h, run, ct); return (Move(job, JobState.Stopped, j => Settled(j, 1) with { Error = "killed" }), null, false); }
        var (o, watched) = await WatchAsync(job, h, run, now() + FollowUpLimit, main: false, ct);
        if (o.Kind == Kind.Completed) return (watched, o.Output, true);
        if (o.Kind is Kind.Finish or Kind.Timeout)
        {
            await StopRunAsync(h, run, ct);
            return (Move(watched, JobState.Failed, j => Settled(j, 1) with { Error = "timeout" }), null, false);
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
                return Move(job, JobState.Stopped, j => Settled(j, 0) with { Error = "killed" });
            case Kind.Stop:
                await StopRunAsync(h, run, ct);
                return Move(job, JobState.Stopped, j => Settled(j, 0) with { Error = null });
            case Kind.Loop or Kind.Velocity:
                await StopRunAsync(h, run, ct);
                return Fail(job, o.Kind == Kind.Loop ? "loop" : "velocity");
            case Kind.Approval:
                // spec §6: a research run never asks; deny it, stop the run, he is told the profile is set up wrong
                foreach (var c in o.Pending ?? [])
                    await BestEffortAsync(x => h.DenyAsync(run, c, x), ct);
                await StopRunAsync(h, run, ct);
                return Fail(job, "approval");
            case Kind.Quota:
                budget.MarkQuotaHit();
                await StopRunAsync(h, run, ct);
                return Retry(Settle(job), "quota");
            case Kind.Down:
                return job;   // left Running: resumed when Hermes answers again (§13)
            case Kind.Denied:
                return Fail(job, o.Code ?? "key-bad");
            default:
                return Retry(Settle(job), "interrupted");
        }
    }

    // ---- watching a run ----

    private enum Kind { None, Completed, Kill, Stop, Finish, Timeout, Loop, Velocity, Approval, Quota, Down, Denied, Interrupted }

    private sealed record Outcome(Kind Kind, string? Output = null, IReadOnlyList<HermesControl>? Pending = null, string? Code = null);

    /// <summary>Consumes the run's events with the caps; the watchdog checks the switch, his stop and the time every tick
    /// (and asks for pending approvals now and then) even while no event comes. Returns how it ended and the job as written.</summary>
    private async Task<(Outcome, Job)> WatchAsync(Job job, IHermes h, string run, DateTimeOffset deadline, bool main, CancellationToken ct)
    {
        var loop = new LoopBreaker();
        var velocity = new Velocity();
        for (var listen = 0; ; listen++)
        {
            if (Check(job.Id, deadline, main) is { } early) return (early, job);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            Outcome? fired = null;
            var dog = WatchdogAsync(job.Id, h, run, deadline, main, o => { Interlocked.CompareExchange(ref fired, o, null); cts.Cancel(); }, cts.Token);
            Outcome? result = null;
            try
            {
                await foreach (var ev in h.EventsAsync(run, cts.Token))
                {
                    if ((result = Check(job.Id, deadline, main)) is not null) break;
                    if (ev.Type == "tool.started")
                    {
                        if (loop.Add(ev.Tool ?? "", ev.ArgsDigest ?? "")) { result = new(Kind.Loop); break; }
                        if (velocity.Add(now())) { result = new(Kind.Velocity); break; }
                    }
                    else if (ev.Type == "tool.completed" && main)
                        job = Move(job, JobState.Running, j => j with { Steps = j.Steps + 1 });
                    else if (ev.Type.Contains("approval", StringComparison.Ordinal) || ev.Type.Contains("control", StringComparison.Ordinal))
                        break;   // the status below holds the pending control
                }
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
            catch (HermesException e) { result = FromError(e); }
            finally
            {
                cts.Cancel();
                try { await dog; } catch (OperationCanceledException) { }
            }
            result ??= Volatile.Read(ref fired);
            if (result is not null) return (result, job);
            ct.ThrowIfCancellationRequested();

            HermesRun st;
            try { st = await Call(c => h.StatusAsync(run, c), ct); }
            catch (HermesException e) { return (FromError(e), job); }
            if (st.Pending.Count > 0) return (new(Kind.Approval, Pending: st.Pending), job);
            switch (st.Status)
            {
                case "completed": return (new(Kind.Completed, st.Output), job);
                case "running" or "stopping" or "queued" or "pending": await Delay(Tick, ct); continue;   // the stream dropped: listen again
                default: return (new(Kind.Interrupted), job);
            }
        }
    }

    private async Task WatchdogAsync(string id, IHermes h, string run, DateTimeOffset deadline, bool main, Action<Outcome> fire, CancellationToken ct)
    {
        try
        {
            for (var n = 1; ; n++)
            {
                await Delay(Tick, ct);
                if (Check(id, deadline, main) is { } o) { fire(o); return; }
                if (n % StatusEvery != 0) continue;
                try
                {
                    var st = await Call(c => h.StatusAsync(run, c), ct);
                    if (st.Pending.Count > 0) { fire(new(Kind.Approval, Pending: st.Pending)); return; }
                }
                catch (HermesQuota) { fire(new(Kind.Quota)); return; }
                catch (HermesException) { }   // the stream will tell
            }
        }
        catch (OperationCanceledException) { }
    }

    /// <summary>The switch, then his stop / finish (finish only means something on the main run), then the time.</summary>
    private Outcome? Check(string id, DateTimeOffset deadline, bool main)
    {
        if (Killed()) return new(Kind.Kill);
        if (Asked(id) is { } ask and not Kind.None && (main || ask != Kind.Finish)) return new(ask);
        return now() >= deadline ? new(Kind.Timeout) : null;
    }

    private static Outcome FromError(HermesException e) => e switch
    {
        HermesQuota => new(Kind.Quota),
        _ when e.Code == "down" => new(Kind.Down),
        _ when e.Code is "key-bad" or "missing-profile" => new(Kind.Denied, Code: e.Code),
        _ => new(Kind.Interrupted),   // not-found (404) and the rest
    };

    private Kind? Asked(string id)
    {
        lock (_gate) return _ask is { } a && a.Id == id ? a.Ask : null;
    }

    /// <summary>Spec §10: the switch is a safety control — a switch that cannot be read counts as off (fails closed).</summary>
    private bool Killed()
    {
        try { return killed(); }
        catch (Exception) { return true; }
    }

    private async Task StopRunAsync(IHermes h, string run, CancellationToken ct) => await BestEffortAsync(c => h.StopAsync(run, c), ct);

    /// <summary>After a stop, the session is free once the run is no longer running (≤ 10 looks).</summary>
    private async Task WaitStoppedAsync(IHermes h, string run, CancellationToken ct)
    {
        for (var i = 0; i < 10; i++)
        {
            try
            {
                if (await Call(c => h.StatusAsync(run, c), ct) is not { Status: "running" or "stopping" }) return;
            }
            catch (HermesException) { return; }
            await Delay(Tick, ct);
        }
    }

    private async Task BestEffortAsync(Func<CancellationToken, Task> f, CancellationToken ct)
    {
        try { await Call(async c => { await f(c); return true; }, ct); }
        catch (HermesException e) { Log?.Invoke($"job: hermes call not done ({e.Code})"); }
    }

    private async Task BestEffort(Func<IHermes, Task> f, JobBrain brain)
    {
        try { await f(hermes(brain)); }
        catch (Exception) { }   // fire and forget: Hermes may still be down
    }

    private async Task<bool> LoadBigAsync(CancellationToken ct)
    {
        _bigHeld = true;   // a failed load may leave a half-started server: released too
        try { return await loadBigModel(ct); }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested) { return false; }
    }

    private async Task ReleaseBigAsync()
    {
        if (!_bigHeld) return;
        _bigHeld = false;
        if (ReleaseBigModel is null) return;
        try { await ReleaseBigModel(); }
        catch (Exception e) { Log?.Invoke($"job: big brain not released ({e.GetType().Name})"); }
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
    private Job Settled(Job j, int extraRuns)
    {
        if (j.Reserved <= 0) return j;
        if (j.Brain == JobBrain.Online)
        {
            try { budget.Settle(j.Id, j.Steps + extraRuns); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }   // the budget keeps it pending itself
        }
        return j with { Used = j.Used + Math.Clamp(j.Steps + extraRuns + 1, 1, JobBudget.Reserve), Reserved = 0 };
    }

    private Job Settle(Job job) => job.Reserved > 0 ? Move(job, JobState.Running, j => Settled(j, 0)) : job;

    private Job Fail(Job job, string code) => Park(job, JobState.Failed, code);

    /// <summary>Ends the attempt in <paramref name="to"/> with a code (an attempt it held is settled).</summary>
    private Job Park(Job job, JobState to, string code) => Move(job, to, j => Settled(j, 0) with { Error = code });

    /// <summary>A new attempt with a new key (spec §8); the 4th is never made: the job fails.</summary>
    private Job Retry(Job job, string code)
    {
        if (job.Attempt + 1 > MaxAttempts) return Move(job, JobState.Failed, j => j with { Error = code });
        return Move(job, JobState.Queued, j => j with
        {
            Attempt = j.Attempt + 1, RunId = null, Started = null, Steps = 0, Reserved = 0, Brain = null, Error = code,
        });
    }

    /// <summary>Writes a move (a few tries while the box is busy); a box that stays locked, or a job moved elsewhere
    /// meanwhile, ends the flow (<see cref="Halt"/>) with the job as last written — the next resume carries on.</summary>
    private Job Move(Job job, JobState to, Func<Job, Job>? change = null)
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
                    throw new Halt(job);
                }
                try { Delay(Tick, CancellationToken.None).GetAwaiter().GetResult(); } catch (Exception) { }
            }
            catch (InvalidOperationException)
            {
                // stopped from the page meanwhile (or gone): what the ledger holds wins
                throw new Halt(Read(() => ledger.Get(job.Id)) ?? job);
            }
        }
    }

    private void Notify(Job j)
    {
        try { changed(j); }
        catch (Exception e) { Log?.Invoke($"job: {j.Id} changed handler failed ({e.GetType().Name})"); }
    }

    private T? Read<T>(Func<T?> read) where T : class
    {
        try { return read(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log?.Invoke($"job: ledger busy ({e.GetType().Name})"); return null; }
    }

    private sealed class Halt(Job job) : Exception("halt") { public Job Job { get; } = job; }
}
