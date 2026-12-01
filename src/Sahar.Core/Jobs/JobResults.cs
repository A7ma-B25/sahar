using Sahar.Core.Mind.Protocol;

namespace Sahar.Core.Jobs;

/// <summary>
/// Task 18 ruling 3: a Ready job's result is never lost on a Mind restart — on the Mind's start and on «list», each Ready job's
/// <c>job-result</c> is sent again (with the fixed line: her brain is not asked twice); the engine ignores one whose card is
/// already in his chat (<see cref="ResearchCardData.InChat"/>). Pure.
/// </summary>
public static class JobResults
{
    public static IEnumerable<MindMsg> Resend(IEnumerable<Job> jobs) =>
        jobs.Where(j => j.State == JobState.Ready && j.Verified is not null).Select(j => new MindMsg
        {
            T = "job-result", Id = j.Id, JobInfo = JobInfo.From(j), Data = JobWire.Result(j.Verified!), Text = ResearchLine.Fallback(j.Verified!),
        });
}
