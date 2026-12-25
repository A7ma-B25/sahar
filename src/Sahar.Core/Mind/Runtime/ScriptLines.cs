using Sahar.Core.Mind.Life;

namespace Sahar.Core.Mind.Runtime;

/// <summary>
/// CI's fake model's script (Sahar.Mind <c>--script</c>): each ask takes the next line, and the last line answers again.
/// A line tagged <see cref="JournalTag"/> or <see cref="ReviewTag"/> answers only her diary's page parts or day review
/// (by the schema asked), and the last of each tag answers again: how many parts a page takes depends on her heart's
/// marks at that hour (sleepy after 23:00 is one more), so the diary never takes a chat line. 25/12: nor does the short question about
/// his line (<see cref="Turn.WhichTool"/>): it is plain talk unless a <see cref="WhichTag"/> line («#which words|answer») knows words of it.
/// </summary>
public sealed class ScriptLines
{
    public const string JournalTag = "#journal ", ReviewTag = "#review ", WhichTag = "#which ";

    private readonly string[] _lines;
    private readonly string[] _journal, _review;
    private readonly (string Words, string Answer)[] _which;
    private int _next, _j, _r;

    public ScriptLines(IEnumerable<string> lines)
    {
        var all = lines.Where(l => l.Trim().Length > 0).ToArray();
        _journal = [.. all.Where(l => l.StartsWith(JournalTag, StringComparison.Ordinal)).Select(l => l[JournalTag.Length..])];
        _review = [.. all.Where(l => l.StartsWith(ReviewTag, StringComparison.Ordinal)).Select(l => l[ReviewTag.Length..])];
        _which = [.. all.Where(l => l.StartsWith(WhichTag, StringComparison.Ordinal)).Select(l => l[WhichTag.Length..].Split('|', 2)).Where(p => p.Length == 2).Select(p => (p[0], p[1]))];
        _lines = [.. all.Where(l => new[] { JournalTag, ReviewTag, WhichTag }.All(t => !l.StartsWith(t, StringComparison.Ordinal)))];
    }

    /// <summary>The answer to an ask with this schema; null = the script is empty. <paramref name="asked"/>: the ask's last words.</summary>
    public string? Next(string? schema, string? asked = null)
    {
        if (schema?.StartsWith(Turn.WhichTool.SchemaStart, StringComparison.Ordinal) == true)
            return _which.FirstOrDefault(w => asked?.Contains(w.Words, StringComparison.Ordinal) == true).Answer ?? Turn.WhichTool.Talk;
        if (schema == LifePrompt.JournalSchema && _journal.Length > 0) return _journal[Math.Min(_j++, _journal.Length - 1)];
        if (schema == LifePrompt.ReviewSchema && _review.Length > 0) return _review[Math.Min(_r++, _review.Length - 1)];
        return _lines.Length == 0 ? null : _lines[Math.Min(_next++, _lines.Length - 1)];
    }

    /// <summary>After a <c>#sleep</c> line: the line that follows it, or null when none does.</summary>
    public string? Following() => _lines.Length > _next ? _lines[_next++] : null;
}
