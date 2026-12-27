using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Teams;

namespace Sahar.Core.Nucleus;

/// <summary><c>ok</c> with the run, or why it did not start: <c>busy</c> (one job at a time) | <c>asking</c> (the one before waits for his answer) | <c>book</c>.</summary>
public sealed record CoreTake(string? RunId, string Code);

/// <summary>To the engine: <c>ask</c> (the plan for his card, with its print) | <c>ready</c> (the file, null when it could not be written; the summary, what the challenger caught) |
/// <c>failed</c> (Code) | <c>stopped</c>.</summary>
public sealed record CoreEvent(string Op, string RunId, CorePlan? Plan = null, string? Print = null, string? File = null, IReadOnlyList<string>? Summary = null,
    string? Code = null, int Caught = 0, int Left = 0);

/// <summary>
/// «القلب» (spec 2026-12-26 §4): one request of his from start to end. The memory reminds, the planner plans, the guard asks him once, the
/// researchers look (hidden team jobs), the maker writes from checked claims, the challenger checks, the maker mends once, and Sahar tells.
/// Every move is in the <see cref="CoreBook"/> before it is made, so <see cref="ResumeAsync"/> goes on after a restart and nothing with an effect
/// happens twice. Logs carry codes and numbers only.
/// </summary>
/// <param name="startJob">A question for a researcher (and whether his yes covers the online brain); null: it could not be written.</param>
/// <param name="writeFile">The file's name, or null when it could not be written.</param>
public sealed class CoreRunner(CoreBook book, Func<string, bool, string?> startJob, Action<string> stopJob, Func<string, Job?> job,
    Func<CancellationToken, Task<ILlm?>> brain, Func<CoreRun, TeamReport, string?> writeFile, Action<CoreEvent> told, Func<DateTimeOffset> now)
{
    /// <summary>What he confirmed about himself that the request needs.</summary>
    public Func<string, CancellationToken, Task<IReadOnlyList<string>>> Recall { get; init; } = (_, _) => Task.FromResult<IReadOnlyList<string>>([]);
    public Action<string>? Log { get; init; }
    /// <summary>Somebody began or ended his part, or the job moved: what the world and the live line show.</summary>
    public Action? Moved { get; init; }
    /// <summary>A run has work left (true) or none (false; also while it waits for his answer): what wakes her Mind after a restart.</summary>
    public Action<string, bool>? Pending { get; init; }
    /// <summary>A card he left this long is a no.</summary>
    public static readonly TimeSpan CardLives = Mind.Approvals.ApprovalBook.Wait;

    private readonly object _gate = new();
    private readonly Dictionary<string, (string Doing, CancellationTokenSource Stop)> _busy = new(StringComparer.Ordinal);
    private readonly HashSet<string> _sending = new(StringComparer.Ordinal);
    private readonly HashSet<string> _lost = new(StringComparer.Ordinal);   // ended, but the book could not be told: they hold nobody up

    /// <summary>One of them is at work this moment (her brain stays up under it).</summary>
    public bool Busy { get { lock (_gate) return _busy.Count > 0; } }

    /// <summary>Who really works on it this moment: <c>recall</c> | <c>plan</c> | <c>make</c> | <c>check</c> | <c>mend</c>; null: nobody (it waits for him, or the researchers are at it).</summary>
    public string? Doing(string runId) { lock (_gate) return _busy.TryGetValue(runId, out var b) ? b.Doing : null; }

    /// <summary>The open job and who is at it: as <see cref="Doing"/>, or <c>search</c> while the researchers are; all null when there is none.</summary>
    public (string? RunId, string? Doing) Now() =>
        book.Read()?.FirstOrDefault(Open) is { } r ? (r.Id, Doing(r.Id) ?? (r.State == CoreState.Working ? "search" : null)) : (null, null);

    public static bool Open(CoreRun r) => r.State <= CoreState.Checking;

    public CoreTake Take(string request)
    {
        if (book.Read() is not { } all) return new(null, "book");
        foreach (var old in all.Where(r => r.State == CoreState.Asking && now() - r.Started > CardLives)) Refuse(old.Id);
        all = book.Read() ?? all;
        lock (_gate) all = [.. all.Where(r => Open(r) && !_lost.Contains(r.Id))];
        if (all.Count > 0) return new(null, all[0].State == CoreState.Asking ? "asking" : "busy");
        var id = Guid.NewGuid().ToString("N")[..12];
        if (Change(id, _ => new CoreRun(id, request, CoreState.Planning, now())) is null) return new(null, "book");
        Log?.Invoke("core: start");
        return new(id, "ok");
    }

    public Task PlanAsync(string id, CancellationToken ct) => HoldingAsync(id, "plan", async stop =>
    {
        if (Run(id) is not { State: CoreState.Planning } run) return;
        Task<string?> Planned(IReadOnlyList<string> notes) =>
            AskAsync(new LlmRequest(CorePlan.Prompt(run.Job, notes, DateOnly.FromDateTime(now().LocalDateTime)), CorePlan.Schema, CorePlan.Sampling), stop);
        var reply = await Planned([]);
        var (plan, code) = CorePlan.Parse(reply, run.Job);
        if (plan.Him is not null)
        {
            Now(id, "recall");
            IReadOnlyList<string> notes;
            try { notes = await Recall(run.Job, stop); }
            catch (Exception) when (!stop.IsCancellationRequested) { notes = []; }
            Now(id, "plan");
            if (notes.Count > 0 && CorePlan.Parse(await Planned(notes), run.Job) is (var knowing, "ok")) plan = knowing with { Him = plan.Him };
        }
        Log?.Invoke(FormattableString.Invariant($"core: plan n={plan.Asks.Count} table={(plan.Table ? 1 : 0)} code={code}"));
        if (Move(id, CoreState.Planning, r => r with { State = CoreState.Asking, Plan = plan, Print = PrintOf(id, plan) }) is { } asking) Ask(asking);
        else End(id, CoreState.Failed, "book");   // his stop came (then this does nothing), or the box cannot be written
    }, ct);

    private void Ask(CoreRun r) => told(new CoreEvent("ask", r.Id, r.Plan, r.Print));

    /// <summary>His yes to the plan with this print. The questions go out; a yes to another plan asks again.</summary>
    public async Task GoAsync(string id, string print, CancellationToken ct)
    {
        if (Run(id) is not { State: CoreState.Asking, Plan: { } plan } run) return;
        if (run.Print != print) { Log?.Invoke("core: another plan"); Ask(run); return; }
        // first the book, then the questions: a restart in between finds the run working with the parts it has
        if (Move(id, CoreState.Asking, r => r with { State = CoreState.Working, Parts = [] }) is null) return;
        await SendAsync(id, plan, ct);
    }

    /// <summary>The questions that are not out yet; one hand at a time, as his yes and a resume may come together.</summary>
    private async Task SendAsync(string id, CorePlan plan, CancellationToken ct)
    {
        lock (_gate) if (!_sending.Add(id)) return;
        try { if (!Sent(id, plan)) return; }
        finally { lock (_gate) _sending.Remove(id); }
        await SettleAsync(id, ct);
    }

    private bool Sent(string id, CorePlan plan)
    {
        foreach (var ask in plan.Asks)
        {
            if (Run(id) is not { State: CoreState.Working } r) return false;   // stopped meanwhile
            if (r.Parts!.Any(p => p.Ask == ask)) continue;
            string? jobId;
            try { jobId = startJob(ask, true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { jobId = null; }
            if (jobId is null || Move(id, CoreState.Working, x => x with { Parts = [.. x.Parts!, new CorePart(ask, jobId)] }) is null)
            {
                if (jobId is not null) stopJob(jobId);
                foreach (var p in r.Parts!) stopJob(p.JobId);
                End(id, CoreState.Failed, "queue");
                return false;
            }
        }
        Log?.Invoke(FormattableString.Invariant($"core: work n={plan.Asks.Count}"));
        return true;
    }

    public void Refuse(string id)
    {
        if (Move(id, CoreState.Asking, r => r with { State = CoreState.Refused, Ended = now() }) is not null) Log?.Invoke("core: refused");
    }

    /// <summary>A research job moved: the maker begins once every part has settled.</summary>
    public async Task JobChangedAsync(Job j, CancellationToken ct)
    {
        if (j.Type == JobRunner.TeamType && book.Read()?.FirstOrDefault(r => r.State == CoreState.Working && r.Parts!.Any(p => p.JobId == j.Id)) is { } run) await SettleAsync(run.Id, ct);
    }

    private async Task SettleAsync(string id, CancellationToken ct)
    {
        if (Run(id) is not { State: CoreState.Working, Plan: { } plan, Parts: { } parts } || parts.Count < plan.Asks.Count) return;
        bool all = true;
        foreach (var p in parts)
        {
            var j = job(p.JobId);
            if (j is { State: JobState.PausedQuota } || j is { State: JobState.Queued } && JobRunner.Held(j.Error)) stopJob(p.JobId);   // it will not come today
            else if (!(j is null || j.State is JobState.Ready or JobState.Decided or JobState.Failed or JobState.Stopped)) all = false;
        }
        if (all) await MakeAsync(id, ct);
    }

    private Task MakeAsync(string id, CancellationToken ct) => HoldingAsync(id, "make", async stop =>
    {
        if ((Move(id, CoreState.Working, r => r with { State = CoreState.Making }) ?? Run(id)) is not { State: CoreState.Making or CoreState.Checking, Plan: { } plan, Parts: { } asked } run) return;
        var parts = asked.Select(p => job(p.JobId) is { State: JobState.Ready or JobState.Decided, Verified: { } v }
            ? new TeamSectionIn(1, p.Ask, v, null) : new TeamSectionIn(1, p.Ask, null, "failed")).ToList();
        if (!parts.Any(p => p.Verified?.Options.Any(o => o.Checks.Contains(SourceCheck.Verified)) == true)) { End(id, CoreState.Failed, "nothing"); return; }

        var file = await MadeAsync(run, plan, parts, [], stop) ?? TeamCompose.Fallback(parts);
        Move(id, CoreState.Making, r => r with { State = CoreState.Checking });
        Now(id, "check");
        var code = CoreCheck.ByCode(plan, file);
        var his = CoreCheck.Parse(await AskAsync(new LlmRequest(CoreCheck.Prompt(run.Job, file), CoreCheck.Schema, CoreCheck.Sampling), stop), run.Job, file, plan.Him);
        int caught = code.Count + his.Count;
        if (caught > 0)
        {
            Now(id, "mend");
            // the second file is taken only when code finds no more wrong with it than with the first
            if (await MadeAsync(run, plan, parts, [.. code, .. his], stop) is { } second && CoreCheck.ByCode(plan, second).Count <= code.Count) file = second;
            code = CoreCheck.ByCode(plan, file);
        }
        var still = CoreCheck.Still(his, file);
        int left = code.Count + still.Count;
        file = file with { Missing = [.. file.Missing, .. code.Select(ToHim), .. still] };
        Log?.Invoke(FormattableString.Invariant($"core: challenger caught={caught} left={left}"));

        if (Run(id) is not { } now0 || !Open(now0)) return;   // his stop came while they worked: no file
        string? name;
        try { name = writeFile(run, file); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { name = null; }
        if (Change(id, r => r is not null && Open(r) ? r with { State = CoreState.Done, File = name, Code = name is null ? "file" : null, Ended = now(), Caught = caught, Left = left } : null) is null) Log?.Invoke("core: book failed");
        Log?.Invoke(FormattableString.Invariant($"core: ready sources={file.Sources.Count} rows={file.Table?.Rows.Count ?? 0}{(name is null ? " nofile" : "")}"));
        Moved?.Invoke();
        told(new CoreEvent("ready", id, File: name, Summary: [.. file.Summary.Select(s => s.Text)], Caught: caught, Left: left));
    }, ct);

    /// <summary>The challenger's line to the maker, turned to him («طلب» → «طلبت»).</summary>
    private static string ToHim(string line) => line.StartsWith("طلب ", StringComparison.Ordinal) ? "طلبت " + line[4..] : line;

    private async Task<TeamReport?> MadeAsync(CoreRun run, CorePlan plan, IReadOnlyList<TeamSectionIn> parts, IReadOnlyList<string> missed, CancellationToken stop) =>
        TeamCompose.Parse(await AskAsync(new LlmRequest(CoreMake.Prompt(run.Job, plan, parts, missed), CoreMake.Schema(plan.Table, plan.Details), CoreMake.Sampling), stop), parts, plan.Details);

    /// <summary>His stop, by the run's id or any part's job id.</summary>
    public void Stop(string anyId)
    {
        if (book.Read()?.FirstOrDefault(r => Open(r) && (r.Id == anyId || r.Parts?.Any(p => p.JobId == anyId) == true)) is not { } run) return;
        End(run.Id, CoreState.Stopped, null);
        lock (_gate) if (_busy.TryGetValue(run.Id, out var b)) b.Stop.Cancel();   // after the book says so: what is cut short writes no file
        foreach (var p in Run(run.Id)?.Parts ?? []) stopJob(p.JobId);
    }

    /// <summary>After a restart: each open job goes on from where the book has it. A card he has not answered is sent again, for its day.</summary>
    public async Task ResumeAsync(CancellationToken ct)
    {
        var open = book.Read()?.Where(Open).ToList() ?? [];
        foreach (var r in open) Pending?.Invoke(r.Id, Works(r));
        Moved?.Invoke();
        foreach (var r in open)
            switch (r.State)
            {
                case CoreState.Planning: await PlanAsync(r.Id, ct); break;
                case CoreState.Asking when now() - r.Started > CardLives: Refuse(r.Id); break;
                case CoreState.Asking: Ask(r); break;
                case CoreState.Working: await SendAsync(r.Id, r.Plan!, ct); break;
                default: await MakeAsync(r.Id, ct); break;
            }
    }

    // ---- helpers ----

    private CoreRun? Run(string id) => book.Read()?.FirstOrDefault(r => r.Id == id);

    private static bool Works(CoreRun r) => Open(r) && r.State != CoreState.Asking;

    private CoreRun? Change(string id, Func<CoreRun?, CoreRun?> edit)
    {
        var r = book.Change(id, edit);
        if (r is not null) Pending?.Invoke(id, Works(r));
        return r;
    }

    private CoreRun? Move(string id, CoreState from, Func<CoreRun, CoreRun> to)
    {
        var moved = Change(id, r => r is not null && r.State == from ? to(r) : null);
        Moved?.Invoke();
        return moved;
    }

    private void End(string id, CoreState state, string? code)
    {
        if (Change(id, r => r is not null && Open(r) ? r with { State = state, Code = code, Ended = now() } : null) is null)
        {
            if (Run(id) is not { } r || !Open(r)) return;   // it had ended
            lock (_gate) if (!_lost.Add(id)) return;
        }
        Log?.Invoke($"core: {(state == CoreState.Stopped ? "stopped" : "failed " + code)}");
        Moved?.Invoke();
        told(new CoreEvent(state == CoreState.Stopped ? "stopped" : "failed", id, Code: code));
    }

    private static string PrintOf(string id, CorePlan p) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(
        string.Join('\u001f', [id, p.Title, p.Make, p.Table ? "1" : "0", p.Count.ToString(CultureInfo.InvariantCulture), .. p.Asks]))));

    private void Now(string id, string doing)
    {
        lock (_gate) if (_busy.TryGetValue(id, out var b)) _busy[id] = (doing, b.Stop);
        Moved?.Invoke();
    }

    /// <summary>One hand on a run at a time; his stop ends what it holds, without an error.</summary>
    private async Task HoldingAsync(string id, string doing, Func<CancellationToken, Task> work, CancellationToken ct)
    {
        using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
        lock (_gate) if (!_busy.TryAdd(id, (doing, stop))) return;
        Moved?.Invoke();
        try { await work(stop.Token); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { }
        finally
        {
            lock (_gate) _busy.Remove(id);
            Moved?.Invoke();
        }
    }

    /// <summary>Her brain's answer, or null when it is not there, fails or is late (<see cref="PoliteLlm"/> holds the limit). Only a stop throws.</summary>
    private async Task<string?> AskAsync(LlmRequest request, CancellationToken stop)
    {
        try { return await brain(stop) is { } llm ? (await llm.CompleteAsync(request, null, stop)).Text : null; }
        catch (Exception) when (!stop.IsCancellationRequested) { Log?.Invoke("core: no answer"); return null; }
    }
}
