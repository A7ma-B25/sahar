using System.Text;

namespace Sahar.Core.Mind.Learn;

/// <summary>The SKILL.md format (the one Hermes and Claude skills use): a small header, then her steps, tools, and what
/// worked and what did not. Every value is one line, so a value cannot forge a header or a section.</summary>
public static class SkillMd
{
    private const string Steps = "## الخطوات", Tools = "## الأدوات", Works = "## شو زبط", Fails = "## شو فشل";

    public static string Write(Skill s)
    {
        var b = new StringBuilder("---\n");
        b.Append("name: ").Append(Quote(s.Name)).Append('\n');
        b.Append("description: ").Append(Quote(s.Description)).Append('\n');
        b.Append("slug: ").Append(s.Slug).Append('\n');
        b.Append("stage: ").Append(StageName(s.Stage)).Append('\n');
        b.Append("origin: ").Append(s.Origin).Append('\n');
        if (s.QuizScore is { } q) b.Append("quiz: ").Append(q).Append('\n');
        if (s.FailsInARow > 0) b.Append("fails: ").Append(s.FailsInARow).Append('\n');
        if (s.His) b.Append("his: true\n");
        b.Append("---\n");
        Section(b, Steps, s.Steps, numbered: true);
        Section(b, Tools, s.Tools);
        Section(b, Works, s.Works);
        Section(b, Fails, s.Fails);
        return b.ToString();
    }

    public static Skill? Parse(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        if (lines.Length < 2 || lines[0].Trim() != "---") return null;
        int end = Array.FindIndex(lines, 1, l => l.Trim() == "---");
        if (end < 0) return null;
        var head = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var l in lines[1..end])
            if (l.IndexOf(':') is > 0 and var c) head.TryAdd(l[..c].Trim(), Unquote(l[(c + 1)..].Trim()));
        if (!head.TryGetValue("name", out var name) || Skill.Line(name).Length == 0) return null;
        var origin = head.GetValueOrDefault("origin");
        var sections = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        List<string>? now = null;
        foreach (var raw in lines[(end + 1)..])
        {
            var l = raw.Trim();
            if (l.StartsWith("## ", StringComparison.Ordinal)) { now = sections[l] = []; continue; }
            if (now is null || l.Length == 0) continue;
            int cut = l.StartsWith("- ", StringComparison.Ordinal) ? 2 : l.IndexOf(". ", StringComparison.Ordinal) is > 0 and var d && l[..d].All(char.IsAsciiDigit) ? d + 2 : 0;
            if (l[cut..].Trim() is { Length: > 0 } item) now.Add(item);
        }
        List<string> Of(string k) => sections.GetValueOrDefault(k) ?? [];
        return new Skill(
            head.GetValueOrDefault("slug") is { Length: > 0 } slug ? slug : Skill.SlugOf(name),
            Skill.Line(name), Skill.Line(head.GetValueOrDefault("description")),
            head.GetValueOrDefault("stage") switch { "understood" => SkillStage.Understood, "practiced" => SkillStage.Practiced, _ => SkillStage.Studying },
            Of(Steps), Of(Tools), Of(Works), Of(Fails),
            int.TryParse(head.GetValueOrDefault("fails"), out var f) ? Math.Max(0, f) : 0,
            int.TryParse(head.GetValueOrDefault("quiz"), out var q) ? Math.Clamp(q, 0, 5) : null,
            SkillOrigin.Known(origin) ? origin! : SkillOrigin.Tried,
            head.GetValueOrDefault("his") == "true");
    }

    private static string StageName(SkillStage s) => s switch
    {
        SkillStage.Understood => "understood",
        SkillStage.Practiced => "practiced",
        _ => "studying",
    };

    private static void Section(StringBuilder b, string title, IReadOnlyList<string> items, bool numbered = false)
    {
        if (items.Count == 0) return;
        b.Append('\n').Append(title).Append('\n');
        for (int i = 0; i < items.Count; i++)
            b.Append(numbered ? $"{i + 1}. " : "- ").Append(Skill.Line(items[i])).Append('\n');
    }

    private static string Quote(string v) => '"' + Skill.Line(v).Replace("\\", "\\\\").Replace("\"", "\\\"") + '"';

    private static string Unquote(string v)
    {
        if (v.Length < 2 || v[0] != '"' || v[^1] != '"') return v;
        var b = new StringBuilder(v.Length);
        for (int i = 1; i < v.Length - 1; i++)
        {
            if (v[i] == '\\' && i + 1 < v.Length - 1) i++;
            b.Append(v[i]);
        }
        return b.ToString();
    }
}
