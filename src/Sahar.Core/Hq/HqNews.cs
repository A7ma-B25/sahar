using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Jobs;
using Sahar.Core.Teams;

namespace Sahar.Core.Hq;

/// <summary>One of the department now: <c>work</c> with what he does (plan | search | read | check | write), <c>wait</c> for his turn, or
/// <c>done</c> with when he ended. Nobody is named for «at rest».</summary>
public sealed record HqStaff(int Id, string State, string? Doing = null, string? Job = null, DateTimeOffset? At = null);

/// <summary>The request the island shows. <see cref="File"/> (the report's name) is for the engine alone; the page hears only that there is one.</summary>
public sealed record HqRun(string Id, string Q, string State, string? File = null);

/// <summary>Something for the pad: a department report (<see cref="File"/>, the engine's alone), or a quick search with its card (none).</summary>
public sealed record HqReady(string Id, string? File = null);

/// <summary>
/// «المقر», the live island (spec 2026-12-24 «الأخبار»): what the research department does now, from the team book, the jobs and what really
/// runs this moment. Honest first: <c>work</c> only while the runner is on that member's job (<see cref="JobRunner.Doing"/>) or the leader
/// really plans or writes (<see cref="TeamRunner.Leading"/>); a job the ledger calls running while nobody is on it waits. His quick
/// search (<see cref="JobRunner.Type"/>, no department) is the leader's own, by the same rules, while no department request is open. It
/// holds his question: the private pipe and his own page only, never a log. Pure.
/// </summary>
public sealed record HqNews(IReadOnlyList<HqStaff> Staff, HqRun? Run, IReadOnlyList<HqReady>? Ready = null)
{
    /// <summary>What ended well, newest first: more than one, as the newest may not open (its card is not in his chat yet, he deleted the file).</summary>
    public const int Kept = 5;

    /// <summary>How long «خلص» shows before he is at rest again.</summary>
    public static readonly TimeSpan DoneFor = TimeSpan.FromMinutes(10);

    public static HqNews Of(IReadOnlyList<TeamRun> runs, IEnumerable<Job> quick, Func<string, Job?> job, IReadOnlyDictionary<string, string> doing, Func<string, string?> leading, DateTimeOffset now)
    {
        int leader = StaffRegistry.Leader(StaffRegistry.Research).Id;
        var staff = new List<HqStaff>();
        foreach (var r in runs.Where(r => TeamRunner.Open(r) || now - r.Ended < DoneFor))
        {
            foreach (var p in r.Parts)
                if (job(p.JobId) is { } j && Part(p.Staff, j, doing) is { } s) staff.Add(s);
            // the leader's own work after his part, so it is what shows; while the others work, his turn is still to come
            if (TeamRunner.Open(r)) staff.Add(leading(r.Id) is { } what ? new(leader, "work", what) : new(leader, "wait"));
            else if (r.State == TeamRunState.Done) staff.Add(new(leader, "done", At: r.Ended));
        }
        // an open request (his before the exam's), else his last one: an exam ends silently, as it has no card
        var shown = runs.Where(TeamRunner.Open).OrderBy(r => r.Exam is not null).FirstOrDefault()
            ?? runs.Where(r => r.Exam is null).MaxBy(r => r.Ended ?? r.Started);
        bool dept = shown is not null && TeamRunner.Open(shown);
        // his quick searches, the one to show last: the one being done, else the first in line, else the newest
        var own = quick.OrderBy(j => !JobsPending.Open(j.State) ? 0 : doing.ContainsKey(j.Id) ? 2 : 1)
            .ThenBy(j => JobsPending.Open(j.State) ? -j.Created.UtcTicks : j.Created.UtcTicks).ToList();
        if (!dept) staff.AddRange(own.Select(j => Part(leader, j, doing)).OfType<HqStaff>());
        var last = own.LastOrDefault();
        // what is open before what ended, and of two alike the one asked later
        bool search = last is not null && (shown is null || (JobsPending.Open(last.State), last.Created).CompareTo((dept, shown.Started)) > 0);
        return new([.. staff.GroupBy(s => s.Id).Select(g => g.OrderBy(Rank).ThenBy(s => s.At).Last())],
            search ? new(last!.Id, last.Goal, JobsPending.Open(last.State) ? "working" : last.State is JobState.Ready or JobState.Decided ? "done" : JobInfo.StateName(last.State))
            : shown is null ? null : new(shown.Id, shown.Exam is null ? shown.Question : TeamRow.Exam, shown.State.ToString().ToLowerInvariant(), shown.File),
            [.. runs.Where(r => r is { State: TeamRunState.Done, Exam: null, File: not null }).Select(r => (At: r.Ended ?? r.Started, new HqReady(r.Id, r.File)))
                .Concat(own.Where(j => j.State is JobState.Ready or JobState.Decided).Select(j => (At: (j.Rechecks == 0 ? j.CheckedAt : null) ?? j.Created, new HqReady(j.Id))))
                .OrderByDescending(x => x.At).Take(Kept).Select(x => x.Item2)]);
    }

    private static HqStaff? Part(int staff, Job j, IReadOnlyDictionary<string, string> doing) => j.State switch
    {
        JobState.Verifying when doing.ContainsKey(j.Id) => new(staff, "work", "check", j.Id),
        JobState.Running when doing.TryGetValue(j.Id, out var word) => new(staff, "work", word, j.Id),
        var s when JobsPending.Open(s) => new(staff, "wait", Job: j.Id),
        JobState.Ready or JobState.Decided => new(staff, "done", Job: j.Id, At: j.Rechecks == 0 ? j.CheckedAt : null),   // a late look at its pages is not its end
        _ => null,   // failed or stopped: he has nothing to show
    };

    private static int Rank(HqStaff s) => s.State switch { "work" => 2, "wait" => 1, _ => 0 };

    public string Json() => JsonSerializer.Serialize(this, HqJson.Default.HqNews);

    public static HqNews? From(string? json)
    {
        if (string.IsNullOrEmpty(json)) return null;
        try { return JsonSerializer.Deserialize(json, HqJson.Default.HqNews) is { Staff: not null } n ? n : null; }
        catch (JsonException) { return null; }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(HqNews))]
internal sealed partial class HqJson : JsonSerializerContext;

/// <summary>Her Mind's side: the department's news goes to the engine when it changed, and only then (the page asks the engine's memory,
/// never her). A book that is busy this moment says nothing: the next move does. Never throws: the news never stops her work.</summary>
public sealed class HqTeller(TeamBook book, Func<string, Job?> job, Func<string, string?> leading, Action<string> say, Func<DateTimeOffset> now)
{
    private readonly object _gate = new();
    private readonly Dictionary<string, Job> _quick = new(StringComparer.Ordinal);   // his quick searches, without their reports
    private readonly Dictionary<string, string> _doing = new(StringComparer.Ordinal);   // 25/12: job → word: several work at once
    private string? _said;

    /// <summary>A log line: the kind of a failure only.</summary>
    public Action<string>? Log { get; init; }

    /// <summary><see cref="JobRunner.Doing"/>. The same word again costs nothing: Hermes' text comes in hundreds of pieces.</summary>
    public void Does(string id, string? doing)
    {
        lock (_gate)
        {
            if (doing is null) { if (!_doing.Remove(id)) return; }
            else if (_doing.TryGetValue(id, out var was) && was == doing) return;
            else _doing[id] = doing;
        }
        Tell();
    }

    /// <summary>A search of his moved (or is from before). One of the department is its member's: not kept here.</summary>
    public void Seen(params IEnumerable<Job> jobs)
    {
        lock (_gate) foreach (var j in jobs) if (j.Type == JobRunner.Type) _quick[j.Id] = Light(j);
        Tell();
    }

    /// <summary>He asked for a search: it is in the ledger, and nobody began it yet.</summary>
    public void Asked(string id) { if (job(id) is { } j) Seen(j); }

    private static Job Light(Job j) => j with { Report = null, Verified = null, Raw = null };

    /// <summary>Something of the department moved. Read and said under one lock, so an older news never goes out after a newer one.</summary>
    public void Tell()
    {
        lock (_gate)
            try
            {
                if (book.Read() is not { } f) return;
                // the ledger is the record: moves may be heard out of order, so an open search is read again
                foreach (var q in _quick.Values.Where(q => JobsPending.Open(q.State)).ToList())
                    if (job(q.Id) is { } j) _quick[q.Id] = Light(j);
                var line = HqNews.Of(f.Runs, _quick.Values, job, _doing, leading, now()).Json();
                if (line == _said) return;
                say(line);
                _said = line;
            }
            catch (Exception e) { Log?.Invoke($"hq: not said ({e.GetType().Name})"); }
    }
}
