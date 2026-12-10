using Sahar.Core.Expressions;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Jobs;

/// <summary>What the engine does for a job message: her line in the chat (<see cref="Line"/>, fixed words), a heart event
/// (<see cref="Heart"/>), her work face (<see cref="Face"/>), the result card (<see cref="Card"/>), and «خلصت البحث» through
/// the initiative gate (<see cref="Speak"/>).</summary>
/// <see cref="Ask"/>: the spec §7 «بكرا؟» question, shown as a card with «إي بكرا» / «لأ».
public sealed record JobReaction(string? Line = null, string? Heart = null, WorkState? Face = null, bool Card = false, bool Speak = false, string? Ask = null)
{
    public static readonly JobReaction None = new();
}

/// <summary>
/// 0.27 her side of a research job as the Mind reports it (<c>job</c> / <c>job-result</c>; spec §7.1, §10, §12): searching while it
/// runs, the long face after <see cref="LongAfter"/>, the local-brain line the first time a job turns local («بتقلّه دايماً، ما
/// بتبدّل بالسر»), the «Hermes is down» line once, and at the end the fixed words and the heart event for the state: ready →
/// the card and «خلصت البحث» (pride when verified), failed → «فشلت لأنو…» (a small disappointment; the raw text as a card when
/// the report was unreadable), paused-quota → the «بكرا؟» question card, stopped → «وقّفت البحث». Keeps his question (from the job's first message)
/// in memory only, for «احفظ التقرير». Heart events: <see cref="Start"/>, <see cref="Confirmed"/>, <see cref="Failed"/>,
/// <see cref="Decided"/>. Pure (the caller passes the clock).
/// </summary>
public sealed class JobWatch
{
    public const string Start = "job-start", Confirmed = "job-confirmed", Failed = "job-failed", Decided = "job-decided";
    public static readonly TimeSpan LongAfter = TimeSpan.FromMinutes(3);

    private sealed class Seen1
    {
        public DateTimeOffset? Since;
        public bool ToldLocal, ToldStart;
        public readonly HashSet<string> ToldWaits = new(StringComparer.Ordinal);
    }

    private readonly Dictionary<string, Seen1> _jobs = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _questions = new(StringComparer.Ordinal);
    private readonly HashSet<string> _ended = new(StringComparer.Ordinal);   // fix round 2: a late ack never brings one back

    /// <summary>A job is running or being checked now.</summary>
    public bool Active => _jobs.Values.Any(j => j.Since is not null);

    /// <summary>The job is one she follows now (seen, not ended).</summary>
    public bool Tracks(string id) => _jobs.ContainsKey(id);

    /// <summary>His question for a job, while she still has it (the Mind sends it on a job's first message).</summary>
    public string? Question(string id) => _questions.GetValueOrDefault(id);

    /// <summary>Fix round 1: the Mind's answer to «ابحثي أعمق بهاد» (a <c>job</c> with Op «deeper»): the new job (her start line
    /// and the heart's job-start, once), or an error (her failed line). Only this ack says the start line — never a queued job
    /// that came some other way (a «list», a restart).</summary>
    public JobReaction DeeperAck(JobInfo? j, string? error, string? question)
    {
        if (j is null || error is not null) return new JobReaction(ToolTemplates.ToolFailed);
        if (_ended.Contains(j.Id)) return JobReaction.None;   // its result came first: nothing to start
        if (question is { Length: > 0 }) _questions[j.Id] = question;
        if (!_jobs.TryGetValue(j.Id, out var s)) _jobs[j.Id] = s = new Seen1();
        if (s.ToldStart) return JobReaction.None;
        s.ToldStart = true;
        return new JobReaction(ToolTemplates.ResearchStarted(j.Minutes), Start);
    }

    /// <summary>Fix round 1 (minor 11): an answer on a «بكرا؟» card applies only while its job is not live again.</summary>
    public bool AnswerApplies(string jobId) => !_jobs.ContainsKey(jobId);

    /// <summary>A <c>job</c> message.</summary>
    public JobReaction Seen(JobInfo j, DateTimeOffset now, string? question = null)
    {
        if (j.Team == 1) return JobReaction.None;   // 2د: a team section is hidden — its run speaks for it
        if (question is { Length: > 0 }) _questions[j.Id] = question;
        if (!_jobs.TryGetValue(j.Id, out var s)) _jobs[j.Id] = s = new Seen1();
        string? line = null;
        bool live = j.State is "queued" or "running" or "verifying";
        if (j.State == "queued" && j.Error is { } code && JobRunner.Waits(code))   // a waiting job is on no brain, whichever it had
            line = !s.ToldWaits.Add(code) ? null : code switch
            {
                "no-hermes" => ToolTemplates.ResearchNoHermes,
                "not-started" => ToolTemplates.ResearchNotStarted,
                JobRunner.SlowNet => ToolTemplates.ResearchSlowNet,
                JobRunner.LocalOnlyCode => ToolTemplates.ResearchLocalOnly,
                BrainChooser.NoBrain => ToolTemplates.ResearchNoBrain,
                BrainChooser.LocalBusy => ToolTemplates.ResearchLocalBusy,
                _ => ToolTemplates.ResearchDown,
            };
        else if (live && j.Brain == "local" && !s.ToldLocal)
        {
            s.ToldLocal = true;
            line = j.QuotaOut > 0 ? ToolTemplates.ResearchLocal : ToolTemplates.ResearchLocalPlain;
        }
        if (j.State is "running" or "verifying") s.Since ??= now;
        else s.Since = null;
        if (!live) _jobs.Remove(j.Id);
        return new JobReaction(line, Face: s.Since is { } since ? FaceFor(since, now) : null);
    }

    /// <summary>A <c>job-result</c> message (ready | failed | stopped | paused-quota). <paramref name="report"/>: a verified report
    /// came with it; <paramref name="raw"/>: Hermes' raw text came instead. <paramref name="resend"/> (fix round 2): a result the
    /// Mind sends again after a restart — the card only, quietly (no heart, no «خلصت البحث», no face).</summary>
    public JobReaction Ended(JobInfo j, bool report, bool raw, bool resend = false)
    {
        if (j.Team == 1) return JobReaction.None;   // 2د: no «ما قدرت اتأكد», no card for a team section
        _jobs.Remove(j.Id);
        if (j.State != "paused-quota") _ended.Add(j.Id);
        if (resend && j.State == "ready") { _questions.Remove(j.Id); return new JobReaction(Card: report); }
        if (j.State != "paused-quota") _questions.Remove(j.Id);   // a paused job comes back tomorrow: its question stays for the card
        return j.State switch
        {
            // a report that did not arrive readable: she still says it ended, never silently
            "ready" => new JobReaction(report ? null : ToolTemplates.ResearchUnverified, j.Confirmed > 0 ? Confirmed : null, WorkState.Done, Card: report, Speak: report),
            "failed" => new JobReaction(ToolTemplates.ResearchFailed(j.Error), Failed, WorkState.Stopped, Card: raw),
            // spec §7: she asks «بكرا؟» («إي بكرا» keeps it paused, «لأ» stops it); an unknown code still tells the §7 line
            "paused-quota" => ToolTemplates.ResearchQuotaAsk(j.Error) is { } ask
                ? new JobReaction(Face: WorkState.Stopped, Card: true, Ask: ask)
                : new JobReaction(ToolTemplates.ResearchPaused, Face: WorkState.Stopped),
            "stopped" => new JobReaction(ToolTemplates.ResearchStopped, Face: WorkState.Stopped),
            _ => JobReaction.None,
        };
    }

    /// <summary>The face for the job running longest now (the engine asks on its timer); null when none runs.</summary>
    public WorkState? Face(DateTimeOffset now) =>
        _jobs.Values.Where(j => j.Since is not null).Select(j => j.Since!.Value).DefaultIfEmpty(DateTimeOffset.MaxValue).Min() is var first && first != DateTimeOffset.MaxValue
            ? FaceFor(first, now) : null;

    private static WorkState FaceFor(DateTimeOffset since, DateTimeOffset now) => now - since > LongAfter ? WorkState.Long : WorkState.Searching;
}
