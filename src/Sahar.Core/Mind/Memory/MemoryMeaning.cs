using Sahar.Core.Mind.Learn;

namespace Sahar.Core.Mind.Memory;

/// <summary>
/// «شو بتعرفي عن…» / «انسي إنو…» by meaning: her own search model (on the laptop only) scores his items against the topic, with the
/// library's small bonus for shared words. Item vectors are kept in memory by their text (an edited item is embedded again), never
/// on disk. Null from <see cref="RankAsync"/> = no meaning this time: the caller uses words, as before.
/// <para><paramref name="query"/> embeds his one line (a chat's: gives up after 4 s). <paramref name="items"/>, when given, fills the item
/// vectors in the background, one fill at a time, in chunks (final review C1: a big memory is slower than 4 s on a laptop CPU, and a
/// library question can slip in between two chunks); the ask waits <see cref="ItemWait"/> for it, else answers by words this time.
/// Without it the items are embedded inline by <paramref name="query"/> (the exam's waiting embedder).</para>
/// </summary>
public sealed class MemoryMeaning(IEmbedder query, IEmbedder? items = null)
{
    public const double Min = LibrarySearch.Min, Margin = 0.05;
    public const int Chunk = 32;
    private const int CacheMax = 4096;

    private readonly Dictionary<string, float[]> _cache = new(StringComparer.Ordinal);
    private readonly Lock _gate = new();
    private Task<bool>? _fill;

    /// <summary>How long one ask waits for the background fill.</summary>
    public TimeSpan ItemWait { get; init; } = TimeSpan.FromSeconds(4);

    /// <summary>The background fill now (tests wait on it).</summary>
    public Task? Filling { get { lock (_gate) return _fill; } }

    /// <summary>Every item with its score, best first (ties keep the input order); the callers cut at <see cref="Min"/> (final review I1:
    /// «انسي» compares its top with every other item, not only those over it). Empty items → [] without the model.</summary>
    public async Task<IReadOnlyList<(string Id, double Score)>?> RankAsync(string topic, IReadOnlyList<(string Id, string Text)> list, CancellationToken ct)
    {
        if (list.Count == 0) return [];
        var q = await query.EmbedAsync([topic], query: true, ct);
        if (q.Code != "ok" || q.Vectors.Count != 1) return null;

        List<string> missing;
        lock (_gate) missing = [.. list.Select(i => i.Text).Distinct(StringComparer.Ordinal).Where(t => !_cache.ContainsKey(t))];
        if (missing.Count > 0)
        {
            if (items is null) { if (!await FillAsync(query, missing, ct)) return null; }
            else
            {
                Task<bool> fill;
                lock (_gate) fill = _fill is { IsCompleted: false } running ? running : (_fill = Task.Run(() => FillAsync(items, missing, CancellationToken.None)));
                if (await Task.WhenAny(fill, Task.Delay(ItemWait, ct)) != fill) return null;   // still filling: words this time
            }
        }

        var scored = new List<(string Id, double Score)>(list.Count);
        foreach (var (id, text) in list)
        {
            float[]? v;
            lock (_gate) _cache.TryGetValue(text, out v);
            if (v is null) return null;   // not filled yet (a fill for older texts ran) or cleared in between: words this time
            scored.Add((id, Dot(q.Vectors[0], v) + LibrarySearch.WordBoost * Math.Min(LibrarySearch.Shared(topic, text), LibrarySearch.BoostMax)));
        }
        return [.. scored.OrderByDescending(x => x.Score)];   // stable: ties keep the input order
    }

    /// <summary>0.41: after a purge she forgets every vector she worked out (the next ask works them out again).</summary>
    public void Clear() { lock (_gate) _cache.Clear(); }

    private async Task<bool> FillAsync(IEmbedder embed, List<string> texts, CancellationToken ct)
    {
        try
        {
            foreach (var chunk in texts.Chunk(Chunk))
            {
                var got = await embed.EmbedAsync(chunk, query: false, ct);
                if (got.Code != "ok" || got.Vectors.Count != chunk.Length) return false;
                lock (_gate)
                {
                    if (_cache.Count + chunk.Length > CacheMax) _cache.Clear();   // ponytail: whole-cache clear past 4096 texts; an LRU if his memory ever grows that big
                    for (int i = 0; i < chunk.Length; i++) _cache[chunk[i]] = got.Vectors[i];
                }
            }
            return true;
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested) { return false; }   // words; the next ask tries again
    }

    private static double Dot(float[] a, float[] b)
    {
        double s = 0;
        for (int i = 0; i < Math.Min(a.Length, b.Length); i++) s += a[i] * b[i];
        return s;
    }
}
