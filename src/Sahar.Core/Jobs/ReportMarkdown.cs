using System.Globalization;
using System.Text;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Text;

namespace Sahar.Core.Jobs;

/// <summary>
/// 0.27 «احفظ التقرير» (spec §5.5): the verified report as one Markdown file for <c>Documents\Sahar\بحث\</c>. Each source
/// carries its badge (<see cref="Badge"/>: ✔ verified, ⚠ unreachable, ✖ the quote is not on the page) next to its link and
/// its quote, word for word. Text that came from the web is data: one-line fields are kept on one line (a title cannot open a
/// heading or a list of its own), sources are written as <c>[host](url)</c> (<see cref="Link"/>), digits are Western (quotes and links untouched).
/// The file's name is the date and time only (<see cref="FileName"/>), never a title. Pure.
/// </summary>
public static partial class ReportMarkdown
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
        b.Append($"# بحث {HerName.Plain}\n\n");
        b.Append("**السؤال:** ").Append(Md(goal)).Append("\n\n");
        var confirmed = r.Options.Count(o => o.Confirmed);
        b.Append(confirmed > 0 ? ToolTemplates.ResearchConfirmed : ToolTemplates.ResearchUnverified).Append(": ")
            .Append(confirmed.ToString(CultureInfo.InvariantCulture)).Append(" من ")
            .Append(r.Options.Count.ToString(CultureInfo.InvariantCulture)).Append(" خيارات إلها مصدر متأكدة منه.\n");
        foreach (var o in r.Options)
        {
            var opt = o.Option;
            b.Append("\n## ").Append(Md(opt.Id)).Append(": ").Append(Md(opt.Title)).Append(o.Confirmed ? " ✔" : " ⚠").Append("\n\n");
            if (Md(opt.Summary) is { Length: > 0 } summary) b.Append(summary).Append("\n\n");
            List("المزايا", opt.Pros, b);
            List("العيوب", opt.Cons, b);
            b.Append("**المصادر:**\n");
            for (var i = 0; i < opt.Sources.Count; i++)
            {
                var s = opt.Sources[i];
                var check = i < o.Checks.Count ? o.Checks[i] : SourceCheck.Unreachable;
                b.Append("- ").Append(Badge(check)).Append(": ").Append(Link(s.Url)).Append("\n  > ").Append(Quote(s.Quote)).Append('\n');
            }
        }
        if (r.RecommendOption is { } rec)
            b.Append("\n## نصيحتي\n\nالخيار ").Append(Md(rec)).Append(r.RecommendWhy is { Length: > 0 } why ? ": " + Md(why) : "").Append('\n');
        if (r.Gaps.Count > 0)
        {
            b.Append("\n## شو ناقص\n\n");
            foreach (var g in r.Gaps) b.Append("- ").Append(Md(g)).Append('\n');
        }
        return b.ToString();
    }

    private static void List(string title, IReadOnlyList<string> items, StringBuilder b)
    {
        if (items.Count == 0) return;
        b.Append("**").Append(title).Append(":**\n");
        foreach (var x in items) b.Append("- ").Append(Md(x)).Append('\n');
        b.Append('\n');
    }

    /// <summary>Web text on one line: line breaks and control characters become spaces, Western digits.</summary>
    internal static string Line(string? s) =>
        Digits.Shown(string.Join(' ', (s ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(w => new string(w.Where(c => !char.IsControl(c)).ToArray()))));

    /// <summary>The quote word for word (its digits too), on one line; <c>&lt;</c> written as <c>&amp;lt;</c> and a link's brackets
    /// escaped (<see cref="NoLink"/>; it still reads the same).</summary>
    private static string Quote(string s) => NoLink(string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).Replace("<", "&lt;", StringComparison.Ordinal));

    /// <summary>Final fix wave M5: web text cannot make a link (or an image) in the file — every <c>[</c> and a bare <c>](</c> are
    /// backslash-escaped; Markdown still shows them as written.</summary>
    internal static string NoLink(string s) => s.Replace("[", "\\[", StringComparison.Ordinal).Replace("](", "]\\(", StringComparison.Ordinal);

    /// <summary>Fix round 1 (minor 8): web text in the file cannot start a heading, a list, a quote or a numbered item of its own,
    /// and cannot open a tag: one line (<see cref="Line"/>), a leading <c># - &gt; * +</c> or <c>1.</c> escaped, <c>&lt;</c> as <c>&amp;lt;</c>;
    /// nor a link (<see cref="NoLink"/>, final fix wave M5).</summary>
    internal static string Md(string? s)
    {
        var t = NoLink(Line(s).Replace("<", "&lt;", StringComparison.Ordinal));
        if (t.Length > 0 && t[0] is '#' or '-' or '>' or '*' or '+') return "\\" + t;
        return LeadingNumber().Replace(t, "$1\\.", 1);
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"^(\d+)\.")] private static partial System.Text.RegularExpressions.Regex LeadingNumber();

    /// <summary>Bug 12: a source is written <c>[host](url)</c> (host without <c>www.</c>). Only an absolute http/https URL becomes a link;
    /// anything else stays escaped plain text. In the link the URL is re-escaped (<c>AbsoluteUri</c>, then <c>( ) [ ] &lt; &gt;</c> as %XX),
    /// so it cannot close its own parentheses.</summary>
    public static string Link(string url)
    {
        var src = (url ?? "").Trim();
        if (src.StartsWith("www.", StringComparison.OrdinalIgnoreCase)) src = "https://" + src;   // no scheme: GFM would auto-link it back
        if (!Uri.TryCreate(src, UriKind.Absolute, out var u) || u.Scheme is not ("http" or "https") || u.Host.Length == 0)
            return NoLink(Url(Line(url)));
        var host = u.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? u.Host[4..] : u.Host;
        var target = u.AbsoluteUri.Replace("(", "%28", StringComparison.Ordinal).Replace(")", "%29", StringComparison.Ordinal)
            .Replace("[", "%5B", StringComparison.Ordinal).Replace("]", "%5D", StringComparison.Ordinal);
        return "[" + host.Replace("[", "%5B", StringComparison.Ordinal).Replace("]", "%5D", StringComparison.Ordinal) + "](" + Url(target) + ")";
    }

    /// <summary>A link cannot close its own angle brackets.</summary>
    private static string Url(string s) => s.Replace("<", "%3C", StringComparison.Ordinal).Replace(">", "%3E", StringComparison.Ordinal).Replace(" ", "%20", StringComparison.Ordinal);
}
