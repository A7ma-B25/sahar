using System.Globalization;
using Sahar.Core.Settings;

namespace Sahar.Core.Jobs;

/// <summary>
/// 0.27 Task 20 ruling 1 (spec §1 «بيسكّر سحر… وبيفتحها، فبتكمل من مكانها», §8 «لما تفتح سحر»): research resumes when she opens.
/// Her Mind keeps a tiny unencrypted marker <c>jobs\pending</c> beside the sealed ledger, there only while at least one job is
/// not finished (queued, running, verifying, paused-quota). It holds the count alone (Western digits) — no id, no question,
/// nothing of his. The Mind seeds it at its start and updates it on every job change; at engine boot,
/// <see cref="WakeAtBoot"/> (her mind on, «هيرمز» on, the marker there) sends <c>job-op resume</c>, which starts her Mind; it
/// still leaves by its own idle rule. No marker = no Mind at boot. «امسح كل شي عني» takes it with the jobs folder.
/// File errors are swallowed: the marker is a hint, the ledger is the record.
/// </summary>
public sealed class JobsPending(string folder)
{
    public const string FileName = "pending";

    private readonly object _gate = new();
    private readonly HashSet<string> _open = new(StringComparer.Ordinal);

    public string FilePath => Path.Combine(folder, FileName);

    /// <summary>Not finished: the job still has work to do or a decision («بكرا») ahead.</summary>
    public static bool Open(JobState s) => s is JobState.Queued or JobState.Running or JobState.Verifying or JobState.PausedQuota;

    /// <summary>The unfinished jobs now (her Mind's start: the ledger's jobs); the marker follows.</summary>
    public void Seed(IEnumerable<Job> jobs)
    {
        lock (_gate)
        {
            _open.Clear();
            foreach (var j in jobs) if (Open(j.State) && j.Type != JobRunner.TeamType) _open.Add(j.Id);   // 2د: a team section counts as its run
            Write();
        }
    }

    /// <summary>One job moved (or was queued); the marker follows.</summary>
    public void Seen(string id, JobState state) => Seen(id, Open(state));

    /// <summary>Ruling P6 (2د): a team run (its id) opened or ended — counted like a job, never its parts.</summary>
    public void Seen(string id, bool open)
    {
        lock (_gate)
        {
            bool changed = open ? _open.Add(id) : _open.Remove(id);
            if (changed || (_open.Count > 0) != File.Exists(FilePath)) Write();   // also mends a marker removed from outside
        }
    }

    /// <summary>How many unfinished jobs the marker counts.</summary>
    public int Count { get { lock (_gate) return _open.Count; } }

    private void Write()
    {
        try
        {
            if (_open.Count == 0) { if (File.Exists(FilePath)) File.Delete(FilePath); return; }
            Directory.CreateDirectory(folder);
            File.WriteAllText(FilePath, _open.Count.ToString(CultureInfo.InvariantCulture));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The marker is there (the engine's boot check; it never reads the ledger).</summary>
    public static bool Exists(string folder)
    {
        try { return File.Exists(Path.Combine(folder, FileName)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    /// <summary>At engine boot: wake her Mind to resume research only with her mind on, «هيرمز» on and a job pending.</summary>
    public static bool WakeAtBoot(SaharSettings s, string folder) => s.MindEnabled && s.HermesEnabled && Exists(folder);
}
