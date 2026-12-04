using Sahar.Core.Mind.Learn;

namespace Sahar.Core.Find;

/// <summary>A page read for one question. <see cref="N"/> is the number the model cites (1-based). Never logged.</summary>
public sealed record FindPage(int N, string Url, string Title, string Text, string? Date = null);

/// <summary>A stretch of one page, as the model sees it.</summary>
public sealed record FindPiece(int Page, string Text);

/// <summary>
/// 0.32.1 which stretches of the pages the one answer call gets, by code (no model): each page cut like her library
/// (<see cref="Chunker"/>), scored by the words they share with his question (<see cref="LibrarySearch.Shared"/>); inside a page
/// only the words its title does not already hold choose the piece (the model sees the title anyway). First the
/// best piece of every page, then the second best; at most <see cref="FindLimits.PiecesPerPage"/> per page; best first, the
/// earlier page and the earlier piece on a tie. A piece that does not fit what is left is skipped.
/// </summary>
public static class FindPieces
{
    public static IReadOnlyList<FindPiece> Pick(string question, IReadOnlyList<FindPage> pages, int maxChars)
    {
        var ranked = pages.Select(p =>
            {
                // inside a page, the words its title already holds do not choose: the top of a page repeats its title
                var rest = string.Join(' ', question.Split(' ').Where(w => LibrarySearch.Shared(w, p.Title) == 0));
                return Chunker.Split(p.Text)
                    .Select((text, no) => (p.N, Text: text, No: no, Inside: LibrarySearch.Shared(rest, text), Score: LibrarySearch.Shared(question, p.Title + "\n" + text)))
                    .OrderByDescending(x => x.Inside).ThenBy(x => x.No).Take(FindLimits.PiecesPerPage).ToList();
            })
            .ToList();
        var picked = new List<FindPiece>();
        int left = maxChars;
        for (int round = 0; round < FindLimits.PiecesPerPage; round++)
            foreach (var x in ranked.Where(r => r.Count > round).Select(r => r[round]).OrderByDescending(x => x.Score))   // stable: page order on a tie
                if (x.Text.Length <= left)
                {
                    picked.Add(new FindPiece(x.N, x.Text));
                    left -= x.Text.Length;
                }
        return picked;
    }
}
