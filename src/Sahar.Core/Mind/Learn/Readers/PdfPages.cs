namespace Sahar.Core.Mind.Learn.Readers;

/// <summary>A PDF's pages as the extractor gave them, judged before she studies them: never a scan's emptiness, never
/// text that still reads backwards.</summary>
public static class PdfPages
{
    public const int MaxPages = 300, MinLettersAPage = 40;

    public static ReadResult Judge(IReadOnlyList<string> pages, string? title = null)
    {
        if (pages.Count == 0) return ReadResult.Bad(ReadCode.Empty);
        if (pages.Count > MaxPages) return ReadResult.Bad(ReadCode.TooBig);
        string[] text = [.. pages.Select(ArabicFix.Fold)];
        if (text.Sum(p => (long)p.Count(char.IsLetter)) < (long)MinLettersAPage * pages.Count) return ReadResult.Bad(ReadCode.Scanned);
        if (ArabicFix.Reversed(string.Join('\n', text)))
        {
            text = [.. text.Select(ArabicFix.Straighten)];
            if (ArabicFix.Reversed(string.Join('\n', text))) return ReadResult.Bad(ReadCode.Reversed);
        }
        return ReadResult.Of([.. text.Select((t, i) => new Piece(t, $"صفحة {i + 1}"))], title);
    }
}
