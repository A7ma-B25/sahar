using System.Net;
using System.Text;

namespace Sahar.Core.Mind.Learn.Readers;

/// <summary>
/// 0.28: a web page as an article: the longest &lt;article&gt; or &lt;main&gt; (else the whole page), without scripts, menus,
/// headers, footers and forms; paragraphs stay apart. One linear pass, no regex.
/// </summary>
public static class ArticleText
{
    private const int Enough = 120;
    private static readonly HashSet<string> Dropped = new(StringComparer.OrdinalIgnoreCase)
        { "script", "style", "noscript", "nav", "header", "footer", "label", "textarea", "aside", "svg", "iframe", "template", "head", "button", "select" };
    private const int SmallForm = 2000;
    private const int NestedForms = 8;
    private static readonly HashSet<string> Raw = new(StringComparer.OrdinalIgnoreCase) { "script", "style", "noscript", "template" };
    private static readonly HashSet<string> Blocks = new(StringComparer.OrdinalIgnoreCase)
        { "p", "div", "section", "article", "main", "h1", "h2", "h3", "h4", "h5", "h6", "ul", "ol", "table", "blockquote", "pre", "hr", "body" };
    private static readonly HashSet<string> Lines = new(StringComparer.OrdinalIgnoreCase) { "br", "li", "tr", "dt", "dd" };

    public static (string Text, string? Title) From(string html)
    {
        var whole = new StringBuilder();
        var best = "";
        StringBuilder? inside = null;
        string insideTag = "";
        int depth = 0;
        int i = 0;
        void Add(string s)
        {
            whole.Append(s);
            inside?.Append(s);
        }
        void Close()
        {
            if (inside is not null && Tidy(inside) is var t && t.Length > best.Length) best = t;
            inside = null;
        }
        while (i < html.Length)
        {
            int lt = html.IndexOf('<', i);
            if (lt < 0) { Add(html[i..]); break; }
            if (lt > i) Add(html[i..lt]);
            if (string.CompareOrdinal(html, lt, "<!--", 0, 4) == 0)
            {
                int end = html.IndexOf("-->", lt + 4, StringComparison.Ordinal);
                if (end < 0) break;
                i = end + 3;
                continue;
            }
            char n = lt + 1 < html.Length ? html[lt + 1] : ' ';
            if (!(char.IsAsciiLetter(n) || n is '/' or '!' or '?')) { Add("&lt;"); i = lt + 1; continue; }
            int gt = TagEnd(html, lt + 1);
            if (gt < 0) break;
            bool closing = n == '/';
            string name = Name(html, lt + (closing ? 2 : 1), gt);
            i = gt + 1;
            if (!closing && Dropped.Contains(name) && html[gt - 1] != '/')
            {
                i = Skip(html, i, name);
                Add(" ");
                continue;
            }
            // a small form (a newsletter box) is not read; a form around the whole page is (old pages are built so)
            if (!closing && name.Equals("form", StringComparison.OrdinalIgnoreCase) && Skip(html, i, name, SmallForm) is var after && after - i < SmallForm)
            {
                i = after;
                Add(" ");
                continue;
            }
            if (name.Equals("article", StringComparison.OrdinalIgnoreCase) || name.Equals("main", StringComparison.OrdinalIgnoreCase))
            {
                if (!closing && inside is null)
                {
                    inside = new StringBuilder();
                    insideTag = name;
                    depth = 1;
                }
                else if (inside is not null && name.Equals(insideTag, StringComparison.OrdinalIgnoreCase) && (depth += closing ? -1 : 1) == 0) Close();
            }
            if (Blocks.Contains(name)) Add("\u0001\u0001");
            else if (Lines.Contains(name)) Add("\u0001");
            else if (name.Equals("td", StringComparison.OrdinalIgnoreCase) || name.Equals("th", StringComparison.OrdinalIgnoreCase)) Add(" ");
        }
        Close();
        var all = Tidy(whole);
        return (best.Count(char.IsLetter) >= Enough || best.Length * 2 > all.Length ? best : all, Title(html));
    }

    /// <summary>After an element that is not read: past its own close (nested ones of the same name counted). 0.32: a close that ends
    /// <paramref name="limit"/> or more away is the end of the page, and is not looked for (a page of open forms froze her); nor is one
    /// behind more than <see cref="NestedForms"/> open ones (a browser does not nest forms at all).</summary>
    private static int Skip(string s, int from, string name, int limit = int.MaxValue)
    {
        int depth = 1, i = from, end = limit < s.Length - from ? from + limit : s.Length;
        while (i < end)
        {
            int lt = s.IndexOf('<', i, end - i);
            if (lt < 0) return s.Length;
            bool closing = lt + 1 < s.Length && s[lt + 1] == '/';
            int at = lt + (closing ? 2 : 1);
            i = lt + 1;
            if (string.Compare(s, at, name, 0, name.Length, StringComparison.OrdinalIgnoreCase) != 0) continue;
            if (at + name.Length < s.Length && char.IsAsciiLetterOrDigit(s[at + name.Length])) continue;
            int gt = at < end ? s.IndexOf('>', at, end - at) : -1;
            if (gt < 0) return s.Length;
            if (closing)
            {
                if (--depth == 0) return gt + 1;
            }
            else if (!Raw.Contains(name) && ++depth > NestedForms && end < s.Length) return s.Length;
            i = gt + 1;
        }
        return s.Length;
    }

    private static string Tidy(StringBuilder raw)
    {
        var text = WebUtility.HtmlDecode(raw.ToString());
        var o = new StringBuilder(text.Length);
        int breaks = 0;
        bool space = false;
        foreach (var c in text)
        {
            if (c == '\u0001') { breaks++; continue; }
            if (char.IsWhiteSpace(c)) { space = true; continue; }
            if (o.Length > 0 && breaks > 0) o.Append(breaks > 1 ? "\n\n" : "\n");
            else if (o.Length > 0 && space) o.Append(' ');
            breaks = 0;
            space = false;
            o.Append(c);
        }
        return o.ToString();
    }

    private static string? Title(string s)
    {
        int t = s.IndexOf("<title", StringComparison.OrdinalIgnoreCase);
        int gt = t < 0 ? -1 : s.IndexOf('>', t);
        int end = gt < 0 ? -1 : s.IndexOf("</title", gt, StringComparison.OrdinalIgnoreCase);
        return end < 0 || end - gt > 1000 ? null : Skill.Line(WebUtility.HtmlDecode(s[(gt + 1)..end])) is { Length: > 0 } title ? title : null;
    }

    private static int TagEnd(string s, int from)
    {
        char q = '\0';
        for (int i = from; i < s.Length; i++)
        {
            char c = s[i];
            if (q != '\0')
            {
                if (c == q) q = '\0';
            }
            else if (c is '"' or '\'') q = c;
            else if (c == '>') return i;
        }
        return -1;
    }

    private static string Name(string s, int from, int end)
    {
        int i = from;
        while (i < end && (char.IsAsciiLetterOrDigit(s[i]) || s[i] == '-')) i++;
        return s[from..i];
    }
}
