using System.Text.RegularExpressions;

namespace Sahar.Core.Teams;

/// <summary>
/// 2د spec §4.4 / ruling P15: the one literal test for «nothing invented», shared by the compose step and the exam's grader —
/// text with a digit (Western, Arabic-Indic or Persian) or a Latin-letter word needs a checked source behind it. Arabic names are
/// not judged (no code can tell them apart without mistakes). Pure.
/// </summary>
public static partial class TeamText
{
    public static bool NeedsCite(string text) => Needs().IsMatch(text ?? "");

    /// <summary>Model text on one line, without any <c>[n]</c> it typed itself (only the engine places a number) and without brackets.</summary>
    public static string Plain(string? text) =>
        string.Join(' ', TypedCite().Replace(text ?? "", " ").Replace("[", " ", StringComparison.Ordinal).Replace("]", " ", StringComparison.Ordinal)
            .Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)
            .Select(w => new string(w.Where(c => !char.IsControl(c)).ToArray())).Where(w => w.Length > 0));

    [GeneratedRegex(@"[0-9\u0660-\u0669\u06F0-\u06F9]|[A-Za-z\u00C0-\u024F]")] private static partial Regex Needs();
    [GeneratedRegex(@"\[[\s0-9\u0660-\u0669\u06F0-\u06F9,\u060C\-\u2013]*\]")] private static partial Regex TypedCite();
}
