using Sahar.Core.Text;

namespace Sahar.Core.Mind.Learn;

/// <summary>A piece that fits a question.</summary>
public sealed record Found(Source Source, int No, string Text, string? Place, double Score);

/// <summary>
/// 0.28 Task 7: what in her library answers a question. Score = meaning (cosine) + <see cref="WordBoost"/> per shared word,
/// two at most (measured 2026-12-03 on the pinned model: 10 of 12 right pieces pass <see cref="Min"/>, none of 8 unrelated).
/// Without the search model, and for a piece it
/// has not read yet: at least two shared words. Never logs.
/// </summary>
public sealed class LibrarySearch(Library lib, IEmbedder embed)
{
    public const double Min = 0.45, WordBoost = 0.08;
    public const int BoostMax = 2, Near = 4;

    private static readonly HashSet<string> Small = new(
        "شو كيف قديش هل ليش لازم بدي مين وين هو هي علي من في عن شي هاد هاي اذا كان انت انا مع كل يلي اللي بس لما قبل بعد the and what how why who for are you".Split(' '), StringComparer.Ordinal);

    /// <summary>The best <paramref name="k"/> pieces. <paramref name="only"/>: one source (her quiz), finished or not.</summary>
    public async Task<IReadOnlyList<Found>> FindAsync(string question, double min, int k, string? only, CancellationToken ct)
    {
        var sources = lib.All().Where(s => only is null ? s.State == SourceState.Ready : s.Id == only).ToDictionary(s => s.Id, StringComparer.Ordinal);
        if (sources.Count == 0 || string.IsNullOrWhiteSpace(question)) return [];
        var asked = await embed.EmbedAsync([question], query: true, ct);
        var q = asked.Code == "ok" && asked.Vectors.Count == 1 ? asked.Vectors[0] : null;

        // Meaning first; then the words of the near ones (and, without vectors, of every piece).
        var index = q is null ? null : lib.Index();
        var near = index is null ? [] : index.Top(q!, int.MaxValue, -1)
            .Where(h => sources.ContainsKey(h.SourceId)).Where(h => h.Score >= min - WordBoost * BoostMax).Take(Math.Max(24, k))
            .ToDictionary(h => (h.SourceId, h.ChunkNo), h => (double)h.Score);
        var found = new List<Found>();
        foreach (var s in sources.Values)
        {
            var bare = q is null ? null : lib.Unindexed(s.Id).ToHashSet();
            if (bare is { Count: 0 } && !near.Keys.Any(n => n.SourceId == s.Id)) continue;
            var pieces = lib.Pieces(s.Id);
            for (int no = 0; no < pieces.Count; no++)
            {
                int shared = Math.Min(Shared(question, pieces[no].Text), BoostMax);
                double score = near.TryGetValue((s.Id, no), out var cos) ? cos + WordBoost * shared
                    : bare is null || bare.Contains(no) ? (shared >= 2 ? Min + WordBoost * shared : min <= 0 ? WordBoost * shared : 0) : -1;
                if (score >= min) found.Add(new Found(s, no, pieces[no].Text, pieces[no].Place, score));
            }
        }
        return [.. found.OrderByDescending(f => f.Score).ThenBy(f => f.No).Take(k)];
    }

    /// <summary>How many words of the question the text has: folded, without و/ف/ب/ك/ل + ال, the small words left out; two
    /// words are the same when equal or, from four letters on, when they start with the same four.</summary>
    public static int Shared(string question, string text)
    {
        var have = Words(text);
        return Words(question).Count(q => have.Any(w => w == q || (q.Length >= Near && w.Length >= Near && string.CompareOrdinal(q, 0, w, 0, Near) == 0)));
    }

    private static HashSet<string> Words(string text)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var raw in ArabicFold.Fold(text).Split(' '))
        {
            var w = raw.Trim('.', '،', ',', '!', '؟', '?', '«', '»', '"', ':', '؛', '(', ')', '[', ']', '-', '…');
            if (Small.Contains(w)) continue;
            if (w.Length > 4)
            {
                int at = w[0] is 'و' or 'ف' or 'ب' or 'ك' or 'ل' && string.CompareOrdinal(w, 1, "ال", 0, 2) == 0 ? 3 : w.StartsWith("ال", StringComparison.Ordinal) ? 2 : 0;
                w = w[at..];
            }
            if (w.Length >= 3 && !Small.Contains(w)) set.Add(w);
        }
        return set;
    }
}
