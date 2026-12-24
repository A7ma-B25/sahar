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

/// <summary>
/// «المقر», the live island (spec 2026-12-24 «الأخبار»): what the research department does now, from the team book, the jobs and what really
/// runs this moment. Honest first: <c>work</c> only while the runner is on that member's job (<see cref="JobRunner.Doing"/>) or the leader
/// really plans or writes (<see cref="TeamRunner.Leading"/>); a job the ledger calls running while nobody is on it waits. It holds his
/// question: the private pipe and his own page only, never a log. Pure.
/// </summary>
public sealed record HqNews(IReadOnlyList<HqStaff> Staff, HqRun? Run)
{
    /// <summary>How long «خلص» shows before he is at rest again.</summary>
    public static readonly TimeSpan DoneFor = TimeSpan.FromMinutes(10);

    public static HqNews Of(IReadOnlyList<TeamRun> runs, Func<string, Job?> job, (string Job, string Doing)? doing, Func<string, string?> leading, DateTimeOffset now)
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
        return new([.. staff.GroupBy(s => s.Id).Select(g => g.OrderBy(Rank).Last())],
            shown is null ? null : new(shown.Id, shown.Exam is null ? shown.Question : TeamRow.Exam, shown.State.ToString().ToLowerInvariant(), shown.File));
    }

    private static HqStaff? Part(int staff, Job j, (string Job, string Doing)? doing) => j.State switch
    {
        JobState.Verifying when doing?.Job == j.Id => new(staff, "work", "check", j.Id),
        JobState.Running when doing is { } d && d.Job == j.Id => new(staff, "work", d.Doing, j.Id),
        var s when JobsPending.Open(s) => new(staff, "wait", Job: j.Id),
        JobState.Ready or JobState.Decided => new(staff, "done", Job: j.Id, At: j.CheckedAt),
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
    private (string Job, string Doing)? _doing;
    private string? _said;

    /// <summary>A log line: the kind of a failure only.</summary>
    public Action<string>? Log { get; init; }

    /// <summary><see cref="JobRunner.Doing"/>. The same word again costs nothing: Hermes' text comes in hundreds of pieces.</summary>
    public void Does(string id, string? doing)
    {
        lock (_gate)
        {
            (string, string)? next = doing is null ? null : (id, doing);
            if (next == _doing) return;
            _doing = next;
        }
        Tell();
    }

    /// <summary>Something of the department moved. Read and said under one lock, so an older news never goes out after a newer one.</summary>
    public void Tell()
    {
        lock (_gate)
            try
            {
                if (book.Read() is not { } f) return;
                var line = HqNews.Of(f.Runs, job, _doing, leading, now()).Json();
                if (line == _said) return;
                say(line);
                _said = line;
            }
            catch (Exception e) { Log?.Invoke($"hq: not said ({e.GetType().Name})"); }
    }
}
