using Sahar.Core.Mind.Protocol;

namespace Sahar.Core.Jobs;

/// <summary>
/// Task 18 ruling 3: a Ready job's result is never lost on a Mind restart — on the Mind's start and on «list», a Ready job's
/// <c>job-result</c> is sent again while the engine never confirmed it (fix round 2); the engine shows it quietly (no heart, no
/// voice), ignores one whose card is already in his chat (<see cref="ResearchCardData.InChat"/>), and confirms with «shown». Pure.
/// </summary>
public static class JobResults
{
    /// <summary>Fix round 2: only a research job's (2د: a team section is hidden) Ready result never shown (<see cref="Job.Shown"/>), not one whose line is still being written
    /// (<paramref name="writing"/>), marked <c>Op = "resend"</c> (shown quietly) with his question in <c>Text</c> (the card's
    /// «السؤال»; its line is the fixed head).</summary>
    public static IEnumerable<MindMsg> Resend(IEnumerable<Job> jobs, IReadOnlySet<string>? writing = null) =>
        jobs.Where(j => j.Type == JobRunner.Type && j.State == JobState.Ready && j.Verified is not null && !j.Shown && writing?.Contains(j.Id) != true).Select(j => new MindMsg
        {
            T = "job-result", Op = "resend", Id = j.Id, JobInfo = JobInfo.From(j), Data = JobWire.Result(j.Verified!), Text = j.Goal,
        });
}
