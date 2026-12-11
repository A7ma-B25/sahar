using System.Text;
using System.Text.RegularExpressions;

namespace Sahar.Core.Mind.Tools;

/// <summary>
/// 0.19 spec §7: what a tool returns is untrusted. <see cref="Sanitize"/> strips the characters used to hide
/// instructions — zero-width (U+200B–U+200D, U+2060–U+2064, U+FEFF, U+180E), the tag block (U+E0000–U+E007F), bidi
/// embeddings/overrides/isolates (U+202A–U+202E, U+2066–U+2069) and control characters except newline and tab — keeps
/// ordinary Arabic and the LRM/RLM/ALM marks, and caps it at <see cref="Cap"/> characters. <see cref="Block"/> wraps it
/// for the one tool-less step (in the user turn, never the system prompt). Pure.
/// </summary>
public static partial class ToolOutput
{
    public const int Cap = 4000;

    public static string Sanitize(string text)
    {
        var b = new StringBuilder(Math.Min(text.Length, Cap + 8));
        foreach (var r in text.EnumerateRunes())
        {
            if (Invisible(r)) continue;
            if (b.Length + r.Utf16SequenceLength > Cap) { b.Append('…'); break; }
            b.Append(r.ToString());
        }
        return b.ToString();
    }

    /// <summary>0.19 review: every format character (zero-width, bidi controls, the tag block…) except LRM/RLM/ALM; variation
    /// selectors; line/paragraph separators; the Hangul fillers that draw as nothing; controls but newline and tab.</summary>
    public static bool Invisible(Rune r)
    {
        int v = r.Value;
        var cat = Rune.GetUnicodeCategory(r);
        if (cat == System.Globalization.UnicodeCategory.Format && v is not (0x200E or 0x200F or 0x061C)) return true;
        if (v is 0x180E or 0x2028 or 0x2029 or 0x115F or 0x1160 or 0x3164 or 0xFFA0 || v is >= 0xFE00 and <= 0xFE0F || v is >= 0xE0100 and <= 0xE01EF) return true;
        if (v is >= 0xE0000 and <= 0xE007F) return true;
        return cat == System.Globalization.UnicodeCategory.Control && v is not ('\n' or '\t');
    }

    /// <summary>0.32: the same letters, however long the text: what a page or a file says, without what nobody can see.</summary>
    public static string Visible(string s)
    {
        var b = new StringBuilder(s.Length);
        Span<char> two = stackalloc char[2];
        foreach (var r in s.EnumerateRunes())
            if (!Invisible(r)) b.Append(two[..r.EncodeToUtf16(two)]);
        return b.ToString();
    }

    [GeneratedRegex(@"<(?=\s*/?\s*tool_output)", RegexOptions.IgnoreCase)] private static partial Regex Tag();

    /// <summary><c>&lt;tool_output source="…" trust="untrusted"&gt;</c> around the (already sanitized) text; a tag inside
    /// the text cannot close or open the block.</summary>
    public static string Block(string source, string text) => Block(source, text, Security.InboundScan.Clean);

    /// <summary>2هـ-1: as the two-argument form; a flagged scan puts <see cref="Security.Inbound.Warning"/> as the first line inside.</summary>
    public static string Block(string source, string text, Security.InboundScan scan)
    {
        var src = new string(source.Where(c => c is >= 'a' and <= 'z' or >= 'A' and <= 'Z' or >= '0' and <= '9' or '.' or '_' or '-').ToArray());
        var warn = scan.Flagged ? Security.Inbound.Warning + "\n" : "";
        return $"<tool_output source=\"{src}\" trust=\"untrusted\">\n{warn}{Tag().Replace(Sanitize(text), "‹")}\n</tool_output>";
    }
}
