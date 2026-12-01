using System.Net;
using System.Text;

namespace Sahar.Core.Jobs;

/// <summary>
/// HTML to plain text for the quote check (spec §9). One linear pass (no regex, so no backtracking blow-up on a 2 MiB page):
/// drops script/style/noscript blocks and comments, replaces tags by a space (inline tags by nothing, so a word split by
/// &lt;b&gt; stays whole), then decodes entities and collapses whitespace.
/// </summary>
public static class HtmlText
{
    private static readonly HashSet<string> Blocks = new(StringComparer.OrdinalIgnoreCase) { "script", "style", "noscript" };
    private static readonly HashSet<string> Inline = new(StringComparer.OrdinalIgnoreCase)
        { "a", "b", "i", "u", "em", "strong", "span", "font", "mark", "small", "sub", "sup", "code", "abbr", "cite", "q", "s" };

    public static string From(string html)
    {
        var sb = new StringBuilder(html.Length);
        var i = 0;
        while (i < html.Length)
        {
            var lt = html.IndexOf('<', i);
            if (lt < 0) { sb.Append(html, i, html.Length - i); break; }
            sb.Append(html, i, lt - i);
            if (string.CompareOrdinal(html, lt, "<!--", 0, 4) == 0)
            {
                var end = html.IndexOf("-->", lt + 4, StringComparison.Ordinal);
                if (end < 0) break;
                i = end + 3;
                continue;
            }
            var n = lt + 1 < html.Length ? html[lt + 1] : ' ';
            if (!(char.IsAsciiLetter(n) || n is '/' or '!' or '?')) { sb.Append('<'); i = lt + 1; continue; } // "a < b" is text
            var close = TagEnd(html, lt + 1);
            if (close < 0) break;
            var name = TagName(html, lt + 1, close);
            i = close + 1;
            if (html[lt + 1] != '/' && Blocks.Contains(name))
            {
                var endTag = html.IndexOf("</" + name, i, StringComparison.OrdinalIgnoreCase);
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

    /// <summary>Index of the '>' that ends the tag starting after '&lt;', skipping quoted attribute values; -1 if none.</summary>
    private static int TagEnd(string s, int from)
    {
        char q = '\0';
        for (var i = from; i < s.Length; i++)
        {
            var c = s[i];
            if (q != '\0') { if (c == q) q = '\0'; }
            else if (c is '"' or '\'') q = c;
            else if (c == '>') return i;
        }
        return -1;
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
