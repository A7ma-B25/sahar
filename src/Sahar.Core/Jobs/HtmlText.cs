using System.Net;
using System.Text;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Jobs;

/// <summary>
/// HTML to plain text for the quote check (spec §9). One linear pass (no regex, so no backtracking blow-up on a 2 MiB page):
/// drops script/style/noscript blocks and comments, replaces tags by a space (inline tags by nothing, so a word split by
/// &lt;b&gt; stays whole), then decodes entities and collapses whitespace. 0.32: what the page hides (<see cref="HtmlHidden"/>) and
/// letters nobody can see (<see cref="ToolOutput.Visible"/>) are not read.
/// </summary>
public static class HtmlText
{
    private static readonly HashSet<string> Blocks = new(StringComparer.OrdinalIgnoreCase) { "script", "style", "noscript" };
    private static readonly HashSet<string> Inline = new(StringComparer.OrdinalIgnoreCase)
        { "a", "b", "i", "u", "em", "strong", "span", "font", "mark", "small", "sub", "sup", "code", "abbr", "cite", "q", "s" };

    public static string From(string html) => ToolOutput.Visible(WithInvisible(html));

    /// <summary>The page's text as <see cref="From"/> makes it, but before the unseen letters are dropped (the security scan counts them).</summary>
    public static string WithInvisible(string html)
    {
        var sb = new StringBuilder(html.Length);
        var hidden = HtmlHidden.Ranges(html);
        int i = 0, h = 0;
        while ((i = HtmlHidden.Past(hidden, ref h, i)) < html.Length)
        {
            var lt = html.IndexOf('<', i);
            if (lt < 0) { sb.Append(html, i, html.Length - i); break; }
            sb.Append(html, i, lt - i);
            i = HtmlHidden.Past(hidden, ref h, lt);
            if (i > lt)
            {
                if (!Inline.Contains(TagName(html, lt + 1, i))) sb.Append(' ');
                continue;
            }
            if (string.CompareOrdinal(html, lt, "<!--", 0, 4) == 0)
            {
                i = HtmlHidden.CommentEnd(html, lt);
                if (i < 0) break;
                continue;
            }
            var n = lt + 1 < html.Length ? html[lt + 1] : ' ';
            if (!(char.IsAsciiLetter(n) || n is '/' or '!' or '?')) { sb.Append('<'); i = lt + 1; continue; } // "a < b" is text
            var close = HtmlHidden.TagEnd(html, lt + 1);
            if (close < 0) break;
            var name = TagName(html, lt + 1, close);
            i = close + 1;
            if (html[lt + 1] != '/' && Blocks.Contains(name))
            {
                var endTag = HtmlHidden.RawEnd(html, i, name);
                if (endTag < 0) break;
                var gt = html.IndexOf('>', endTag);
                i = gt < 0 ? html.Length : gt + 1;
                sb.Append(' ');
                continue;
            }
            if (!Inline.Contains(name)) sb.Append(' ');
        }

        var text = WebUtility.HtmlDecode(sb.ToString());
        var o = new StringBuilder(text.Length);
        var space = false;
        foreach (var c in text)
        {
            if (char.IsWhiteSpace(c)) { space = o.Length > 0; continue; }
            if (space) { o.Append(' '); space = false; }
            o.Append(c);
        }
        return o.ToString();
    }

    private static string TagName(string s, int from, int end)
    {
        var i = from;
        if (i < end && s[i] == '/') i++;
        var start = i;
        while (i < end && (char.IsAsciiLetterOrDigit(s[i]))) i++;
        return s.Substring(start, i - start);
    }
}
