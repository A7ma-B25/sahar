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
        // Running → Running: a running job records its run id and its steps as they happen (Task 17, lesson 15-12).
        [JobState.Running] = [JobState.Running, JobState.Verifying, JobState.Failed, JobState.Stopped, JobState.PausedQuota, JobState.Queued],
        [JobState.Verifying] = [JobState.Ready, JobState.Failed, JobState.Stopped],
        [JobState.Ready] = [JobState.Decided],
        [JobState.PausedQuota] = [JobState.Queued, JobState.Stopped],
    };

    public static bool IsLegal(JobState from, JobState to) => Legal.TryGetValue(from, out var next) && next.Contains(to);

    /// <summary>A store that cannot write throws <see cref="MindStoreException"/> (retryable), not <see cref="InvalidOperationException"/>.
    /// <paramref name="sessionId"/> (0.27 «ابحثي أعمق بهاد», spec §5.5): a follow-up job runs in its parent's Hermes session.</summary>
    public Job Add(string type, string goal, int minutes, string? sessionId = null, int staff = 0)
    {
        var job = new Job(Guid.NewGuid().ToString("N")[..12], type, goal, minutes, 1, JobState.Queued, null, null, sessionId,
            0, 0, 0, now(), null, null, JobProposal.Research, null, null, null, Staff: staff);
        lock (_gate) Save(job);
        return job;
    }

    /// <summary>Moves a job to <paramref name="to"/> (after <paramref name="change"/> edits its fields; the id and the state
    /// are not the change's to set) and writes it before returning. An unknown job or a move not in the table throws
    /// <see cref="InvalidOperationException"/> and writes nothing. A box that is busy or locked (read or write) throws
    /// <see cref="MindStoreException"/> instead, never "unknown": the caller may retry; <see cref="Get"/> and <see cref="All"/>
    /// throw it too rather than answer null or a short list.</summary>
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

    /// <summary>Task 18 fix round 2: the result card is in his chat (the engine's «shown»). No state change; false for an unknown
    /// job. A busy or locked box throws <see cref="MindStoreException"/>, as <see cref="Move"/>.</summary>
    public bool MarkShown(string id)
    {
        lock (_gate)
        {
            if (Load(id) is not { } job) return false;
            if (!job.Shown) Save(job with { Shown = true });
            return true;
        }
    }

    /// <summary>0.32: why a queued job waits. No state change; null when it is no longer queued.</summary>
    public Job? WaitsFor(string id, string code)
    {
        lock (_gate)
        {
            if (Load(id) is not { State: JobState.Queued } job) return null;
            var next = job with { Error = code };
            Save(next);
            return next;
        }
    }

    /// <summary>0.28: its unreachable pages were asked again — the new checks, counted. Null when it is no longer Ready.</summary>
    public Job? Reverified(string id, VerifiedReport verified, DateTimeOffset at)
    {
        lock (_gate)
        {
            if (Load(id) is not { State: JobState.Ready } job) return null;
            var next = job with { Verified = verified, Rechecks = job.Rechecks + 1, CheckedAt = at };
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
            // TryRead: "no such job" (true, null) is not "the box is busy or locked right now" (false).
            if (!box.TryRead(Prefix + id, out var bytes)) throw new MindStoreException("locked");
            return bytes is not null ? JsonSerializer.Deserialize(bytes, JobsJson.Default.Job) : null;
        }
        catch (JsonException) { return null; }
    }

    private void Save(Job job) => box.Write(Prefix + job.Id, JsonSerializer.SerializeToUtf8Bytes(job, JobsJson.Default.Job));
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = false)]
[JsonSerializable(typeof(Job))]
internal sealed partial class JobsJson : JsonSerializerContext;
