using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Security;

namespace Sahar.Core.Teams;

/// <summary>
/// 2د spec §4.3 step 7: the team report as one RTL HTML page for <c>Documents\Sahar\بحث\</c>. Every page goes through one shell
/// (<see cref="Page"/>): a CSP that fetches nothing and runs nothing, inline style only. Every text is HTML-encoded, so web text
/// stays text; a source is a link only when it is an absolute https URL, shown as its host; <c>[n]</c> links to <c>#s{n}</c>.
/// The file's name is the date and time only (<see cref="FileName"/>). Pure.
/// </summary>
public static partial class TeamHtml
{
    public const string Folder = ReportMarkdown.Folder;
    public const string MeetingFolder = "اجتماعات";

    /// <summary><c>yyyy-MM-dd HHmm.html</c> (local time): no title, no question.</summary>
    public static string FileName(DateTime local) => local.ToString("yyyy-MM-dd HHmm", CultureInfo.InvariantCulture) + ".html";

    /// <summary>Only a name <see cref="ReportFiles.Write"/> could have made: no folder, no other extension.</summary>
    public static bool SafeName(string? name) => name is not null && Name().IsMatch(name);

    /// <summary>Task 9: the full path of a report to open — only a <see cref="SafeName"/> that resolves under <c>root\بحث\</c>; else null.</summary>
    public static string? ReportPath(string root, string? name)
    {
        if (!SafeName(name)) return null;
        var folder = Path.GetFullPath(Path.Combine(root, Folder)) + Path.DirectorySeparatorChar;
        var path = Path.GetFullPath(Path.Combine(folder, name!));
        return path.StartsWith(folder, StringComparison.OrdinalIgnoreCase) ? path : null;
    }

    [GeneratedRegex(@"^[0-9]{4}-[0-9]{2}-[0-9]{2} [0-9]{4}( \([0-9]{1,2}\))?\.html\z", RegexOptions.CultureInvariant)] private static partial Regex Name();

    public static string Report(TeamReport r, string question, DateTime local)
    {
        return Written(r, "تقرير قسم البحث", "السؤال", question, local);
    }

    /// <summary>«القلب»: what the seven made, through the same shell; the table right after the summary. With a table the researcher's own sentences are
    /// not said again under it (28/12: a wall of formal Arabic called «قسم»); every quote still stands among the sources.</summary>
    public static string Core(TeamReport r, string title, string job, DateTime local) => Written(r is { Composed: true, Table: not null } ? r with { Sections = [] } : r, title, "طلبك", job, local);

    private static string Written(TeamReport r, string title, string asked, string question, DateTime local)
    {
        var b = new StringBuilder();
        b.Append("<h1>").Append(E(title)).Append("</h1>\n<p class=\"q\"><b>").Append(asked).Append(":</b> ").Append(E(question)).Append("</p>\n<p class=\"d\">")
            .Append(E(local.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture))).Append("</p>\n");
        b.Append("<h2>الملخص</h2>\n<ul>\n");
        foreach (var s in r.Summary) b.Append("<li>").Append(Said(s)).Append("</li>\n");
        b.Append("</ul>\n");
        if (r.Table is { } t)
        {
            b.Append("<h2>المقارنة</h2>\n<table>\n<tr><th></th>");
            foreach (var name in t.Columns) b.Append("<th>").Append(E(name)).Append("</th>");
            b.Append("</tr>\n");
            foreach (var row in t.Rows)
            {
                b.Append("<tr><th>").Append(Said(row.Name)).Append("</th>");
                foreach (var cell in row.Cells) b.Append(cell is null ? "<td class=\"no\">ما لقينا" : "<td>" + Said(cell)).Append("</td>");
                b.Append("</tr>\n");
            }
            b.Append("</table>\n");
        }
        foreach (var sec in r.Sections)
        {
            b.Append("<h2>").Append(E(sec.Title)).Append("</h2>\n<p>");
            if (sec.Intro is { } intro) b.Append(E(intro)).Append(' ');
            b.Append(string.Join(" ", sec.Sentences.Select(Said))).Append("</p>\n");
        }
        if (r.Conclusion is { } c) b.Append("<h2>الخلاصة</h2>\n<p>").Append(Said(c)).Append("</p>\n");
        if (r.Missing.Count > 0)
        {
            b.Append("<h2>الناقص</h2>\n<ul>\n");
            foreach (var m in r.Missing) b.Append("<li>").Append(E(m)).Append("</li>\n");
            b.Append("</ul>\n");
        }
        if (r.Sources.Count > 0)
        {
            b.Append("<h2>المصادر</h2>\n<ul class=\"refs\">\n");
            foreach (var s in r.Sources)
                b.Append("<li id=\"s").Append(s.N.ToString(CultureInfo.InvariantCulture)).Append("\"><b>[").Append(s.N.ToString(CultureInfo.InvariantCulture))
                    .Append("]</b> ").Append(Link(s.Url)).Append("<blockquote>").Append(E(s.Quote)).Append("</blockquote></li>\n");
            b.Append("</ul>\n");
        }
        if (r.Unchecked.Count > 0)
        {
            b.Append("<h2>مصادر ما قدرت اتأكد منها</h2>\n<ul>\n");
            foreach (var u in r.Unchecked) b.Append("<li>").Append(E(ReportMarkdown.Badge(u.Check))).Append(": ").Append(Link(u.Url)).Append("</li>\n");
            b.Append("</ul>\n");
        }
        return Page(title, b.ToString());
    }

    /// <summary>2د spec §4.6: the meeting's page through the same shell: the research numbers and summary (both absent without Hermes),
    /// the security week (2هـ-1: always there; numbers only, each against last week) and the suggestions. Every text is encoded.</summary>
    public static string Meeting(MeetingFacts? research, SecurityWeek? week, SecurityWeek? lastWeek, string? summary, IReadOnlyList<string> suggestions, DateTime local,
        IReadOnlyList<TidyFinding>? tidy = null)
    {
        var inv = CultureInfo.InvariantCulture;
        var b = new StringBuilder();
        b.Append("<h1>تقرير اجتماع القادة</h1>\n<p class=\"d\">").Append(E(local.ToString("yyyy-MM-dd HH:mm", inv))).Append("</p>\n");
        if (research is { } x)
        {
            b.Append("<h2>الأرقام</h2>\n<ul>\n<li>").Append(x.Score is { } s
                ? "آخر علامة: " + E(s.Score.ToString(inv)) + "/10 بتاريخ " + E(s.At.ToString("yyyy-MM-dd", inv)) + (s.Failed.Count > 0 ? " (فشل: " + E(string.Join(" ", s.Failed)) + ")" : "")
                : "ما في علامة لسا").Append("</li>\n<li>آخر 7 أيام: خلص ").Append(x.Done.ToString(inv)).Append("، فشل ").Append(x.Failed.ToString(inv));
            if (x.Codes.Count > 0) b.Append(" (").Append(E(string.Join(" ", x.Codes))).Append(')');
            b.Append("</li>\n<li>التصحيحات: ").Append(x.Corrections.Count.ToString(inv)).Append("</li>\n</ul>\n");
        }
        if (summary is not null) b.Append("<h2>الملخص</h2>\n<p>").Append(E(summary)).Append("</p>\n");
        b.Append("<h2>الأمن</h2>\n");
        if (week is null) b.Append("<p>").Append(E(SecurityWeek.Line(null))).Append("</p>\n");
        else
        {
            b.Append("<ul>\n");
            foreach (var (label, of) in SecurityRows)
            {
                b.Append("<li>").Append(label).Append(": ").Append(of(week).ToString(inv));
                if (lastWeek is not null) b.Append(" (الأسبوع الماضي: ").Append(of(lastWeek).ToString(inv)).Append(')');
                b.Append("</li>\n");
            }
            b.Append("</ul>\n");
        }
        if (tidy is not null)   // 2هـ-2: the memory department's section, only when it works; numbers only, never a word of his memory
        {
            b.Append("<h2>الذاكرة</h2>\n<p>").Append(E(tidy.Count == 0 ? MemoryLines.WeekNone : MemoryLines.WeekAsked(tidy.Count))).Append("</p>\n");
            if (tidy.Count > 0)
                b.Append("<ul>\n<li>مكرّرات: ").Append(tidy.Count(f => f.Kind == TidyKind.Dup).ToString(inv))
                    .Append("</li>\n<li>متناقضات: ").Append(tidy.Count(f => f.Kind == TidyKind.Contra).ToString(inv))
                    .Append("</li>\n<li>قديمة: ").Append(tidy.Count(f => f.Kind == TidyKind.Stale).ToString(inv)).Append("</li>\n</ul>\n");
        }
        if (suggestions.Count > 0)
        {
            b.Append("<h2>الاقتراحات</h2>\n<ul>\n");
            foreach (var q in suggestions) b.Append("<li>").Append(E(q)).Append("</li>\n");
            b.Append("</ul>\n");
        }
        return Page("تقرير اجتماع القادة", b.ToString());
    }

    /// <summary>The security rows: a fixed label and the week's number — never a word of any scanned text (it is not in <see cref="SecurityWeek"/>).</summary>
    private static readonly (string Label, Func<SecurityWeek, int> Of)[] SecurityRows =
    [
        ("نصوص انفحصت", w => w.Scanned), ("منها فيها شي مدسوس", w => w.Flagged), ("حروف مخفية", w => w.Hidden), ("حروف مموّهة", w => w.Lookalike),
        ("أوامر", w => w.Order), ("موافقة مزيّفة", w => w.FakeApproval), ("اسم أداة", w => w.ToolName),
        ("المرات اللي الحارس سألك فيها", w => w.Asked), ("حكم الفحص التاني بإي", w => w.JudgedYes),
    ];

    /// <summary>The one shell every page uses (ruling P11): RTL, UTF-8, a CSP that allows inline style and nothing else.</summary>
    private static string Page(string title, string body) =>
        "<!DOCTYPE html>\n<html lang=\"ar\" dir=\"rtl\">\n<head>\n<meta charset=\"utf-8\">\n" +
        "<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'\">\n" +
        "<title>" + E(title) + "</title>\n<style>\n" + Style + "</style>\n</head>\n<body>\n" + body + "</body>\n</html>\n";

    private const string Style =
        "body{font-family:'Segoe UI',Tahoma,sans-serif;max-width:46rem;margin:2rem auto;padding:0 1rem;line-height:1.8;color:#222;background:#fdfcfa}\n" +
        "h1{font-size:1.5rem}h2{font-size:1.2rem;margin-top:2rem;border-bottom:1px solid #ddd}\n" +
        "table{border-collapse:collapse;width:100%}th,td{border:1px solid #ddd;padding:.4rem .6rem;text-align:right;vertical-align:top}.no{color:#999}\n" +
        ".q{font-size:1.1rem}.d{color:#777}a{color:#1a5fb4}ul.refs{list-style:none;padding:0}\n" +
        "blockquote{margin:.3rem 1.5rem;color:#555;border-right:3px solid #ccc;padding-right:.7rem}\n";

    /// <summary>A sentence and its engine-placed numbers, each a link to its source.</summary>
    private static string Said(TeamSentence s) =>
        E(s.Text) + string.Concat(s.Cites.Select(n =>
        {
            var k = n.ToString(CultureInfo.InvariantCulture);
            return " <a href=\"#s" + k + "\">[" + k + "]</a>";
        }));

    /// <summary>An absolute https URL as a link showing its host (no <c>www.</c>); anything else as encoded text.</summary>
    private static string Link(string url)
    {
        if (!Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps || u.Host.Length == 0) return E(url);
        var host = u.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? u.Host[4..] : u.Host;
        return "<a href=\"" + E(u.AbsoluteUri) + "\" rel=\"noreferrer\">" + E(host) + "</a>";
    }

    private static string E(string? s) => WebUtility.HtmlEncode(s ?? "");
}
