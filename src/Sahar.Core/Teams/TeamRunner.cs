using System.Globalization;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Runtime;

namespace Sahar.Core.Teams;

/// <summary>What <see cref="TeamRunner.Start"/> / <see cref="TeamRunner.Exam"/> did: the run (null when nothing started), a code
/// (<c>ok</c> | <c>local-only</c> | <c>local-busy</c> | <see cref="TeamRunner.ExamLocalOnly"/> | <c>hermes-off</c> | <c>not-set-up</c> | <c>running</c> | <c>dept</c> | <c>book</c>) and how long it may take.</summary>
public sealed record TeamStart(string? RunId, string Code, int Minutes);

/// <summary>To the engine: <c>ready</c> (Text = the summary, Data = the file name) | <c>failed</c> (Code; Text = the summary when
/// only the file could not be written, <c>file</c>) | <c>stopped</c> |
/// <c>exam-done</c> (Data = the score, Text = the failed codes) | <c>exam</c> (Code).</summary>
public sealed record TeamEvent(string Op, string RunId, string? Text = null, string? Data = null, string? Code = null);

/// <summary>
/// 2د spec §4.3–§4.4: one department request end to end. The leader splits his question (<see cref="TeamPlan"/>, within
/// <see cref="SplitLimit"/>), each ask becomes a hidden <c>team</c> job on Hermes, and once every part settled the leader writes the
/// report from checked material only (<see cref="TeamCompose"/>, within <see cref="ComposeLimit"/>; the engine-built report
/// otherwise), one HTML file. Every step is written to the <see cref="TeamBook"/> first, so <see cref="ResumeAsync"/> carries on
/// after a restart. The ten-question exam is a chain of ordinary runs with <see cref="TeamRun.Exam"/> set: graded by
/// <see cref="TeamExam.Grade"/>, never a card. Logs (<see cref="Log"/>) carry codes and numbers only — never his question, a
/// title, a file name or a staff name.
/// </summary>
public sealed class TeamRunner(TeamBook book, Func<string, int, bool, string?> startJob, Action<string> stopJob, Func<string, Job?> job,
    Func<CancellationToken, Task<ILlm?>> leader, Func<TeamRun, TeamReport, string?> writeReport, Action<TeamEvent> told, Func<DateTimeOffset> now)
{
    public static readonly TimeSpan SplitLimit = TimeSpan.FromMinutes(2), ComposeLimit = TimeSpan.FromMinutes(5);
    public const int WhyMax = 300;

    /// <summary>Null = the department works now; else why not: <c>local-only</c> | <c>local-busy</c> (only under «محلي فقط») |
    /// <c>hermes-off</c> | <c>not-set-up</c>. The argument: his leave for the online brain (25/12, <see cref="TeamRun.OnlineOk"/>).</summary>
    public Func<bool, string?> NotWorking { get; init; } = _ => null;
    /// <summary>«محلي فقط» now. His own request is its leave (owner 24/12/2026); the exam is not one: it never runs there.</summary>
    public Func<bool> LocalOnly { get; init; } = () => false;
    public const string ExamLocalOnly = "exam-local-only";
    private string? ExamNotWorking() => LocalOnly() ? ExamLocalOnly : NotWorking(false);
    /// <summary>«مين أول بالبحث»: her big local brain first (each part may take <see cref="JobRunner.LocalMinutes"/>).</summary>
    public Func<bool> LocalFirst { get; init; } = () => false;
    /// <summary>A log line: codes and numbers only.</summary>
    public Action<string>? Log { get; init; }
    /// <summary>A run opened (true) or ended (false): <see cref="JobsPending.Seen(string, bool)"/>, so she resumes it at boot.</summary>
    public Action<string, bool>? Pending { get; init; }
    /// <summary>«المقر», the live island: a run moved, or the leader began or ended his own work on one.</summary>
    public Action? Moved { get; init; }
    /// <summary>«المقر»: what the leader really does on this run this moment: <c>plan</c> | <c>write</c>; null: nothing.</summary>
    public string? Leading(string runId) { lock (_gate) return _busy.GetValueOrDefault(runId); }
    /// <summary>The leader's time limits; tests replace it.</summary>
    public Func<TimeSpan, CancellationToken, Task> Delay { get; init; } = Task.Delay;

    private readonly object _gate = new();
    private readonly Dictionary<string, string> _busy = new(StringComparer.Ordinal);   // runs being planned or composed in this process, and which
    // ponytail: never pruned (a dozen ids a run, one process lifetime); prune on run end if the Mind ever stays up for weeks
    private readonly Dictionary<string, IReadOnlyList<string>> _parts = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CancellationTokenSource> _asking = new(StringComparer.Ordinal);   // F2: the leader's call now, per run
    // 1ج: runs whose end the book could not take, already told: the book gets the same end once it writes again
    private readonly Dictionary<string, (TeamReport? Report, string? File, string Code)> _unsaved = new(StringComparer.Ordinal);

    /// <summary>How many parts today's quota lets run at once (1 to <see cref="JobRunner.Together"/>).</summary>
    public Func<int> AtOnce { get; init; } = () => JobRunner.Together;

    /// <summary>How long it mostly takes at most: online the parts run side by side (25/12), as many as the quota holds, then the leader's two
    /// turns; on her own brain one after another.</summary>
    private int Minutes(bool onlineOk = false) => LocalFirst() && !onlineOk ? TeamPlan.MaxAsks * JobRunner.LocalMinutes
        : (TeamPlan.MaxAsks + AtOnce() - 1) / AtOnce() * JobRunner.DefaultMinutes + (int)(SplitLimit + ComposeLimit).TotalMinutes;

    /// <summary>A new run for his question (<see cref="PlanAsync"/> splits it). Nothing is written when the department is not working.</summary>
    /// <param name="onlineOk">25/12: he was asked under «محلي فقط» and said yes: this request's parts may go to the online brain.</param>
    public TeamStart Start(string dept, string question, bool onlineOk = false)
    {
        if (NotWorking(onlineOk) is { } why) { Log?.Invoke($"team: not working {why}"); return new(null, why, 0); }
        if (dept != StaffRegistry.Research) return new(null, "dept", 0);   // 2هـ-1 spec §4.5: the security department takes no asks
        var run = NewRun(dept, question, null) with { OnlineOk = onlineOk };
        if (!book.Change(f => f with { Runs = [.. f.Runs, run] })) { Log?.Invoke("team: book failed"); return new(null, "book", 0); }
        Opened(run);
        return new(run.Id, "ok", Minutes(onlineOk));
    }

    /// <summary>Spec §4.4: the ten questions, one run each. <c>running</c> while one runs; nothing starts when not working.</summary>
    public TeamStart Exam()
    {
        if (ExamNotWorking() is { } why) { Log?.Invoke($"team: not working {why}"); return new(null, why, 0); }
        var run = NewRun(StaffRegistry.Research, TeamExam.Questions[0], 1);
        bool busy = false;
        if (!book.Change(f =>
            {
                if (f.Exam is not null) { busy = true; return f; }
                return f with { Runs = [.. f.Runs, run], Exam = new TeamExamState(1, [], run.Id) };
            }))
        {
            Log?.Invoke("team: book failed");
            return new(null, "book", 0);
        }
        if (busy) return new(null, "running", 0);
        Log?.Invoke("exam: start");
        Opened(run);
        return new(run.Id, "ok", Minutes() * TeamExam.Questions.Count);
    }

    /// <summary>The leader splits the question into 1–4 asks; each starts a team job. A leader that does not answer in time, or
    /// answers anything else, gives one ask to the leader himself (<see cref="TeamPlan.Parse"/>).</summary>
    public async Task PlanAsync(string runId, CancellationToken ct)
    {
        if (!Claim(runId, "plan")) return;
        TeamRun? planned = null, next = null;
        try
        {
            if (Run(runId) is not { State: TeamRunState.Planning } run) return;
            if ((run.Exam is null ? NotWorking(run.OnlineOk) : ExamNotWorking()) is { } why) { next = Finish(run, null, null, why, halt: true); return; }   // Task 4 ruling: no research possible
            var dept = StaffRegistry.Of(run.Dept);
            var reply = await AskAsync(runId, new LlmRequest(TeamPlan.Prompt(run.Question, dept), TeamPlan.Schema, TeamPlan.Sampling, Tools: null), SplitLimit, ct);
            var (asks, code) = TeamPlan.Parse(reply, run.Question, dept, s => StaffRegistry.Working(s, new ToolsNow(Research: true, LocalBrain: true, Learning: true)));
            Log?.Invoke($"team: split n={asks.Count} code={code}");
            if (Run(runId) is not { State: TeamRunState.Planning }) return;   // stopped while the leader thought

            var parts = new List<TeamPartRec>();
            foreach (var a in asks)
            {
                string? id;
                try { id = startJob(a.Ask, a.Staff, run.OnlineOk); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { id = null; }
                if (id is null)
                {
                    foreach (var p in parts) stopJob(p.JobId);
                    next = Finish(run, null, null, "queue", halt: true);
                    return;
                }
                parts.Add(new TeamPartRec(a.Staff, a.Ask, id));
                Log?.Invoke($"team: part staff={a.Staff} job={id}");
            }
            planned = Move(runId, r => r.State == TeamRunState.Planning ? r with { State = TeamRunState.Working, Parts = parts } : null);
            if (planned is not null) Remember(planned);
            if (planned is null)
            {
                foreach (var p in parts) stopJob(p.JobId);   // stopped meanwhile, or the book could not be written
                if (Run(runId) is { State: TeamRunState.Planning } stuck) next = Finish(stuck, null, null, "book", halt: true);
            }
        }
        finally { Unclaim(runId); }
        if (planned is not null) await SettleAsync(planned, ct);
        if (next is not null) await PlanAsync(next.Id, ct);
    }

    /// <summary>A team job moved: its run composes once every part settled. A part waiting for Hermes (<c>down</c>, <c>slow-net</c>)
    /// keeps the run waiting; a part paused for the limit or held is stopped and counts as failed (spec §4.3 step 4).</summary>
    public async Task JobChangedAsync(Job j, CancellationToken ct)
    {
        if (j.Type != JobRunner.TeamType) return;
        if (book.Read()?.Runs.FirstOrDefault(r => r.State == TeamRunState.Working && r.Parts.Any(p => p.JobId == j.Id)) is { } run)
            await SettleAsync(run, ct);
    }

    private async Task SettleAsync(TeamRun run, CancellationToken ct)
    {
        Remember(run);
        bool all = true;
        foreach (var p in run.Parts)
        {
            var j = job(p.JobId);
            if (j is { State: JobState.PausedQuota } || j is { State: JobState.Queued } && JobRunner.Held(j.Error)) stopJob(p.JobId);
            else if (!(j is null || j.State is JobState.Ready or JobState.Decided or JobState.Failed or JobState.Stopped)) all = false;
        }
        if (all) await ComposeAsync(run.Id, ct);
    }

    /// <summary>Every part settled: the report. All parts failed → <c>failed</c> <c>all-failed</c>, no file; nothing checked at all →
    /// <see cref="TeamCompose.Nothing"/>; else the leader writes it (<see cref="TeamCompose.Parse"/>, the engine-built
    /// <see cref="TeamCompose.Fallback"/> when he cannot). A run stopped while the leader wrote writes nothing.</summary>
    public async Task ComposeAsync(string runId, CancellationToken ct)
    {
        if (!Claim(runId, "write")) return;
        TeamRun? next;
        try { next = await ComposedAsync(runId, ct); }
        finally { Unclaim(runId); }
        if (next is not null) await PlanAsync(next.Id, ct);
    }

    /// <summary>The report and the run's end; returns the next exam run to plan.</summary>
    private async Task<TeamRun?> ComposedAsync(string runId, CancellationToken ct)
    {
        bool told0;
        (TeamReport? Report, string? File, string Code) kept;
        lock (_gate) told0 = _unsaved.TryGetValue(runId, out kept);
        if (told0) return Run(runId) is { } ended ? Finish(ended, kept.Report, kept.File, kept.Code) : null;
        // 1ج: a book that cannot write now does not cost him the report: it goes on from what the book still says
        if ((Move(runId, r => r.State is TeamRunState.Working or TeamRunState.Composing ? r with { State = TeamRunState.Composing } : null) ?? Run(runId))
            is not { State: TeamRunState.Working or TeamRunState.Composing } run) return null;
        var parts = run.Parts.Select(p => job(p.JobId) is var j && j is { State: JobState.Ready or JobState.Decided, Verified: { } v }
            ? new TeamSectionIn(p.Staff, p.Ask, v, null)
            : new TeamSectionIn(p.Staff, p.Ask, null, j?.Error ?? (j is null ? "lost" : JobInfo.StateName(j.State)))).ToList();
        if (parts.All(p => p.Verified is null)) return Finish(run, null, null, "all-failed");

        TeamReport report;
        if (!parts.Any(p => p.Verified?.Options.Any(o => o.Checks.Contains(SourceCheck.Verified)) == true)) report = TeamCompose.Nothing(parts);
        else
        {
            var reply = await AskAsync(runId, new LlmRequest(TeamCompose.Prompt(run.Question, parts), TeamCompose.Schema, TeamCompose.Sampling, Tools: null), ComposeLimit, ct);
            report = TeamCompose.Parse(reply, parts) ?? TeamCompose.Fallback(parts);
        }
        if (Run(runId) is not { State: TeamRunState.Working or TeamRunState.Composing } still) return null;   // stopped while the leader wrote: no file, no card
        string? file;
        try { file = writeReport(still, report); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { file = null; }
        return Finish(still, report, file, file is null ? "file" : "ok");
    }

    /// <summary>His stop, by the run's id or any part's job id: every part stops, the run is <c>Stopped</c>, no file. An exam run
    /// stops the exam (no score).</summary>
    public void Stop(string anyId)
    {
        // fix I3: the parts stop first (from the book, else — only when the book cannot be read — what this process last wrote), so
        // his stop never waits on a write. Final fix wave F3: a run that merely ended is not stopped again (no false «وقّفت»).
        (string Id, IReadOnlyList<string> Parts)? hit = book.Read() is not { } f0 ? Known(anyId)
            : f0.Runs.FirstOrDefault(r => Open(r) && (r.Id == anyId || r.Parts.Any(p => p.JobId == anyId))) is { } found ? (found.Id, [.. found.Parts.Select(p => p.JobId)]) : null;
        if (hit is not { } h) return;
        foreach (var p in h.Parts) stopJob(p);
        bool exam = false;
        IReadOnlyList<string> late = [];
        if (book.Change(f =>
            {
                if (f.Runs.FirstOrDefault(r => r.Id == h.Id) is not { } r || !Open(r)) return f;
                late = [.. r.Parts.Select(p => p.JobId).Except(h.Parts)];   // started after the read above
                exam = f.Exam?.RunId == r.Id;
                return Replace(f, r with { State = TeamRunState.Stopped, Ended = now() }) with
                {
                    Outcomes = [.. f.Outcomes, new TeamOutcome(now(), false, "stopped")],
                    Exam = exam ? null : f.Exam,
                };
            })) Pending?.Invoke(h.Id, false);
        else Log?.Invoke("team: book failed");
        // F2: the leader's call ends now and her brain is free — after the book says Stopped, so the cut-short call writes no file
        lock (_gate) if (_asking.TryGetValue(h.Id, out var asking)) asking.Cancel();
        foreach (var p in late) stopJob(p);
        Log?.Invoke("team: stopped");
        if (exam) Log?.Invoke("exam: stopped");
        told(new TeamEvent("stopped", h.Id));
    }

    /// <summary>«غلط»: a click adds a correction for the run; a later why fills the newest one still without a why (≤ 300 chars).</summary>
    public void Wrong(string runId, string? why)
    {
        var w = why?.Trim() is { Length: > 0 } t ? t[..Math.Min(t.Length, WhyMax)] : null;
        book.Change(f =>
        {
            if (!f.Runs.Any(r => r.Id == runId)) return f;
            var list = f.Corrections.ToList();
            var open = w is null ? -1 : list.FindLastIndex(c => c.RunId == runId && c.Why is null);
            if (open >= 0) list[open] = list[open] with { Why = w };
            else list.Add(new TeamCorrection(runId, now(), w));
            return f with { Corrections = list };
        });
        Log?.Invoke($"team: wrong why={(w is null ? 0 : 1)}");
    }

    /// <summary>After a restart: a run still planning plans again, a working one composes once its parts settled, a composing one
    /// composes; an exam whose question has no live run starts that question.</summary>
    public async Task ResumeAsync(CancellationToken ct)
    {
        if (book.Read() is not { } f) return;
        if (f.Exam is { } ex && (ex.RunId is null || f.Runs.FirstOrDefault(r => r.Id == ex.RunId) is not { } live || !Open(live))
            && ex.Next is >= 1 and var k && k <= TeamExam.Questions.Count)
        {
            var run = NewRun(StaffRegistry.Research, TeamExam.Questions[k - 1], k);
            if (book.Change(g => g.Exam?.Next == k ? g with { Runs = [.. g.Runs, run], Exam = g.Exam with { RunId = run.Id } } : g)) Opened(run);
            f = book.Read() ?? f;
        }
        foreach (var r in f.Runs.Where(Open))
        {
            Pending?.Invoke(r.Id, true);
            try
            {
                if (r.State == TeamRunState.Planning) await PlanAsync(r.Id, ct);
                else if (r.State == TeamRunState.Working) await SettleAsync(r, ct);
                else await ComposeAsync(r.Id, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException) { Log?.Invoke("team: resume failed"); }
        }
    }

    // ---- the end of a run ----

    /// <summary>The run ends (Done with its file, or Failed with the code), its outcome is kept, and an exam run is graded and the
    /// next question opened — all in one write. <paramref name="halt"/>: an exam run that could not even start stops the exam
    /// (no score: Hermes off is not a bad department). Returns the next exam run to plan.</summary>
    private TeamRun? Finish(TeamRun run, TeamReport? report, string? file, string code, bool halt = false)
    {
        bool ok = file is not null, ended = false, stopped = false;
        string? result = null;
        TeamScore? score = null;
        TeamRun? next = null;
        if (!book.Change(f =>
            {
                if (f.Runs.FirstOrDefault(x => x.Id == run.Id) is not { } r || !Open(r)) return f;   // a stop came first
                ended = true;
                var g = Replace(f, r with { State = ok ? TeamRunState.Done : TeamRunState.Failed, File = file, Code = ok ? null : code, Ended = now() }) with
                {
                    Outcomes = [.. f.Outcomes, new TeamOutcome(now(), ok, ok ? null : code)],
                };
                if (r.Exam is not { } k || f.Exam?.RunId != r.Id) return g;
                if (halt) { stopped = true; return g with { Exam = null }; }
                var grade = TeamExam.Grade(report, k);
                result = grade.Pass ? "ok" : grade.Code;
                IReadOnlyList<string> results = [.. f.Exam.Results, $"q{k}:{result}"];
                if (k >= TeamExam.Questions.Count)
                {
                    score = new TeamScore(results.Count(x => x.EndsWith(":ok", StringComparison.Ordinal)), now(),
                        [.. results.Where(x => !x.EndsWith(":ok", StringComparison.Ordinal))]);
                    return g with { Exam = null, Score = score };
                }
                next = NewRun(r.Dept, TeamExam.Questions[k], k + 1);
                return g with { Runs = [.. g.Runs, next], Exam = new TeamExamState(k + 1, results, next.Id) };
            }))
        {
            // 1ج: the book is locked or its disk is full. What came back is told now, not lost until a restart.
            Log?.Invoke("team: book failed");
            Pending?.Invoke(run.Id, false);
            bool first;
            lock (_gate) first = _unsaved.TryAdd(run.Id, (report, file, code));   // still open in the book: every later move of its parts comes here again
            if (first && (run.Exam is null || halt))
                told(new TeamEvent(ok ? "ready" : "failed", run.Id, Text: report is null ? null : string.Join("\n", report.Summary.Select(s => s.Text)), Data: file, Code: ok ? null : code));
            return null;
        }
        bool again;
        lock (_gate) again = _unsaved.Remove(run.Id);
        if (!ended) return null;
        Pending?.Invoke(run.Id, false);
        Log?.Invoke(ok ? $"team: report ok sources={report!.Sources.Count} composed={(report.Composed ? 1 : 0)}" : $"team: report failed {code}");
        // ruling P12: an exam run is silent (no card) until its score; Task 8 ruling: the chat summary has no [n] (the file has them).
        // Final fix wave F5: a report that could not be written still brings its summary (spec §4.3: the research is not lost).
        var summary = report is null ? null : string.Join("\n", report.Summary.Select(s => s.Text));
        if (!again && (run.Exam is null || stopped))
            told(ok ? new TeamEvent("ready", run.Id, Text: summary, Data: file) : new TeamEvent("failed", run.Id, Text: summary, Code: code));
        if (stopped) Log?.Invoke("exam: stopped");
        if (result is not null) Log?.Invoke($"exam: q{run.Exam} {result}");
        if (score is not null)
        {
            Log?.Invoke($"exam: {score.Score}/{TeamExam.Questions.Count}");
            told(new TeamEvent("exam-done", run.Id, Text: string.Join(" ", score.Failed), Data: score.Score.ToString(CultureInfo.InvariantCulture)));
        }
        if (next is not null) Opened(next);
        return next;
    }

    // ---- helpers ----

    /// <summary>The leader's answer within <paramref name="limit"/> (loading him included); null when he is not there, fails, is
    /// late or his stop came (<see cref="Stop"/> cancels the call: her local brain is free at once). Only her own stop
    /// (<paramref name="ct"/>) throws.</summary>
    private async Task<string?> AskAsync(string runId, LlmRequest request, TimeSpan limit, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        lock (_gate) _asking[runId] = cts;
        async Task<string?> Work() => await leader(cts.Token) is { } llm ? (await llm.CompleteAsync(request, null, cts.Token)).Text : null;
        var work = Work();
        try
        {
            if (await Task.WhenAny(work, Delay(limit, cts.Token)) != work)
            {
                ct.ThrowIfCancellationRequested();
                if (!cts.IsCancellationRequested) Log?.Invoke("team: leader late");
                return null;
            }
            return await work;
        }
        catch (Exception) when (!ct.IsCancellationRequested) { return null; }
        finally
        {
            lock (_gate) if (_asking.TryGetValue(runId, out var mine) && mine == cts) _asking.Remove(runId);
            cts.Cancel();
            _ = work.ContinueWith(t => _ = t.Exception, TaskScheduler.Default);   // a late answer is dropped, its error observed
        }
    }

    private TeamRun NewRun(string dept, string question, int? exam) =>
        new(Guid.NewGuid().ToString("N")[..12], question, dept, TeamRunState.Planning, [], now(), exam);

    private void Opened(TeamRun run)
    {
        Pending?.Invoke(run.Id, true);
        Log?.Invoke("team: start");
    }

    /// <summary>Planning, working or composing: his «وقّف» reaches it (one «شغلي» row).</summary>
    public static bool Open(TeamRun r) => r.State is TeamRunState.Planning or TeamRunState.Working or TeamRunState.Composing;

    private TeamRun? Run(string id) => book.Read()?.Runs.FirstOrDefault(r => r.Id == id);

    /// <summary>One run changed in one write; null when it is not there, <paramref name="change"/> says no, or the book did not write.</summary>
    private TeamRun? Move(string id, Func<TeamRun, TeamRun?> change)
    {
        TeamRun? moved = null;
        var ok = book.Change(f => f.Runs.FirstOrDefault(r => r.Id == id) is { } r && change(r) is { } n ? Replace(f, moved = n) : f);
        Moved?.Invoke();
        return ok ? moved : null;
    }

    private static TeamFile Replace(TeamFile f, TeamRun r) => f with { Runs = [.. f.Runs.Select(x => x.Id == r.Id ? r : x)] };

    /// <summary>A run's part job ids as this process last saw them: his stop still reaches them when the book cannot be read.</summary>
    private void Remember(TeamRun run) { lock (_gate) _parts[run.Id] = [.. run.Parts.Select(p => p.JobId)]; }

    private (string, IReadOnlyList<string>)? Known(string anyId)
    {
        lock (_gate)
            foreach (var (id, parts) in _parts)
                if (id == anyId || parts.Contains(anyId)) return (id, parts);
        return null;
    }

    private bool Claim(string id, string doing)
    {
        lock (_gate) if (!_busy.TryAdd(id, doing)) return false;
        Moved?.Invoke();
        return true;
    }

    private void Unclaim(string id)
    {
        lock (_gate) _busy.Remove(id);
        Moved?.Invoke();
    }
}
