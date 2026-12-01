using System.Text;

namespace Sahar.Core.Text;

/// <summary>Digits in her text (0.26.1, #6): Western 0-9 everywhere he reads; Arabic-Indic / Persian digits only ever come IN.</summary>
public static class Digits
{
    /// <summary>
    /// What he reads: any Arabic-Indic (U+0660-0669) or Persian (U+06F0-06F9) digit becomes 0-9, the Arabic percent sign (U+066A) becomes %, the Arabic decimal separator (U+066B) becomes a dot; everything else stays.
    /// Her own strings are written in Latin digits already; this is the net under text that may carry the others
    /// (a model's reply, a title, a typed value).
    /// </summary>
    public static string Shown(string s)
    {
        var b = new StringBuilder(s.Length);
        foreach (var ch in s)
            b.Append(ch switch
            {
                >= '\u0660' and <= '\u0669' => (char)('0' + (ch - '\u0660')),
                >= '\u06F0' and <= '\u06F9' => (char)('0' + (ch - '\u06F0')),
                '\u066A' => '%',
                '\u066B' => '.',
                _ => ch,
            });
        return b.ToString();
    }

    /// <summary>Her chat words as he reads them: Latin digits (a model may write the others), code and links untouched.</summary>
    public static string ForChat(string s)
    {
        var b = new StringBuilder(s.Length);
        int i = 0;
        while (i < s.Length)
        {
            if (s.AsSpan(i).StartsWith("```"))
            {
                int end = s.IndexOf("```", i + 3, StringComparison.Ordinal);
                end = end < 0 ? s.Length : end + 3;
                b.Append(s, i, end - i);
                i = end;
                continue;
            }
            if (s[i] == '`')
            {
                int end = s.IndexOf('`', i + 1);
                if (end > 0) { b.Append(s, i, end + 1 - i); i = end + 1; continue; }
            }
            if (char.IsWhiteSpace(s[i])) { b.Append(s[i++]); continue; }
            int w = i;
            while (w < s.Length && !char.IsWhiteSpace(s[w]) && s[w] != '`') w++;
            var word = s[i..w];
            bool keep = word.StartsWith("http", StringComparison.OrdinalIgnoreCase) || word.StartsWith("www.", StringComparison.OrdinalIgnoreCase);
            b.Append(keep ? word : Shown(word));
            i = w;
        }
        return b.ToString();
    }

    /// <summary>Arabic-Indic and Persian digits → 0-9 (for what he types; same mapping as <see cref="Shown"/>).</summary>
    public static string ToLatin(string s) => Shown(s);

    /// <summary>A number as she shows it: Latin digits in every language.</summary>
    public static string Format(long n, Settings.UiLanguage language) => n.ToString(System.Globalization.CultureInfo.InvariantCulture);
}
