using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Jobs;

/// <summary>
/// 0.27 the jobs' ledger (spec §5.2, §8; lesson 15-12 durable execution): one encrypted record per job in the
/// <c>jobs</c> box (<c>%AppData%\Sahar\jobs</c>). Every <see cref="Add"/> and <see cref="Move"/> is written before it
/// returns, and the box is the only truth (nothing is cached), so a restart resumes from the last state. Only the legal
/// moves happen. Never logs: a job's goal is his words.
/// </summary>
public sealed class JobLedger(ISecretBox box, Func<DateTimeOffset> now)
{
    public const string Prefix = "job-";
    private readonly object _gate = new();

    private static readonly IReadOnlyDictionary<JobState, JobState[]> Legal = new Dictionary<JobState, JobState[]>
    {
        [JobState.Queued] = [JobState.Running, JobState.Stopped],
        [JobState.Running] = [JobState.Verifying, JobState.Failed, JobState.Stopped, JobState.PausedQuota, JobState.Queued],
        [JobState.Verifying] = [JobState.Ready, JobState.Failed],
        [JobState.Ready] = [JobState.Decided],
        [JobState.PausedQuota] = [JobState.Queued, JobState.Stopped],
    };

    public static bool IsLegal(JobState from, JobState to) => Legal.TryGetValue(from, out var next) && next.Contains(to);

    public Job Add(string type, string goal, int minutes)
    {
        var job = new Job(Guid.NewGuid().ToString("N")[..12], type, goal, minutes, 1, JobState.Queued, null, null, null,
            0, 0, 0, now(), null, null, JobProposal.Research, null, null, null);
        lock (_gate) Save(job);
        return job;
    }

    /// <summary>Moves a job to <paramref name="to"/> (after <paramref name="change"/> edits its fields; the id and the state
    /// are not the change's to set) and writes it before returning. An unknown job or a move not in the table throws
    /// <see cref="InvalidOperationException"/> and writes nothing.</summary>
    public Job Move(string id, JobState to, Func<Job, Job>? change = null)
    {
        lock (_gate)
        {
            var job = Load(id) ?? throw new InvalidOperationException("job-unknown");
            if (!IsLegal(job.State, to)) throw new InvalidOperationException($"job-move-{job.State}-{to}");
            var next = (change?.Invoke(job) ?? job) with { Id = job.Id, State = to };
            Save(next);
            return next;
        }
    }

    public Job? Get(string id)
    {
        lock (_gate) return Load(id);
    }

    /// <summary>Every job, oldest first.</summary>
    public IReadOnlyList<Job> All()
    {
        lock (_gate)
            return [.. box.Names()
                .Where(n => n.StartsWith(Prefix, StringComparison.Ordinal))
                .Select(n => Load(n[Prefix.Length..]))
                .OfType<Job>()
                .OrderBy(j => j.Created)];
    }

    /// <summary>«امسح كل شي عني»: every job goes (each one deleted; the folder's key is shredded by <c>DataEraser</c>).</summary>
    public void EraseAll()
    {
        lock (_gate)
            foreach (var n in box.Names().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)))
                box.Delete(n);
    }

    private Job? Load(string id)
    {
        try
        {
            return box.Read(Prefix + id) is { } bytes ? JsonSerializer.Deserialize(bytes, JobsJson.Default.Job) : null;
        }
        catch (JsonException) { return null; }
    }

    private void Save(Job job) => box.Write(Prefix + job.Id, JsonSerializer.SerializeToUtf8Bytes(job, JobsJson.Default.Job));
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = false)]
[JsonSerializable(typeof(Job))]
internal sealed partial class JobsJson : JsonSerializerContext;
