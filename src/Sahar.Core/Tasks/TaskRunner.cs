using System.Diagnostics;

namespace Sahar.Core.Tasks;

/// <summary>A lane of the runner: its name and how many tasks may run in it at once.</summary>
public sealed record Lane(string Name, int Capacity);

/// <summary>
/// 2أ (spec §6.6): the one runner over her background work. The lanes mirror today's slots: <see cref="Turn"/> (chat, life,
/// study — one at a time, with today's replace rule), <see cref="Dig"/> («ادخلي أعمق», beside a turn) and
/// <see cref="Research"/> (the research jobs). The workers (JobRunner, LifeRunner, StudyRunner, FindHost) stay under it.
/// Logs carry ids, lanes, roles, states and ms only.
/// </summary>
public sealed class TaskRunner(TaskStore store, Func<DateTimeOffset> now, Action<string> log)
{
    public static readonly Lane Turn = new("turn", 1), Dig = new("dig", 1), Research = new("research", 1);

    private sealed class Entry(SaharTask task, Lane lane, CancellationTokenSource cts, Action? onStop)
    {
        public SaharTask Task = task;
        public readonly Lane Lane = lane;
        public readonly CancellationTokenSource Cts = cts;
        public readonly Action? OnStop = onStop;
        public bool Cancelled;
        /// <summary>Replaced by a new task in its lane: it leaves the lane at once (today the new turn takes the slot while
        /// the old one winds down). A plain cancel or stop keeps its place until the work ends, as today.</summary>
        public bool Replaced;
    }

    // ponytail: one lock for every lane; per-lane locks if a lane ever gets busy.
    private readonly Lock _gate = new();
    private readonly Dictionary<string, Entry> _live = new(StringComparer.Ordinal);

    /// <summary>Starts work in a lane. A full lane offers each running task to <paramref name="replaces"/>: all true → they
    /// are cancelled and this one starts; otherwise (or no rule) null, and the caller answers "busy".</summary>
    public SaharTask? Start(Lane lane, TaskRole role, TaskBrain brain, Func<CancellationToken, Task> work,
        CancellationToken outer, TimeSpan? timeout = null, string? id = null, string? parentId = null,
        string? source = null, DateTimeOffset? due = null, Func<SaharTask, bool>? replaces = null, Action? onStop = null)
    {
        Entry entry;
        lock (_gate)
        {
            var running = _live.Values.Where(e => e.Lane == lane && !e.Replaced).ToList();
            if (running.Count >= lane.Capacity)
            {
                if (replaces is null || !running.All(e => replaces(e.Task))) return null;
                foreach (var e in running)
                {
                    e.Replaced = true;
                    CancelLocked(e);
                }
            }
            var task = new SaharTask(id ?? Guid.NewGuid().ToString("n"), parentId, role, TaskState.Running, brain, now(), due, source);
            var cts = CancellationTokenSource.CreateLinkedTokenSource(outer);
            if (timeout is { } t) cts.CancelAfter(t);
            entry = new Entry(task, lane, cts, onStop);
            _live[task.Id] = entry;
        }
        Save(entry.Task);
        log($"task: start {entry.Task.Id} {lane.Name} {role.ToString().ToLowerInvariant()}");
        _ = System.Threading.Tasks.Task.Run(() => RunAsync(entry, work));
        return entry.Task;
    }

    private async Task RunAsync(Entry e, Func<CancellationToken, Task> work)
    {
        var sw = Stopwatch.StartNew();
        TaskState end;
        string? error = null;
        try
        {
            await work(e.Cts.Token);
            end = e.Cancelled ? TaskState.Stopped : TaskState.Done;
        }
        catch (OperationCanceledException) when (e.Cts.IsCancellationRequested) { end = TaskState.Stopped; }
        catch (Exception ex) { end = TaskState.Failed; error = ex.GetType().Name; }
        SaharTask done;
        lock (_gate)
        {
            _live.Remove(e.Task.Id);
            done = e.Task = e.Task with { State = end, Error = error ?? e.Task.Error };
        }
        e.Cts.Dispose();
        Save(done);
        log($"task: end {done.Id} {end.ToString().ToLowerInvariant()}{(error is null ? "" : " " + error)} {sw.ElapsedMilliseconds}ms");
    }

    /// <summary>Today's "cancel": this task only.</summary>
    public bool Cancel(string id)
    {
        lock (_gate)
        {
            if (!_live.TryGetValue(id, out var e)) return false;
            CancelLocked(e);
            return true;
        }
    }

    /// <summary>«وقّف»: this task and every descendant, each one's onStop called; false when the task is not running.</summary>
    public bool Stop(string id)
    {
        List<Entry> stopped;
        lock (_gate)
        {
            if (!_live.ContainsKey(id)) return false;
            var ids = new HashSet<string>(StringComparer.Ordinal) { id };
            for (bool grew = true; grew;)
            {
                grew = false;
                foreach (var e in _live.Values)
                    if (e.Task.ParentId is { } p && ids.Contains(p) && ids.Add(e.Task.Id)) grew = true;
            }
            stopped = [.. ids.Select(i => _live[i])];
            foreach (var e in stopped) CancelLocked(e);
        }
        foreach (var e in stopped) e.OnStop?.Invoke();
        return true;
    }

    private static void CancelLocked(Entry e)
    {
        e.Cancelled = true;
        e.Cts.Cancel();
    }

    /// <summary>A running task, or a kept one from the store.</summary>
    public SaharTask? Get(string id)
    {
        lock (_gate)
            if (_live.TryGetValue(id, out var e)) return e.Task;
        return Kept(id);
    }

    /// <summary>A kept task, or null while the box is busy or locked (audit 2026-12-12: the store's throw escaped).</summary>
    private SaharTask? Kept(string id)
    {
        try { return store.Get(id); }
        catch (Exception e) when (e is Mind.Memory.MindStoreException or IOException or UnauthorizedAccessException) { return null; }
    }

    public IReadOnlyList<SaharTask> Running(Lane lane)
    {
        lock (_gate) return [.. _live.Values.Where(e => e.Lane == lane && !e.Replaced).Select(e => e.Task)];
    }

    /// <summary>A worker reports its own state (research: waiting for quota, verifying…).</summary>
    public void Moved(string id, TaskState state, string? error = null)
    {
        SaharTask? t;
        lock (_gate)
        {
            if (_live.TryGetValue(id, out var e)) t = e.Task = e.Task with { State = state, Error = error ?? e.Task.Error };
            else t = Kept(id) is { } kept ? kept with { State = state, Error = error ?? kept.Error } : null;
        }
        if (t is not null) Save(t);
    }

    /// <summary>A box that is busy or locked never stops the work: the record waits for the next change.</summary>
    private void Save(SaharTask t)
    {
        try { store.Save(t); }
        catch (Exception e) when (e is Mind.Memory.MindStoreException or IOException or UnauthorizedAccessException) { log($"task: {t.Id} not written ({e.GetType().Name})"); }
    }
}

/// <summary>The turn lane's replace rule, unchanged from MindHost: his chat, voice or draft replaces a running turn that is
/// not his own line, or any running turn when the new one is a find.</summary>
public static class TurnLane
{
    public static bool Replaces(string newSource, string? newOp, string? runningSource) =>
        newSource is "chat" or "voice" or "draft" && (runningSource is not ("chat" or "voice" or "draft") || newOp == "find");
}
