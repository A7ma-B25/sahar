using System.Globalization;
using Sahar.Core.Activities;
using Sahar.Core.Mind.Log;

namespace Sahar.Core.Mind.Tools;

/// <summary>2ج spec §6ب.2: clock.now and day.summary — facts from the clock and her action log, never invented.</summary>
public static class DayTools
{
    public const string NothingToday = "ما صار شي مسجّل اليوم.";
    private static readonly string[] Days = ["الأحد", "التنين", "التلاتا", "الأربعا", "الخميس", "الجمعة", "السبت"];

    public static ToolOutcome Clock(DateTimeOffset now)
    {
        var part = now.Hour switch { < 4 => "بالليل", < 12 => "الصبح", < 15 => "الضهر", < 18 => "العصر", < 22 => "المسا", _ => "بالليل" };
        var data = string.Create(CultureInfo.InvariantCulture,
            $$"""{"local":"{{now:yyyy-MM-ddTHH:mm}}","day":"{{now.DayOfWeek.ToString()[..3].ToLowerInvariant()}}"}""");
        return new(true, $"الساعة {ActivityText.Clock(now)} {part}، {Days[(int)now.DayOfWeek]}", data);
    }

    /// <summary>What she really did today (done, or he said yes), her own logged lines; at most the last 20.</summary>
    public static ToolOutcome Day(IActionLog log, DateTimeOffset now)
    {
        var done = log.Day(DateOnly.FromDateTime(now.ToLocalTime().DateTime))
            .Where(e => !OwnDecisions.Is(e) && e.Outcome is ActionOutcome.Done or ActionOutcome.AskedYes)
            .TakeLast(20).Select(e => "- " + e.Summary).ToList();
        return new(true, done.Count == 0 ? NothingToday : ActionLogView.DoneLine(done.Count) + ":\n" + string.Join("\n", done));
    }
}
