using Sahar.Core.Mind.Learn;

namespace Sahar.Core.Mind.Memory;

/// <summary>
/// «شو بتعرفي عن…» / «انسي إنو…» by meaning: her own search model (on the laptop only) ranks his items against the topic, with the
/// library's small bonus for shared words. Item vectors are kept in memory by their text (an edited item is embedded again), never
/// on disk. Null from <see cref="RankAsync"/> = no meaning this time: the caller uses words, as before.
/// </summary>
public sealed class MemoryMeaning(IEmbedder embed)
{
    public const double Min = LibrarySearch.Min, Margin = 0.05;
    private const int CacheMax = 4096;

    private readonly Dictionary<string, float[]> _cache = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();

    /// <summary>Items at or above <see cref="Min"/>, best first (ties keep the input order). Empty items → [] without the model.</summary>
    public async Task<IReadOnlyList<(string Id, double Score)>?> RankAsync(string topic, IReadOnlyList<(string Id, string Text)> items, CancellationToken ct)
    {
        if (items.Count == 0) return [];
        var q = await embed.EmbedAsync([topic], query: true, ct);
        if (q.Code != "ok" || q.Vectors.Count != 1) return null;

        List<string> missing;
        lock (_gate) missing = [.. items.Select(i => i.Text).Distinct(StringComparer.Ordinal).Where(t => !_cache.ContainsKey(t))];
        if (missing.Count > 0)
        {
            var got = await embed.EmbedAsync(missing, query: false, ct);
            if (got.Code != "ok" || got.Vectors.Count != missing.Count) return null;
            lock (_gate)
            {
                if (_cache.Count + missing.Count > CacheMax) _cache.Clear();   // ponytail: whole-cache clear past 4096 texts; an LRU if his memory ever grows that big
                for (int i = 0; i < missing.Count; i++) _cache[missing[i]] = got.Vectors[i];
            }
        }

        var scored = new List<(string Id, double Score)>(items.Count);
        foreach (var (id, text) in items)
        {
            float[]? v;
            lock (_gate) _cache.TryGetValue(text, out v);
            if (v is null) return null;   // cleared by a parallel call in between: words this time
            double s = Dot(q.Vectors[0], v) + LibrarySearch.WordBoost * Math.Min(LibrarySearch.Shared(topic, text), LibrarySearch.BoostMax);
            if (s >= Min) scored.Add((id, s));
        }
        return [.. scored.OrderByDescending(x => x.Score)];   // stable: ties keep the input order
    }

    private static double Dot(float[] a, float[] b)
    {
        double s = 0;
        for (int i = 0; i < Math.Min(a.Length, b.Length); i++) s += a[i] * b[i];
        return s;
    }
}
