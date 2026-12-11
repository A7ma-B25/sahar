using System.Globalization;

namespace Sahar.Core.Security;

/// <summary>2هـ-1 spec §4.4: the seven days ending at a day, summed; and whether this week is far above the four before.</summary>
public sealed record SecurityWeek(int Scanned, int Flagged, int Hidden, int Lookalike, int Order, int FakeApproval, int ToolName,
    int Asked, int JudgedYes)
{
    public const string SpikeQuestion = "هالأسبوع انلقطت محاولات أكتر من العادة. بتحب نشوف شو مصدرها؟";

    public static SecurityWeek Of(IReadOnlyList<SecurityDay> days, DateOnly end)
    {
        var w = days.Where(d => d.Day >= end.AddDays(-6) && d.Day <= end).ToList();
        return new(w.Sum(d => d.Scanned), w.Sum(d => d.Flagged), w.Sum(d => d.Hidden), w.Sum(d => d.Lookalike), w.Sum(d => d.Order),
            w.Sum(d => d.FakeApproval), w.Sum(d => d.ToolName), w.Sum(d => d.Asked), w.Sum(d => d.JudgedYes));
    }

    /// <summary>This week's flagged ≥ 5 and ≥ twice the mean of the four weeks before (days not in the file count 0).</summary>
    public static bool Spike(IReadOnlyList<SecurityDay> days, DateOnly end)
    {
        int now = Of(days, end).Flagged;
        double mean = days.Where(d => d.Day >= end.AddDays(-34) && d.Day <= end.AddDays(-7)).Sum(d => d.Flagged) / 4.0;
        return now >= 5 && now >= 2 * mean;
    }

    /// <summary>What <c>security.week</c> says: null days (the tally was unreadable) says so.</summary>
    public static string Answer(IReadOnlyList<SecurityDay>? days, DateOnly today) => Line(days is null ? null : Of(days, today));

    public static string Line(SecurityWeek? w)
    {
        if (w is null) return "هلق ما قدرت اقرا أرقام الأمن.";
        if (w.Scanned == 0) return "هالأسبوع ما وصلني شي من برّا لأفحصو.";
        var n = w.Scanned.ToString(CultureInfo.InvariantCulture);
        if (w.Flagged == 0) return $"هالأسبوع فحصت {n} نص من برّا، وما لقيت شي مدسوس.";
        return $"هالأسبوع فحصت {n} نص من برّا، و{w.Flagged.ToString(CultureInfo.InvariantCulture)} منهن كان فيهن شي مدسوس، " + w.Asked switch
        {
            0 => "والحارس ما احتاج كبستك.",
            1 => "والحارس طلب كبستك مرة وحدة.",
            2 => "والحارس طلب كبستك مرتين.",
            var a => $"والحارس طلب كبستك {a.ToString(CultureInfo.InvariantCulture)} مرات.",
        };
    }
}
