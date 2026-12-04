using System.Net;
using System.Text;

namespace Sahar.Core.Jobs;

/// <summary>
/// 0.32: what a page hides from his eyes (the hidden attribute, display:none, visibility:hidden, font-size:0, &lt;template&gt;) is not
/// read. Losing what he can see is worse than keeping a hidden word, so an element nobody closed never takes the rest of the page.
/// Both page readers find the end of a tag, a comment and a hidden element here, as a browser does: a quote counts only after "=", so a
/// tag cannot end in one place for her and in another for him. Every walk goes forward only (no regex). Not seen: a CSS class, a CSS
/// escape, opacity, aria-hidden, a colour, text moved off the screen.
/// </summary>
internal static class HtmlHidden
{
    private static HashSet<string> Set(string names) => new(names.Split(' '), StringComparer.OrdinalIgnoreCase);

    private static readonly HashSet<string> Void = Set("area base br col embed hr img input link meta param source track wbr");
    /// <summary>The only tags that "/&gt;" really closes: a browser reads &lt;div hidden/&gt; as an open tag.</summary>
    private static readonly HashSet<string> Drawing = Set("svg math g path use circle ellipse rect line polyline polygon image stop animate defs symbol text tspan mask clipPath title style");
    /// <summary>Their inside is plain letters up to their own close: a tag written there is not a tag.</summary>
    private static readonly HashSet<string> Raw = Set("script style noscript textarea title iframe xmp noembed noframes");
    /// <summary>The whole page: never hidden (pages hide it until their script runs).</summary>
    private static readonly HashSet<string> Page = Set("html body main");
    /// <summary>The close of a &lt;b&gt; counts even when a block is still open inside it.</summary>
    private static readonly HashSet<string> Letters = Set("a b big code em font i nobr s small strike strong tt u");
    private static readonly HashSet<string> Table = Set("table caption thead tbody tfoot tr td th template");
    private static readonly HashSet<string> Walls = Set("table caption td th object template");
    /// <summary>A new one of these ends an open p.</summary>
    private static readonly HashSet<string> EndsP = Set("address article aside blockquote center details dialog dir div dl fieldset figcaption figure footer form h1 h2 h3 h4 h5 h6 header hgroup hr li dt dd main menu nav ol p pre search section summary table ul xmp");
    private static readonly HashSet<string> Block = [.. EndsP, .. Table, .. Set("html body button select option optgroup object head")];

    /// <summary>One tag name on this page: what it is, and where its last open one is in the pile (-1: none).</summary>
    private sealed class Kind(string name)
    {
        public readonly string Name = name.ToLowerInvariant();
        public readonly bool IsBlock = Block.Contains(name), IsVoid = Void.Contains(name), IsDrawing = Drawing.Contains(name), IsRaw = Raw.Contains(name), IsPage = Page.Contains(name),
            IsLetters = Letters.Contains(name), IsTable = Table.Contains(name), IsWall = Walls.Contains(name), IsEndsP = EndsP.Contains(name);
        /// <summary>The families whose open member ends when this one starts (li, dt/dd, td/th, tr, table groups, option, option groups).</summary>
        public readonly int Family = Families(name.ToLowerInvariant()).In, Ends = Families(name.ToLowerInvariant()).Ends;
        public int Last = -1;
        public bool NoRawEnd;

        private static (int In, int Ends) Families(string n) => n switch
        {
            "li" => (1, 1), "dt" or "dd" => (2, 2), "td" or "th" => (4, 4), "tr" => (8, 4 | 8), "tbody" or "thead" or "tfoot" => (16, 4 | 8 | 16),
            "option" => (32, 32), "optgroup" => (64, 32 | 64), _ => (0, 0),
        };
    }

    /// <summary>An open element. Block/Big/Wall/TableAt: the nearest such one in the pile, itself included (Big: a block but not p, div or
    /// address, which a new li or td looks through). Range: its place in the answer, -1: not hidden.</summary>
    private record struct Open(Kind Kind, int Same, int Block, int Big, int Wall, int TableAt, int Range, bool Gone);

    /// <summary>
    /// The hidden parts of the page, in order of their start: from a "&lt;" up to To (To == From: nobody closed it, it hides nothing).
    /// One pass with a pile of the open elements. An element ends at its own close; a p at the next block, li/dt/td/tr/option at the next
    /// of their family; another block also at its parent's close, unless that parent is the page itself.
    /// </summary>
    internal static List<(int From, int To)> Ranges(string s)
    {
        var found = new List<(int From, int To)>();
        var kinds = new Dictionary<string, Kind>(StringComparer.OrdinalIgnoreCase);
        var byName = kinds.GetAlternateLookup<ReadOnlySpan<char>>();
        var pile = new List<Open>();
        Open Top() => pile.Count > 0 ? pile[^1] : new Open(null!, -1, -1, -1, -1, -1, -1, false);
        // everything down to (and with) at is closed; the one at "at" ends at to, what was still open inside it at lt
        void PopTo(int at, int lt, int to, bool page)
        {
            for (var k = pile.Count - 1; k >= at; k--)
            {
                var e = pile[k];
                pile.RemoveAt(k);
                if (e.Gone) continue;
                e.Kind.Last = e.Same;
                if (e.Range >= 0 && (k == at || (e.Kind.IsBlock && !page))) found[e.Range] = (found[e.Range].From, k == at ? to : lt);
            }
        }
        for (int i = 0, lt; (lt = s.IndexOf('<', i)) >= 0;)
        {
            if (string.CompareOrdinal(s, lt, "<!--", 0, 4) == 0)
            {
                if ((i = CommentEnd(s, lt)) < 0) break;
                continue;
            }
            var n = lt + 1 < s.Length ? s[lt + 1] : ' ';
            if (!(char.IsAsciiLetter(n) || n is '/' or '!' or '?')) { i = lt + 1; continue; }
            var hidden = false;
            var gt = char.IsAsciiLetter(n) && Walk(s.AsSpan(lt + 1), out hidden) is var w ? (w < 0 ? -1 : lt + 1 + w) : TagEnd(s, lt + 1);
            if (gt < 0) break;
            i = gt + 1;
            if (n is '!' or '?') continue;
            var start = lt + (n == '/' ? 2 : 1);
            var name = Name(s.AsSpan(start, gt - start));
            if (n == '/')
            {
                if (!byName.TryGetValue(name, out var close) || close.Last < 0) continue;
                int at = close.Last;
                var top = Top();
                if (at < (close.IsTable ? top.TableAt : top.Wall)) continue;                 // </div> inside a cell does not close a div around the table
                if (close.Name == "p" && top.Block > at) continue;
                if (close.Name == "li" && top.Big > at && pile[top.Big].Kind.Name is "ul" or "ol" or "menu") continue;
                if (!close.IsBlock && top.Block > at)
                {
                    if (!close.IsLetters) continue;
                    var e = pile[at];
                    pile[at] = e with { Gone = true };
                    close.Last = e.Same;
                    if (e.Range >= 0) found[e.Range] = (found[e.Range].From, i);
                    continue;
                }
                PopTo(at, lt, i, close.IsPage);
                continue;
            }
            if (!byName.TryGetValue(name, out var kind)) kinds.Add(name.ToString(), kind = new Kind(name.ToString()));
            if (kind.IsEndsP && Top().Block is >= 0 and var p && pile[p].Kind.Name == "p") PopTo(p, lt, lt, false);
            while (kind.Ends != 0 && Top().Big is >= 0 and var b && (pile[b].Kind.Family & kind.Ends) != 0) PopTo(b, lt, lt, false);
            if (kind.IsVoid || (s[gt - 1] == '/' && kind.IsDrawing)) continue;
            var range = -1;
            if (hidden && !kind.IsPage)
            {
                range = found.Count;
                found.Add((lt, lt));
            }
            var up = Top();
            int me = pile.Count;
            pile.Add(new Open(kind, kind.Last, kind.IsBlock ? me : up.Block, kind.IsBlock && kind.Name is not ("p" or "div" or "address") ? me : up.Big,
                kind.IsWall ? me : up.Wall, kind.Name is "table" or "template" ? me : up.TableAt, range, false));
            kind.Last = me;
            if (kind.IsRaw && !kind.NoRawEnd)
            {
                var end = RawEnd(s, i, kind.Name);
                if (end < 0) kind.NoRawEnd = true;   // looked for once: it is not further on either
                else i = end;
            }
        }
        return found;
    }

    /// <summary>The first place from <paramref name="at"/> on that no hidden part covers. <paramref name="next"/>: how far the caller is in
    /// the list (he only goes forward).</summary>
    internal static int Past(List<(int From, int To)> hidden, ref int next, int at)
    {
        for (; next < hidden.Count && hidden[next].From <= at; next++) at = Math.Max(at, hidden[next].To);
        return at;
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

    private static ReadOnlySpan<char> Name(ReadOnlySpan<char> tag)
    {
        var i = 0;
        while (i < tag.Length && tag[i] != '/' && tag[i] != '>' && !char.IsWhiteSpace(tag[i])) i++;
        return tag[..i];
    }

    /// <summary>One walk over a tag's name and attributes, to its "&gt;" (-1: none before the end of <paramref name="s"/>).</summary>
    private static int Walk(ReadOnlySpan<char> s, out bool hidden)
    {
        const StringComparison Any = StringComparison.OrdinalIgnoreCase;
        hidden = false;
        var i = Name(s).Length;
        // the first attribute of a name wins
        bool template = s[..i].Equals("template", Any), shadow = false, attribute = false, styled = false, streamed = false;
        bool sawHidden = false, sawStyle = false, sawId = false;
        while (true)
        {
            while (i < s.Length && (s[i] == '/' || char.IsWhiteSpace(s[i]))) i++;
            if (i >= s.Length) return -1;
            if (s[i] == '>')
            {
                hidden = styled || (attribute && !streamed) || (template && !shadow);
                return i;
            }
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
            if (name.Equals("hidden", Any) && !sawHidden) (sawHidden, attribute) = (true, !value.Equals("until-found", Any));
            else if (name.Equals("style", Any) && !sawStyle) (sawStyle, styled) = (true, Hides(value));
            else if (name.Equals("id", Any) && !sawId) (sawId, streamed) = (true, value.StartsWith("S:"));   // React sends a late part of the page so, and its script shows it
            else if (template && name.Equals("shadowrootmode", Any)) shadow = value.Equals("open", Any) || value.Equals("closed", Any);
        }
    }

    /// <summary>The last rule of a property wins, one with !important over one without.</summary>
    private static bool Hides(ReadOnlySpan<char> value)
    {
        const StringComparison Any = StringComparison.OrdinalIgnoreCase;
        if (value.Contains('&')) value = WebUtility.HtmlDecode(value.ToString());
        if (value.IndexOf("/*") >= 0) value = NoComments(value);
        (bool Hides, bool Important) display = default, visibility = default, size = default;
        foreach (var part in value.Split(';'))
        {
            var rule = value[part];
            var colon = rule.IndexOf(':');
            if (colon < 0) continue;
            var what = rule[..colon].Trim();
            var to = rule[(colon + 1)..].Trim();
            var bang = to.IndexOf('!');
            if (bang >= 0) to = to[..bang].TrimEnd();
            if (to.IsEmpty) continue;
            if (what.Equals("display", Any)) Set(ref display, to.Equals("none", Any), bang >= 0);
            else if (what.Equals("visibility", Any)) Set(ref visibility, to.Equals("hidden", Any), bang >= 0);
            else if (what.Equals("font-size", Any)) Set(ref size, Zero(to), bang >= 0);
        }
        return display.Hides || visibility.Hides || size.Hides;

        static void Set(ref (bool Hides, bool Important) rule, bool hides, bool important)
        {
            if (important || !rule.Important) rule = (hides, important);
        }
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
