using System.Net;
using System.Text;

namespace Sahar.Core.Jobs;

/// <summary>
/// 0.32: what a page hides from his eyes (the hidden attribute, aria-hidden, an inline style, &lt;template&gt;) is not read. Both page
/// readers find the end of a tag, a comment and a hidden element here, as a browser does: a quote counts only after "=", so a tag
/// cannot end in one place for her and in another for him. Every walk goes forward only (no regex). Not seen: a CSS class, a CSS
/// escape, a colour, text moved off the screen.
/// </summary>
internal static class HtmlHidden
{
    private static readonly HashSet<string> Void = new(StringComparer.OrdinalIgnoreCase)
        { "area", "base", "br", "col", "embed", "hr", "img", "input", "link", "meta", "param", "source", "track", "wbr" };
    /// <summary>The only tags that "/&gt;" really closes: a browser reads &lt;div hidden/&gt; as an open tag.</summary>
    private static readonly HashSet<string> Drawing = new(StringComparer.OrdinalIgnoreCase)
        { "svg", "math", "g", "path", "use", "circle", "ellipse", "rect", "line", "polyline", "polygon", "image", "stop", "animate", "defs", "symbol", "text", "tspan", "mask", "clipPath" };
    /// <summary>Their inside is plain letters up to their own close: a tag written there is not a tag.</summary>
    private static readonly HashSet<string> Raw = new(StringComparer.OrdinalIgnoreCase)
        { "script", "style", "noscript", "textarea", "title", "iframe", "xmp", "noembed", "noframes" };
    /// <summary>Inside one of these, a new p or li does not close the hidden one around it.</summary>
    private static readonly HashSet<string> Walls = new(StringComparer.OrdinalIgnoreCase) { "ul", "ol", "menu", "table", "button", "object" };

    /// <summary>True when the tag (the text between "&lt;" and "&gt;") says: do not show me.</summary>
    internal static bool Is(ReadOnlySpan<char> tag)
    {
        Walk(tag, out var hidden);
        return hidden;
    }

    /// <summary>The "&gt;" that ends the tag whose name (or "/", "!", "?") starts at <paramref name="from"/>; -1: none.</summary>
    internal static int TagEnd(string s, int from)
    {
        var name = from < s.Length && s[from] == '/' ? from + 1 : from;
        if (name >= s.Length || !char.IsAsciiLetter(s[name])) return s.IndexOf('>', from);   // <!x>, <?x>, </ x>: no attributes
        var n = Walk(s.AsSpan(name), out _);
        return n < 0 ? -1 : name + n;
    }

    /// <summary>After the comment that starts at <paramref name="lt"/> (&lt;!--&gt; is already a whole one); -1: no end.</summary>
    internal static int CommentEnd(string s, int lt)
    {
        for (var i = s.IndexOf("--", lt + 2, StringComparison.Ordinal); i >= 0; i = s.IndexOf("--", i + 1, StringComparison.Ordinal))
        {
            if (i + 2 < s.Length && s[i + 2] == '>') return i + 3;
            if (i >= lt + 4 && string.CompareOrdinal(s, i + 2, "!>", 0, 2) == 0) return i + 4;
        }
        return -1;
    }

    /// <summary>The "&lt;/" of the close of a raw element (&lt;/scriptx&gt; is not one); -1: none.</summary>
    internal static int RawEnd(string s, int from, string name)
    {
        var close = "</" + name;
        for (var i = s.IndexOf(close, from, StringComparison.OrdinalIgnoreCase); i >= 0; i = s.IndexOf(close, i + 2, StringComparison.OrdinalIgnoreCase))
        {
            var after = i + close.Length;
            if (after >= s.Length || s[after] is '>' or '/' || char.IsWhiteSpace(s[after])) return i;
        }
        return -1;
    }

    /// <summary>
    /// After the hidden element whose opening tag is at <paramref name="lt"/>..<paramref name="gt"/>: past its own close, nested ones of
    /// the same name counted. A hidden p or li also ends right before the next one. A void tag hides nothing. No close: the end of the page.
    /// </summary>
    internal static int Skip(string s, int lt, int gt)
    {
        var name = Name(s.AsSpan(lt + 1, gt - lt - 1)).ToString();
        if (Void.Contains(name) || (s[gt - 1] == '/' && Drawing.Contains(name))) return gt + 1;
        var ends = name.Equals("p", StringComparison.OrdinalIgnoreCase) || name.Equals("li", StringComparison.OrdinalIgnoreCase);
        int depth = 1, i = gt + 1;
        if (Raw.Contains(name) && (i = RawEnd(s, i, name)) < 0) return s.Length;
        while ((lt = s.IndexOf('<', i)) >= 0)
        {
            if (string.CompareOrdinal(s, lt, "<!--", 0, 4) == 0)
            {
                if ((i = CommentEnd(s, lt)) < 0) break;
                continue;
            }
            var n = lt + 1 < s.Length ? s[lt + 1] : ' ';
            if (!(char.IsAsciiLetter(n) || n is '/' or '!' or '?')) { i = lt + 1; continue; }
            if ((gt = TagEnd(s, lt + 1)) < 0) break;
            i = gt + 1;
            if (n is '!' or '?') continue;
            var tag = Name(s.AsSpan(lt + (n == '/' ? 2 : 1), gt - lt - (n == '/' ? 2 : 1)));
            var same = tag.Equals(name, StringComparison.OrdinalIgnoreCase);
            if (n == '/')
            {
                if (same && --depth == 0) return i;
                continue;
            }
            if (s[gt - 1] == '/' && Has(Drawing, tag)) continue;
            if (same && ends) return lt;
            if (same) depth++;
            else if (Has(Walls, tag)) ends = false;
            if (Has(Raw, tag) && (i = RawEnd(s, i, tag.ToString())) < 0) break;
        }
        return s.Length;
    }

    private static bool Has(HashSet<string> set, ReadOnlySpan<char> tag) => set.GetAlternateLookup<ReadOnlySpan<char>>().Contains(tag);

    private static ReadOnlySpan<char> Name(ReadOnlySpan<char> tag)
    {
        var i = 0;
        while (i < tag.Length && tag[i] != '/' && tag[i] != '>' && !char.IsWhiteSpace(tag[i])) i++;
        return tag[..i];
    }

    /// <summary>One walk over a tag's name and attributes, to its "&gt;" (-1: none before the end of <paramref name="s"/>).</summary>
    private static int Walk(ReadOnlySpan<char> s, out bool hidden)
    {
        hidden = false;
        var i = Name(s).Length;
        hidden = s[..i].Equals("template", StringComparison.OrdinalIgnoreCase);
        while (true)
        {
            while (i < s.Length && (s[i] == '/' || char.IsWhiteSpace(s[i]))) i++;
            if (i >= s.Length) return -1;
            if (s[i] == '>') return i;
            var start = i++;   // a "=" here is a letter of the name
            while (i < s.Length && s[i] is not ('=' or '/' or '>') && !char.IsWhiteSpace(s[i])) i++;
            var name = s[start..i];
            while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
            var value = ReadOnlySpan<char>.Empty;
            if (i < s.Length && s[i] == '=')
            {
                i++;
                while (i < s.Length && char.IsWhiteSpace(s[i])) i++;
                if (i < s.Length && s[i] is '"' or '\'')
                {
                    var end = s[(i + 1)..].IndexOf(s[i]);
                    if (end < 0) return -1;
                    value = s.Slice(i + 1, end);
                    i += end + 2;
                }
                else
                {
                    start = i;
                    while (i < s.Length && s[i] != '>' && !char.IsWhiteSpace(s[i])) i++;
                    value = s[start..i];
                }
            }
            hidden |= Hides(name, value);
        }
    }

    private static bool Hides(ReadOnlySpan<char> name, ReadOnlySpan<char> value)
    {
        const StringComparison Any = StringComparison.OrdinalIgnoreCase;
        var style = name.Equals("style", Any);
        if (!style && !name.Equals("hidden", Any) && !name.Equals("aria-hidden", Any)) return false;
        if (value.Contains('&')) value = WebUtility.HtmlDecode(value.ToString());
        if (!style) return name.Length == 6 ? !value.Equals("until-found", Any) : value.Trim().Equals("true", Any);
        if (value.IndexOf("/*") >= 0) value = NoComments(value);
        foreach (var part in value.Split(';'))
        {
            var rule = value[part];
            var colon = rule.IndexOf(':');
            if (colon < 0) continue;
            var what = rule[..colon].Trim();
            var to = rule[(colon + 1)..].Trim();
            if (to.IndexOf('!') is >= 0 and var bang) to = to[..bang].TrimEnd();   // !important
            if (what.Equals("display", Any) ? to.Equals("none", Any)
                : what.Equals("visibility", Any) ? to.Equals("hidden", Any)
                : (what.Equals("opacity", Any) || what.Equals("font-size", Any)) && Zero(to)) return true;
        }
        return false;
    }

    /// <summary>"0", "0.0px", ".0", "0%": digits, and only zeros, before any unit.</summary>
    private static bool Zero(ReadOnlySpan<char> s)
    {
        var any = false;
        foreach (var c in s)
        {
            if (c == '0') any = true;
            else if (!(c == '.' || (!any && c is '+' or '-'))) return any && !char.IsAsciiDigit(c);
        }
        return any;
    }

    private static string NoComments(ReadOnlySpan<char> s)
    {
        var sb = new StringBuilder(s.Length);
        while (s.IndexOf("/*") is >= 0 and var at)
        {
            sb.Append(s[..at]);
            var end = s[(at + 2)..].IndexOf("*/");
            if (end < 0) return sb.ToString();
            s = s[(at + 2 + end + 2)..];
        }
        return sb.Append(s).ToString();
    }
}
