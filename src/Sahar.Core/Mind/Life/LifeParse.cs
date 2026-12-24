using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Sahar.Core.Mind.Life;

/// <summary>Her day's page and its review, joined (two calls; owner 30/11).</summary>
public sealed record JournalOut(string Entry, string Summary, IReadOnlyList<string> Ideas);

/// <summary>The day review's part: 2–3 lines and 0–3 ideas.</summary>
public sealed record LifeReview(string Summary, IReadOnlyList<string> Ideas);

/// <summary>
/// 0.26 (Review Focus 2): what she keeps of a life reply. Anything wrong — not JSON, empty, the wrong script for her
/// language (more than half the letters Latin when she speaks Arabic, or not
/// when she speaks English) — is refused whole (null), so nothing half-made is ever stored. Ideas: at most 3, each at
/// most 120 characters, cut at a word boundary. Pure; never logs.
/// </summary>
public static class LifeParse
{
    public const int SummaryMax = 400, IdeasMax = 3, IdeaMax = 120, NoteMax = 400;

    public static JournalOut? Journal(string raw, bool english)
    {
        if (Object(raw) is not { } r) return null;
        if (Str(r, "entry") is not { } entry) return null;
        entry = Clean(entry, keepLines: true);
        // bug 8 (owner 08/12): no word limits on her page, short or long
        if (entry.Length == 0 || !Script(entry, english)) return null;
        return new JournalOut(entry, "", []);
    }

    public static LifeReview? Review(string raw, bool english)
    {
        if (Object(raw) is not { } r) return null;
        if (Str(r, "summary") is not { } s) return null;
        var summary = Cut(Clean(s, keepLines: true), SummaryMax);
        if (summary.Length == 0 || !Script(summary, english)) return null;
        var ideas = new List<string>();
        if (r.TryGetProperty("ideas", out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var i in arr.EnumerateArray())
            {
                if (ideas.Count == IdeasMax) break;
                if (i.ValueKind != JsonValueKind.String) continue;
                var idea = Cut(Clean(i.GetString()!, keepLines: false), IdeaMax);
                if (idea.Length > 0 && Script(idea, english)) ideas.Add(idea);
            }
        return new LifeReview(summary, ideas);
    }

    public static string? Note(string raw, bool english)
    {
        var s = Clean(raw ?? "", keepLines: false).Trim('"', '\'', '“', '”', '«', '»', ' ');
        if (s.Length == 0 || s.Length > NoteMax || !Script(s, english)) return null;
        return Whole(s);
    }

    public const int RepeatWords = 6;

    /// <summary>True when a sentence of at least 6 words from <paramref name="entry"/> already appears in one of her last
    /// days' texts. Sentences split on . ! ? ؟ … and newlines; compared folded, punctuation dropped.</summary>
    public static bool Repeats(string entry, IReadOnlyList<string> last7)
    {
        if (last7.Count == 0) return false;
        var old = last7.Select(t => " " + Plain(t) + " ").ToList();
        foreach (var sentence in entry.Split(['.', '!', '?', '؟', '…', '\n', '\r']))
        {
            var p = Plain(sentence);
            if (Words(p) >= RepeatWords && old.Any(o => o.Contains(" " + p + " ", StringComparison.Ordinal))) return true;
        }
        return false;
    }

    /// <summary>Folded, with everything but letters and digits turned to single spaces.</summary>
    private static string Plain(string text)
    {
        var f = Sahar.Core.Text.ArabicFold.Fold(text);
        return Sahar.Core.Text.ArabicFold.Fold(new string([.. f.Select(c => char.IsLetterOrDigit(c) ? c : ' ')]));
    }

    public static int Words(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;

    /// <summary>True when the text's letters fit her language: Arabic = at most half Latin; English = more than half.</summary>
    public static bool Script(string text, bool english)
    {
        int letters = 0, latin = 0;
        foreach (var c in text)
        {
            if (!char.IsLetter(c)) continue;
            letters++;
            if (c is >= 'A' and <= 'Z' or >= 'a' and <= 'z' or >= 'À' and <= 'ɏ') latin++;
        }
        if (letters == 0) return false;
        bool mostlyLatin = latin * 2 > letters;
        return english ? mostlyLatin : !mostlyLatin;
    }

    private static JsonElement? Object(string raw)
    {
        try
        {
            using var doc = JsonDocument.Parse(raw ?? "");
            return doc.RootElement.ValueKind == JsonValueKind.Object ? doc.RootElement.Clone() : null;
        }
        catch (JsonException) { return null; }
    }

    private static string? Str(JsonElement r, string name) =>
        r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    /// <summary>No control characters; lines kept (at most one blank line between paragraphs) or folded into one.</summary>
    private static string Clean(string text, bool keepLines)
    {
        var b = new StringBuilder(text.Length);
        int newlines = 0;
        foreach (var c in text.Replace("\r\n", "\n", StringComparison.Ordinal))
        {
            if (c == '\n' && keepLines)
            {
                if (++newlines <= 2) b.Append('\n');
                continue;
            }
            newlines = 0;
            b.Append(char.IsControl(c) || c == '\n' ? ' ' : c);
        }
        return b.ToString().Trim();
    }

    /// <summary>1ج: false when the text stops mid-sentence: on a letter, a digit, or a mark that promises more.</summary>
    public static bool Finished(string text)
    {
        int i = text.Length - 1;
        while (i >= 0 && (char.IsWhiteSpace(text[i]) || char.GetUnicodeCategory(text[i]) == UnicodeCategory.NonSpacingMark)) i--;   // «جداً», ❤️
        return i >= 0 && !char.IsLetterOrDigit(text[i]) && !"،,؛;:-–—«“([".Contains(text[i]);
    }

    /// <summary>1ج: the text up to its last whole sentence (or line); as it is when it is finished, or is one unfinished sentence.</summary>
    public static string Whole(string text)
    {
        if (Finished(text)) return text;
        for (int i = text.Length - 2; i > 0; i--)
            if (text[i] == '\n' || text[i] is '.' or '!' or '?' or '؟' or '…' && char.IsWhiteSpace(text[i + 1])) return text[..(i + 1)].TrimEnd();
        return text;
    }

    /// <summary>At most <paramref name="max"/> characters, cut at the last space before it (never mid-word).</summary>
    public static string Cut(string text, int max)
    {
        if (text.Length <= max) return text;
        var head = text[..max];
        int space = head.LastIndexOfAny([' ', '\n']);
        return (space > 0 ? head[..space] : head).TrimEnd();
    }
}
