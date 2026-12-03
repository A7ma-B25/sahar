using System.Text;

namespace Sahar.Core.Mind.Learn;

/// <summary>A stretch of a source and where it starts («صفحة 3», «12:30»), when that is known.</summary>
public sealed record Piece(string Text, string? Place);

/// <summary>0.28 Task 2: a source's text cut in pieces of at most <see cref="Size"/> characters that overlap by about
/// <see cref="Overlap"/>; a word is never split (unless it alone is longer than a piece), and a paragraph's end is preferred.</summary>
public static class Chunker
{
    public const int Size = 1800, Overlap = 200;

    public static IReadOnlyList<string> Split(string text) => [.. Cut(text).Select(c => c.Text)];

    /// <summary>The same over a source's pages or minutes; each piece carries the place its middle came from (its start may be the overlap).</summary>
    public static IReadOnlyList<Piece> Split(IReadOnlyList<Piece> parts)
    {
        var all = new StringBuilder();
        var starts = new List<(int At, string? Place)>();
        foreach (var p in parts)
        {
            if (string.IsNullOrWhiteSpace(p.Text)) continue;
            if (all.Length > 0) all.Append("\n\n");
            starts.Add((all.Length, p.Place));
            all.Append(p.Text.Trim());
        }
        return [.. Cut(all.ToString()).Select(c => new Piece(c.Text, starts.LastOrDefault(s => s.At <= c.At + c.Text.Length / 2).Place))];
    }

    private static IEnumerable<(int At, string Text)> Cut(string text)
    {
        int at = 0;
        while (true)
        {
            while (at < text.Length && char.IsWhiteSpace(text[at])) at++;
            if (at >= text.Length) yield break;
            int end = Math.Min(at + Size, text.Length);
            if (end < text.Length) end = BestEnd(text, at, end);
            var piece = text[at..end].TrimEnd();
            yield return (at, piece);
            if (end >= text.Length) yield break;
            int back = end - Overlap;
            while (back < end && back > 0 && !char.IsWhiteSpace(text[back - 1])) back++;   // the start of a word
            at = Math.Max(back, at + 1);
            if (back >= end) at = end;   // no word starts there (one endless word): no overlap
        }
    }

    private static int BestEnd(string text, int at, int end)
    {
        int para = text.LastIndexOf("\n\n", end - 1, end - at - Size / 2, StringComparison.Ordinal);
        if (para > at) return para;
        for (int i = end; i > at + Size / 2; i--)
            if (char.IsWhiteSpace(text[i])) return i;
        return char.IsLowSurrogate(text[end]) ? end - 1 : end;
    }
}
