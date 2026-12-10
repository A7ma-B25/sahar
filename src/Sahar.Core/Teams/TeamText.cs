using System.Text;
using System.Text.RegularExpressions;

namespace Sahar.Core.Teams;

/// <summary>
/// 2د spec §4.4 / ruling P15: the one literal test for «nothing invented», shared by the compose step and the exam's grader —
/// text with a digit (any Unicode number: Western, Arabic-Indic, Persian, superscript, fullwidth…) or a Latin-letter word needs a
/// checked source behind it. Text is NFKC-normalised first (as <see cref="Jobs.QuoteCheck.Normalize"/>), so fullwidth letters,
/// digits and brackets read as their plain forms. Arabic names are
/// not judged (no code can tell them apart without mistakes). Pure.
/// </summary>
public static partial class TeamText
{
    public static bool NeedsCite(string text) => Needs().IsMatch((text ?? "").Normalize(NormalizationForm.FormKC));

    /// <summary>Model text on one line, without any <c>[n]</c> it typed itself (only the engine places a number) and without brackets.</summary>
    public static string Plain(string? text) =>
        string.Join(' ', TypedCite().Replace((text ?? "").Normalize(NormalizationForm.FormKC), " ").Replace("[", " ", StringComparison.Ordinal).Replace("]", " ", StringComparison.Ordinal)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(w => new string(w.Where(c => !char.IsControl(c)).ToArray())).Where(w => w.Length > 0));

    [GeneratedRegex(@"\p{N}|[A-Za-z\u00C0-\u024F]")] private static partial Regex Needs();
    [GeneratedRegex(@"\[[\s\p{N},\u060C\-\u2013]*\]")] private static partial Regex TypedCite();
}
