using System.Globalization;
using System.Text;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Text;

namespace Sahar.Core.Jobs;

/// <summary>
/// 0.27 «احفظ التقرير» (spec §5.5): the verified report as one Markdown file for <c>Documents\Sahar\بحث\</c>. Each source
/// carries its badge (<see cref="Badge"/>: ✔ verified, ⚠ unreachable, ✖ the quote is not on the page) next to its link and
/// its quote, word for word. Text that came from the web is data: one-line fields are kept on one line (a title cannot open a
/// heading or a list of its own), links are written as <c>&lt;url&gt;</c>, digits are Western (quotes and links untouched).
/// The file's name is the date and time only (<see cref="FileName"/>), never a title. Pure.
/// </summary>
public static class ReportMarkdown
{
    public const string Folder = "بحث";

    /// <summary>The badge a source shows on the card and in the file.</summary>
    public static string Badge(SourceCheck c) => c switch
    {
        SourceCheck.Verified => "✔ تأكدت",
        SourceCheck.Unreachable => "⚠ ما قدرت اتأكد",
        _ => "✖ الاقتباس مو بالصفحة",
    };

    /// <summary><c>yyyy-MM-dd HHmm.md</c> (local time): no title, no question.</summary>
    public static string FileName(DateTime local) => local.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture) + ".md";

    public static string From(VerifiedReport r, string goal)
    {
        var b = new StringBuilder();
        b.Append("# بحث سحر\n\n");
        b.Append("**السؤال:** ").Append(Line(goal)).Append("\n\n");
        var confirmed = r.Options.Count(o => o.Confirmed);
        b.Append(confirmed > 0 ? ToolTemplates.ResearchConfirmed : ToolTemplates.ResearchUnverified).Append(": ")
            .Append(confirmed.ToString(CultureInfo.InvariantCulture)).Append(" من ")
            .Append(r.Options.Count.ToString(CultureInfo.InvariantCulture)).Append(" خيارات إلها مصدر متأكدة منه.\n");
        foreach (var o in r.Options)
        {
            var opt = o.Option;
            b.Append("\n## ").Append(Line(opt.Id)).Append(": ").Append(Line(opt.Title)).Append(o.Confirmed ? " ✔" : " ⚠").Append("\n\n");
            if (Line(opt.Summary) is { Length: > 0 } summary) b.Append(summary).Append("\n\n");
            List("المزايا", opt.Pros, b);
            List("العيوب", opt.Cons, b);
            b.Append("**المصادر:**\n");
            for (var i = 0; i < opt.Sources.Count; i++)
            {
                var s = opt.Sources[i];
                var check = i < o.Checks.Count ? o.Checks[i] : SourceCheck.Unreachable;
                b.Append("- ").Append(Badge(check)).Append(": <").Append(Url(s.Url)).Append(">\n  > ").Append(Quote(s.Quote)).Append('\n');
            }
        }
        if (r.RecommendOption is { } rec)
            b.Append("\n## نصيحتي\n\nالخيار ").Append(Line(rec)).Append(r.RecommendWhy is { Length: > 0 } why ? ": " + Line(why) : "").Append('\n');
        if (r.Gaps.Count > 0)
        {
            b.Append("\n## شو ناقص\n\n");
            foreach (var g in r.Gaps) b.Append("- ").Append(Line(g)).Append('\n');
        }
        return b.ToString();
    }

    private static void List(string title, IReadOnlyList<string> items, StringBuilder b)
    {
        if (items.Count == 0) return;
        b.Append("**").Append(title).Append(":**\n");
        foreach (var x in items) b.Append("- ").Append(Line(x)).Append('\n');
        b.Append('\n');
    }

    /// <summary>Web text on one line: line breaks and control characters become spaces, Western digits.</summary>
    internal static string Line(string? s) =>
        Digits.Shown(string.Join(' ', (s ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(w => new string(w.Where(c => !char.IsControl(c)).ToArray()))));

    /// <summary>The quote word for word (its digits too), on one line.</summary>
    private static string Quote(string s) => string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>A link cannot close its own angle brackets.</summary>
    private static string Url(string s) => s.Replace("<", "%3C", StringComparison.Ordinal).Replace(">", "%3E", StringComparison.Ordinal).Replace(" ", "%20", StringComparison.Ordinal);
}
