using System.Text;

namespace Sahar.Core.Mind.Learn.Readers;

/// <summary>Arabic as a PDF gives it: letters by their drawn shape, and at times whole lines in the order they were drawn.</summary>
public static class ArabicFix
{
    private static readonly Dictionary<char, string> Forms = Load();
    private static readonly HashSet<string> Common = ["من", "في", "على", "إلى", "الى", "هذا", "هذه", "التي", "الذي", "عن", "كان", "كانت", "ما", "أن", "ان",
        "هو", "هي", "كل", "بعد", "قبل", "مع", "بين", "ذلك", "حتى", "عند", "كيف", "يلي", "شو", "لأن", "أو", "ثم", "قد", "لم", "لن"];
    private static readonly HashSet<string> CommonBack = [.. Common.Select(w => new string([.. w.Reverse()])).Where(w => !Common.Contains(w))];

    private static Dictionary<char, string> Load()
    {
        var d = new Dictionary<char, string>();
        foreach (var row in ArabicForms.Table.Split(';', StringSplitOptions.RemoveEmptyEntries))
            d[(char)Convert.ToInt32(row[..4], 16)] = row[5..];
        return d;
    }

    /// <summary>Drawn letter shapes become plain letters; the stretching line (tatweel) and invisible direction marks go.</summary>
    public static string Fold(string text)
    {
        var b = new StringBuilder(text.Length);
        foreach (var c in text)
        {
            if (c is 'ـ' or (>= '​' and <= '‏') or (>= '‪' and <= '‮') or (>= '⁦' and <= '⁩') or '﻿') continue;
            if (Forms.TryGetValue(c, out var s)) b.Append(s);
            else b.Append(c);
        }
        return b.ToString();
    }

    /// <summary>The Arabic here reads backwards: its common words (and «ال») are there only when each word is turned round.</summary>
    public static bool Reversed(string text)
    {
        int right = 0, back = 0;
        foreach (var w in Words(text))
        {
            if (Common.Contains(w)) right++;
            else if (CommonBack.Contains(w)) back++;
            if (w.Length < 5) continue;
            if (w.StartsWith("ال", StringComparison.Ordinal)) right++;
            if (w.EndsWith("لا", StringComparison.Ordinal)) back++;
        }
        return back >= 3 && back > right * 2;
    }

    /// <summary>Each line turned round, keeping numbers and Latin words as they are.</summary>
    public static string Straighten(string text) => string.Join('\n', text.Split('\n').Select(Line));

    private static string Line(string line)
    {
        var chars = line.Select(Mirror).Reverse().ToArray();
        for (int i = 0; i < chars.Length; i++)
        {
            if (!Ltr(chars[i])) continue;
            int end = i;
            for (int j = i; j < chars.Length && (Ltr(chars[j]) || Inside(chars, j)); j++) end = j;
            Array.Reverse(chars, i, end - i + 1);
            i = end;
        }
        return new string(chars);
    }

    private static bool Ltr(char c) => char.IsAsciiLetterOrDigit(c) || c is >= '٠' and <= '٩';

    /// <summary>A point, a dash or a space between two left-to-right characters belongs to them («1.5», «Visual Studio»).</summary>
    private static bool Inside(char[] s, int i) => i > 0 && i + 1 < s.Length && Ltr(s[i - 1]) && Ltr(s[i + 1]) && s[i] is '.' or ',' or '-' or '/' or ':' or '_' or '@' or '\'' or ' ';

    private static char Mirror(char c) => c switch { '(' => ')', ')' => '(', '[' => ']', ']' => '[', '{' => '}', '}' => '{', '«' => '»', '»' => '«', '<' => '>', '>' => '<', _ => c };

    private static IEnumerable<string> Words(string text)
    {
        int at = -1;
        for (int i = 0; i <= text.Length; i++)
        {
            bool letter = i < text.Length && text[i] is >= 'ء' and <= 'ي';
            if (letter && at < 0) at = i;
            if (!letter && at >= 0) { yield return text[at..i]; at = -1; }
        }
    }
}
