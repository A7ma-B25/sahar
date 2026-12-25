namespace Sahar.Core.Jobs;

/// <summary>Where a job is (spec §5.2). Legal moves: <see cref="JobLedger.IsLegal"/>.</summary>
public enum JobState { Queued, Running, Verifying, Ready, Decided, Failed, Stopped, PausedQuota }

/// <summary>Which brain does the research: Hermes online, Hermes on the local relay (spec §5.2), or her own local brain without
/// Hermes (0.32). Stored as a number: a new one goes last.</summary>
public enum JobBrain { Online, Local, Inside }

/// <summary>
/// Propose-then-commit (lesson 15-15): what the job will do, shown before he agrees. For research: reads from the web
/// («قراية من الويب»), from his question («سؤاله»), touches nothing on his device («ولا شي على جهازه»), the worst case is a
/// wrong report («تقرير غلط»), and nothing to roll back («ما في»).
/// </summary>
public sealed record JobProposal(string Intent, string Source, string Touches, string WorstCase, string Rollback)
{
    public static JobProposal Research { get; } = new("قراية من الويب", "سؤاله", "ولا شي على جهازه", "تقرير غلط", "ما في");
}

/// <summary>
/// A delegated job as a contract (lesson 14-45): one goal, proof (<see cref="Report"/> then <see cref="Verified"/>),
/// hand-off (<see cref="Choice"/>). <see cref="Reserved"/>/<see cref="Used"/> count Hermes budget units, <see cref="Steps"/> the tool steps seen
/// in the current attempt. <see cref="Raw"/> (0.27 Task 17): Hermes' own text when no valid report came even after the one repair turn
/// (spec §5.3: shown marked «ما قدرت اتأكد»); his words and Hermes' text are never logged. <see cref="QuotaRetries"/> (Task 17 review):
/// how many of the attempts were only a spent quota moving on (a new key, not one of the 3 real tries; spec §7, §7.1).
/// <see cref="Shown"/> (Task 18 fix round 2): the engine put the result card in his chat (its «shown» op); a Ready result is
/// re-sent after a restart only while this is false. <see cref="FinishRunId"/> (final fix wave M4): the «اكتب يلي عندك» run of the
/// current attempt, written before it is watched, so a restart asks that run again instead of starting a whole new attempt.
/// <see cref="Rechecks"/>/<see cref="CheckedAt"/> (0.28): how often its unreachable pages were asked again, and when they last were.
/// <see cref="NotBefore"/> (0.32): a waiting job is not tried again before this; null: any time.
/// <see cref="Staff"/> (2د): a <c>team</c> job's staff member (<see cref="Sahar.Core.Teams.StaffRegistry"/>); 0 for research.
/// </summary>
public sealed record Job(string Id, string Type, string Goal, int Minutes, int Attempt, JobState State, JobBrain? Brain,
    string? RunId, string? SessionId, int Reserved, int Used, int Steps, DateTimeOffset Created, DateTimeOffset? Started,
    string? Error, JobProposal Proposal, ResearchReport? Report, VerifiedReport? Verified, string? Choice, string? Raw = null, int QuotaRetries = 0,
    bool Shown = false, string? FinishRunId = null, int Rechecks = 0, DateTimeOffset? CheckedAt = null, DateTimeOffset? NotBefore = null,
    bool QuotaOut = false, int Staff = 0,
    bool OnlineOk = false,   // 25/12: under «محلي فقط» he was asked and said yes: this question may go to the online brain
    bool Alone = false)      // 25/12: refused (429) while others ran beside it: from now on it runs alone
{
    /// <summary>Sent as the <c>Idempotency-Key</c> header (lesson 15-16): a new attempt is a new key.</summary>
    public string IdempotencyKey => $"sahar-{Id}-{Attempt}";
}
