using System.Text;
using System.Text.Json;
using Sahar.Core.Jobs;

namespace Sahar.Core.Find;

/// <summary>
/// 0.32.1 B4 the answer as it streams in (<c>{"a":[{"p","q","t"}…]}</c>): each item is read once its closing brace arrives and
/// checked by <see cref="FindCheck"/>; <see cref="Push"/> gives the whole checked text so far when a new item passed, else null,
/// so nothing unchecked ever leaves. Each sentence ends with «. » for <c>SentenceFeed</c>. At most <see cref="FindLimits.Items"/>
/// items are read; a repeated sentence is dropped. <see cref="Tolerant"/> (online, no grammar): words or a code fence before the
/// JSON are skipped. Pure; never logs.
/// </summary>
public sealed class FindStream(string question, IReadOnlyList<FindPage> pages)
{
    public bool Tolerant { get; init; }

    private readonly StringBuilder _buf = new();
    private readonly List<FindItem> _items = [];
    private int _scan = -1, _read;   // -1: the list has not opened yet
    private bool _done;

    public string? Push(string delta)
    {
        _buf.Append(delta);
        if (_done) return null;
        var s = _buf.ToString();
        if (_scan < 0)
        {
            int open = Tolerant ? s.IndexOf('{') : s.Length - s.TrimStart().Length;
            if (open < 0 || open >= s.Length) return null;
            if (s[open] != '{') { _done = true; return null; }   // with a grammar the reply is the JSON or nothing
            int list = s.IndexOf('[', open);
            if (list < 0) return null;
            _scan = list + 1;
        }
        bool passed = false;
        while (_scan < s.Length)
        {
            char c = s[_scan];
            if (char.IsWhiteSpace(c) || c == ',') { _scan++; continue; }
            if (c != '{') { _done = true; break; }   // «]» or anything else ends the list
            int end = Close(s, _scan);
            if (end < 0) break;   // not whole yet
            passed |= Read(s[_scan..(end + 1)]);
            _scan = end + 1;
        }
        return passed ? Text() : null;
    }

    /// <summary><paramref name="code"/>: how the call ended (ok, time, stopped…). An ok call with nothing true is
    /// <see cref="FindCode.Nothing"/>; any other end with true items is <see cref="FindAnswer.Partial"/>. Sources: the pages the
    /// items cite, in that order; each item's <see cref="FindItem.Page"/> becomes its source's 1-based place in that list (the
    /// card reads it so).</summary>
    public FindAnswer End(string code)
    {
        var cited = _items.Select(i => i.Page).Distinct().ToList();
        var sources = cited.Select(n => pages.First(p => p.N == n)).Select(p => new FindSource(p.Url, p.Title, p.Date)).ToList();
        var items = _items.Select(i => i with { Page = cited.IndexOf(i.Page) + 1 }).ToList();
        return new FindAnswer(code == FindCode.Ok && _items.Count == 0 ? FindCode.Nothing : code, items, sources, code != FindCode.Ok && _items.Count > 0);
    }

    private bool Read(string json)
    {
        if (_read == FindLimits.Items) return false;
        _read++;
        FindItem item;
        try
        {
            using var doc = JsonDocument.Parse(json);
            var e = doc.RootElement;
            if (!e.TryGetProperty("p", out var p) || !p.TryGetInt32(out var page) || !e.TryGetProperty("q", out var q) || q.ValueKind != JsonValueKind.String
                || !e.TryGetProperty("t", out var t) || t.ValueKind != JsonValueKind.String) return false;
            item = new FindItem(page, q.GetString()!, t.GetString()!.Trim());
        }
        catch (JsonException) { return false; }
        if (_items.Any(i => Same(i.Text) == Same(item.Text)) || !FindCheck.Ok(item, question, pages)) return false;
        _items.Add(item);
        return true;
    }

    private string Text() => string.Concat(_items.Select(i => i.Text + (i.Text[^1] is '.' or '!' or '?' or '؟' or '…' ? " " : ". ")));

    private static string Same(string text) => QuoteCheck.Normalize(text).TrimEnd('.', '!', '?', '؟', '…', ' ');

    /// <summary>The index of the «}» that closes the object at <paramref name="from"/>, braces inside strings skipped; -1: not yet.</summary>
    private static int Close(string s, int from)
    {
        int depth = 0;
        bool inString = false;
        for (int i = from; i < s.Length; i++)
        {
            char c = s[i];
            if (inString)
            {
                if (c == '\\') i++;
                else if (c == '"') inString = false;
            }
            else if (c == '"') inString = true;
            else if (c == '{') depth++;
            else if (c == '}' && --depth == 0) return i;
        }
        return -1;
    }
}
