using Sahar.Core.Text;

namespace Sahar.Core.Mind.Voice;

/// <summary>
/// 0.23 «سحر» (spec §10.1): does what local whisper heard start with her name? Folded Arabic (tashkeel, hamza forms,
/// ة→ه) and Latin; her name in the first <see cref="Within"/> words (after an optional «يا» / «hey»), as a whole word.
/// The words after it in the same breath are his request (<see cref="Hit.Rest"/>), so «سحر افتحي كروم» needs no second
/// sentence. Pure.
/// </summary>
public static class WakeWord
{
    public const int Within = 3;

    /// <summary>How the transcribers write her name (folded): the name itself, the Syrian way of saying the name, and
    /// Latin.</summary>
    public static IReadOnlySet<string> Forms { get; } = new HashSet<string>(StringComparer.Ordinal)
    {
        "سحر", "صحر", "سحرو", "سحره", "سحار", "ستحار", "استحار", "تحار", "سحارو", "سحوره", "sahar", "sahr", "sahara", "saher", "sahhar",
    };

    // Too close to real words («ما تحار بشي»): they wake her only as the first word (after a call), like the glue rule.
    private static readonly HashSet<string> OnlyFirst = new(StringComparer.Ordinal) { "تحار", "سحوره" };

    private static readonly HashSet<string> Calls = new(StringComparer.Ordinal) { "يا", "ya", "hey", "hi", "اي", "ايه", "اه" };

    // Local whisper glues the name to the next word («ستحاركيفك»); «تحار» is left out: too close to real words.
    private static readonly string[] GluedStarts = ["سحار", "ستحار", "استحار"];

    public sealed record Hit(bool Woke, string Rest);

    public static Hit Match(string? transcript)
    {
        if (string.IsNullOrWhiteSpace(transcript)) return new(false, "");
        var words = transcript.Split((char[])[' ', '\t', '\n', '\r'], StringSplitOptions.RemoveEmptyEntries);
        int seen = 0;
        for (int i = 0; i < words.Length && seen < Within; i++)
        {
            var w = Clean(words[i]);
            if (w.Length == 0) continue;
            seen++;
            if (Calls.Contains(w)) { seen--; continue; }
            var bare = w.StartsWith("يا", StringComparison.Ordinal) && w.Length > 3 ? w[2..] : w;   // «ياسحر»
            if ((Forms.Contains(w) || Forms.Contains(bare)) && (seen == 1 || !OnlyFirst.Contains(bare)))
                return new(true, string.Join(' ', words.Skip(i + 1)).Trim().TrimStart('،', ',', '.', '!', '؟', '?', ':', '-', ' ').Trim());
            if (seen == 1 && GluedStarts.FirstOrDefault(g => w.StartsWith(g, StringComparison.Ordinal) && w.Length - g.Length >= 2) is { } head)
                return new(true, (w[head.Length..] + " " + string.Join(' ', words.Skip(i + 1))).Trim());
        }
        return new(false, "");
    }

    private static string Clean(string word)
    {
        var f = ArabicFold.Fold(word);
        return new string(f.Where(c => char.IsLetter(c)).ToArray());
    }
}
