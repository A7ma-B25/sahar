using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Sahar.Core.Jobs;

namespace Sahar.Core.Link;

/// <summary>
/// 0.27 Task 20 (spec §15 «الباب»): the text of <c>sahar_jobs</c> — one line per job from <see cref="JobInfo"/> (states, counts,
/// codes), newest first, under a head saying whether her mind is up and has listed its jobs (an empty answer is then known, not
/// a guess). His question never comes here (JobInfo has no text field); as defence in depth every string must look like a code
/// (an id, a state, a brain, an error code) or it reads «other». Pure.
/// </summary>
public static partial class LinkJobs
{
    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,31}$", RegexOptions.CultureInvariant)]
    private static partial Regex CodeShape();

    public static string Text(IReadOnlyList<JobInfo> jobs, bool mindUp, bool listed)
    {
        var b = new StringBuilder();
        b.Append(CultureInfo.InvariantCulture, $"jobs: {jobs.Count} (mind={(mindUp ? "up" : "asleep")} listed={(listed ? "true" : "false")})");
        foreach (var j in jobs)
            b.Append(CultureInfo.InvariantCulture,
                $"\n{Code(j.Id)} state={Code(j.State)} brain={Code(j.Brain)} steps={j.Steps} used={j.Used} reserved={j.Reserved} minutes={j.Minutes} confirmed={j.Confirmed}/{j.Options} error={Code(j.Error)}");
        return b.ToString();
    }

    private static string Code(string? v) => v is null ? "-" : CodeShape().IsMatch(v) ? v : "other";
}
