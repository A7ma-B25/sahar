using System.Text;

namespace Sahar.Core.Mind.Runtime;

/// <summary>
/// 0.32: the signs that tell a model "a new turn starts here". A page, a file or a tool can carry them as plain letters, so no
/// message to a brain keeps one. Only whole, known signs go: other text and code come back as the same string.
/// </summary>
public static class ChatMarkers
{
    private const int Rounds = 8, NameMax = 40;
    private static readonly string[] Words = ["start_of_turn", "end_of_turn", "bos", "eos"];
    /// <summary>Gemma 4 (her own brain) puts the bar on one side only: &lt;|turn&gt; opens, &lt;turn|&gt; closes.</summary>
    private static readonly string[] OneBar = ["turn", "channel", "think", "tool", "tool_call", "tool_response", "image", "audio", "video"];

    public static string Strip(string s)
    {
        for (var round = 0; round < Rounds; round++)
        {
            var clean = Pass(s, "");
            if (ReferenceEquals(clean, s)) return s;
            s = clean;   // what is left may have closed into a new one
        }
        return Pass(s, "‹", openOnly: true);
    }

    /// <summary>Every sign replaced (or, <paramref name="openOnly"/>, only its first bracket); none: the same string back.</summary>
    private static string Pass(string s, string with, bool openOnly = false)
    {
        StringBuilder? b = null;
        int kept = 0, i = 0;
        while (s.AsSpan(i).IndexOfAny('<', '[') is >= 0 and var next)
        {
            i += next;
            var end = End(s, i);
            if (end < 0) { i++; continue; }
            (b ??= new StringBuilder(s.Length)).Append(s, kept, i - kept).Append(with);
            kept = i = openOnly ? i + 1 : end;
        }
        return b is null ? s : b.Append(s, kept, s.Length - kept).ToString();
    }

    /// <summary>After the sign that starts at <paramref name="at"/>; -1: none starts there.</summary>
    private static int End(string s, int at)
    {
        var i = at + 1;
        if (s[at] == '[')
        {
            i = Spaces(s, i);
            if (Is(s, i, '/')) i++;
            return Word(s, i, "INST") ? Close(s, i + 4, "]") : -1;
        }
        if (Is(s, i, '<'))
        {
            i = Spaces(s, i + 1);
            if (Is(s, i, '/')) i++;
            return Word(s, i, "SYS") ? Close(s, i + 3, ">>") : -1;
        }
        i = Spaces(s, i);
        var bar = Is(s, i, '|');
        if (bar) i++;
        var start = i;
        while (i < s.Length && i - start <= NameMax && (char.IsAsciiLetterOrDigit(s[i]) || s[i] is '_' or '-' or '.')) i++;
        var name = s.AsSpan(start, i - start);
        if (name.Length is 0 or > NameMax) return -1;
        var bar2 = Is(s, i, '|');
        if (!(bar && bar2) && !OneOf(name, bar || bar2 ? OneBar : Words)) return -1;
        return Close(s, bar2 ? i + 1 : i, ">");
    }

    private static bool OneOf(ReadOnlySpan<char> name, string[] words)
    {
        foreach (var w in words) if (name.Equals(w, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }

    private static int Spaces(string s, int i)
    {
        while (i < s.Length && (s[i] is ' ' or '\t')) i++;
        return i;
    }

    private static bool Is(string s, int i, char c) => i < s.Length && s[i] == c;

    private static bool Word(string s, int i, string word) => string.Compare(s, i, word, 0, word.Length, StringComparison.OrdinalIgnoreCase) == 0;

    private static int Close(string s, int i, string bracket)
    {
        i = Spaces(s, i);
        return string.CompareOrdinal(s, i, bracket, 0, bracket.Length) == 0 ? i + bracket.Length : -1;
    }
}
