using System.Security.Cryptography;
using System.Text;

namespace Sahar.Core.Mind.Learn;

/// <summary>«عم أدرس» → «فهمت» → «جرّبت ونجحت» (spec §4.3): each step up needs evidence.</summary>
public enum SkillStage { Studying, Understood, Practiced }

/// <summary>Where a skill came from: he taught it, her own tries, or a source he gave her.</summary>
public static class SkillOrigin
{
    public const string Taught = "taught", Tried = "tried", Source = "source";
    public static bool Known(string? o) => o is Taught or Tried or Source;
}

/// <summary>0.28 Task 1: one skill of hers. <see cref="Slug"/> is made from the name by hash, so no file name on disk says
/// what it is. <see cref="His"/>: learned from one of his own files, so it is kept with his copies and goes with them.</summary>
public sealed record Skill(string Slug, string Name, string Description, SkillStage Stage, IReadOnlyList<string> Steps,
    IReadOnlyList<string> Tools, IReadOnlyList<string> Works, IReadOnlyList<string> Fails, int FailsInARow, int? QuizScore,
    string Origin, bool His = false)
{
    public const int HelpAfter = 3;

    /// <summary>«بدي مساعدة فيها».</summary>
    public bool NeedsHelp => FailsInARow >= HelpAfter;

    public static Skill Start(string name, string description, string origin, IReadOnlyList<string> steps, IReadOnlyList<string> tools, bool his) =>
        new(SlugOf(name), Line(name), Line(description), SkillStage.Studying, [.. steps.Select(Line).Where(s => s.Length > 0)],
            [.. tools.Select(Line).Where(s => s.Length > 0)], [], [], 0, null, origin, his);

    public static string SlugOf(string name) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(Line(name).ToLowerInvariant())))[..12];

    /// <summary>One line, inner whitespace collapsed: nothing in a field can look like another field.</summary>
    internal static string Line(string? t) => string.Join(' ', (t ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
}

/// <summary>What backs a step up. A source: a 3–5 line summary and a quiz of at least 4/5. Taught or tried: she explained it
/// back and he said yes. «جرّبت ونجحت»: a real task he saw or approved, that worked.</summary>
public sealed record SkillEvidence
{
    public int? QuizScore { get; init; }
    public int SummaryLines { get; init; }
    public bool Explained { get; init; }
    public bool HeSaidYes { get; init; }
    public bool RealSuccess { get; init; }
}
