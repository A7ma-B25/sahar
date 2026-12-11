using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Tasks;

/// <summary>2أ: the tasks' encrypted store (prefix <c>task-</c>). Only research is kept on disk, as only research survives a
/// restart today; the other roles live in memory. Old job records are indexed into tasks, never deleted or rewritten.</summary>
public sealed class TaskStore(ISecretBox box)
{
    public const string Prefix = "task-";
    private readonly Lock _gate = new();

    public static bool Kept(TaskRole role) => role == TaskRole.Research;

    /// <summary>Writes the task; a role that is not kept writes nothing.</summary>
    public void Save(SaharTask t)
    {
        if (!Kept(t.Role)) return;
        lock (_gate) box.Write(Prefix + t.Id, JsonSerializer.SerializeToUtf8Bytes(t, TasksJson.Default.SaharTask));
    }

    public SaharTask? Get(string id)
    {
        lock (_gate) return Load(Prefix + id);
    }

    /// <summary>Every kept task, oldest first.</summary>
    public IReadOnlyList<SaharTask> All()
    {
        lock (_gate)
            return [.. box.Names().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).Select(Load).OfType<SaharTask>().OrderBy(t => t.Created)];
    }

    /// <summary>Indexes every job that has no task yet (same id, mapped state); a follow-up's parent is the job whose session
    /// it runs in (JobRunner.Start: the parent's session, or <c>sahar-</c> + the parent's id), else the first job of its
    /// session. Returns how many were added. Never writes a job.</summary>
    public int FromJobs(JobLedger jobs)
    {
        var all = jobs.All();   // oldest first
        var ids = all.Select(j => j.Id).ToHashSet(StringComparer.Ordinal);
        var firstOf = new Dictionary<string, string>(StringComparer.Ordinal);
        int added = 0;
        foreach (var j in all.Where(j => j.Type != JobRunner.TeamType))   // 2د: a team section is hidden, never a task
        {
            string? parent = null;
            if (j.SessionId is { } s)
            {
                if (s.StartsWith(SessionPrefix, StringComparison.Ordinal) && s[SessionPrefix.Length..] is var p && p != j.Id && ids.Contains(p)) parent = p;
                else if (!firstOf.TryAdd(s, j.Id)) parent = firstOf[s];
            }
            if (Get(j.Id) is not null) continue;
            Save(new SaharTask(j.Id, parent, TaskRole.Research, StateOf(j.State), BrainOf(j.Brain), j.Created, null));
            added++;
        }
        return added;
    }

    private const string SessionPrefix = "sahar-";

    /// <summary>A job moved: its task follows (state and brain); a job with no task yet is indexed with the others.</summary>
    public void Track(Job j, JobLedger jobs)
    {
        if (Get(j.Id) is { } t) Save(t with { State = StateOf(j.State), Brain = BrainOf(j.Brain) });
        else FromJobs(jobs);
    }

    /// <summary>The job and every follow-up, the job first. The jobs are indexed first, so a follow-up still queued (no
    /// move yet, so no task record) is reached too (final review I1).</summary>
    public IReadOnlyList<string> Family(string id, JobLedger jobs)
    {
        FromJobs(jobs);
        return Family(id);
    }

    /// <summary>The task and every kept descendant («وقّف» reaches the follow-ups), the task first.</summary>
    public IReadOnlyList<string> Family(string id)
    {
        var all = All();
        var family = new List<string> { id };
        for (int i = 0; i < family.Count; i++)
            foreach (var t in all)
                if (t.ParentId == family[i] && !family.Contains(t.Id)) family.Add(t.Id);
        return family;
    }

    public static TaskState StateOf(JobState s) => s switch
    {
        JobState.Queued or JobState.PausedQuota => TaskState.Waiting,
        JobState.Running or JobState.Verifying => TaskState.Running,
        JobState.Ready or JobState.Decided => TaskState.Done,
        JobState.Failed => TaskState.Failed,
        JobState.Stopped => TaskState.Stopped,
        _ => TaskState.Waiting,   // final review I2: a state a newer build wrote (stored as a number) never breaks a start
    };

    /// <summary>Hermes online or on the relay → Hermes; her own local brain (0.32 Inside) → Local; not chosen yet → None.</summary>
    public static TaskBrain BrainOf(JobBrain? b) => b switch
    {
        JobBrain.Online or JobBrain.Local => TaskBrain.Hermes,
        JobBrain.Inside => TaskBrain.Local,
        _ => TaskBrain.None,
    };

    private SaharTask? Load(string name)
    {
        try
        {
            if (!box.TryRead(name, out var bytes)) throw new MindStoreException("locked");
            return bytes is not null ? JsonSerializer.Deserialize(bytes, TasksJson.Default.SaharTask) : null;
        }
        catch (JsonException) { return null; }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = false)]
[JsonSerializable(typeof(SaharTask))]
internal sealed partial class TasksJson : JsonSerializerContext;
