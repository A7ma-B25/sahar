using Sahar.Core.Mind.Life;

namespace Sahar.Core.Mind.Runtime;

/// <summary>
/// CI's fake model's script (Sahar.Mind <c>--script</c>): each ask takes the next line, and the last line answers again.
/// A line tagged <see cref="JournalTag"/> or <see cref="ReviewTag"/> answers only her diary's page parts or day review
/// (by the schema asked), and the last of each tag answers again: how many parts a page takes depends on her heart's
/// marks at that hour (sleepy after 23:00 is one more), so the diary never takes a chat line.
/// </summary>
public sealed class ScriptLines
{
    public const string JournalTag = "#journal ", ReviewTag = "#review ";

    private readonly string[] _lines;
    private readonly string[] _journal, _review;
    private int _next, _j, _r;

    public ScriptLines(IEnumerable<string> lines)
    {
        var all = lines.Where(l => l.Trim().Length > 0).ToArray();
        _journal = [.. all.Where(l => l.StartsWith(JournalTag, StringComparison.Ordinal)).Select(l => l[JournalTag.Length..])];
        _review = [.. all.Where(l => l.StartsWith(ReviewTag, StringComparison.Ordinal)).Select(l => l[ReviewTag.Length..])];
        _lines = [.. all.Where(l => !l.StartsWith(JournalTag, StringComparison.Ordinal) && !l.StartsWith(ReviewTag, StringComparison.Ordinal))];
    }

    /// <summary>The answer to an ask with this schema; null = the script is empty.</summary>
    public string? Next(string? schema)
    {
        if (schema == LifePrompt.JournalSchema && _journal.Length > 0) return _journal[Math.Min(_j++, _journal.Length - 1)];
        if (schema == LifePrompt.ReviewSchema && _review.Length > 0) return _review[Math.Min(_r++, _review.Length - 1)];
        return _lines.Length == 0 ? null : _lines[Math.Min(_next++, _lines.Length - 1)];
    }

    /// <summary>After a <c>#sleep</c> line: the line that follows it, or null when none does.</summary>
    public string? Following() => _lines.Length > _next ? _lines[_next++] : null;
}
