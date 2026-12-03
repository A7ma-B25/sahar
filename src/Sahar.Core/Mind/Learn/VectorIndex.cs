namespace Sahar.Core.Mind.Learn;

/// <summary>0.28 Task 2: pieces by meaning. Vectors are normalized and kept as float16; a plain scan (a full library of
/// 10 000 pieces is 20 MB and a few milliseconds).</summary>
public sealed class VectorIndex
{
    private const int Magic = 0x31585653;   // "SVX1"
    private readonly List<(string SourceId, int ChunkNo, Half[] V)> _rows = [];
    private int _dim;

    public int Count => _rows.Count;

    public bool Has(int chunkNo) => _rows.Any(r => r.ChunkNo == chunkNo);

    /// <summary>False for a vector with no direction or of another size than the ones here.</summary>
    public bool Add(string sourceId, int chunkNo, float[] v)
    {
        if (Normalize(v) is not { } n || (_dim != 0 && _dim != n.Length)) return false;
        _dim = n.Length;
        _rows.Add((sourceId, chunkNo, [.. n.Select(x => (Half)x)]));
        return true;
    }

    public void AddAll(VectorIndex other)
    {
        if (other._rows.Count == 0 || (_dim != 0 && _dim != other._dim)) return;
        _dim = other._dim;
        _rows.AddRange(other._rows);
    }

    public IReadOnlyList<(string SourceId, int ChunkNo, float Score)> Top(float[] q, int k, float min)
    {
        if (q.Length != _dim || Normalize(q) is not { } n) return [];
        var hits = new List<(string SourceId, int ChunkNo, float Score)>();
        foreach (var (id, no, v) in _rows)
        {
            float s = 0;
            for (int i = 0; i < n.Length; i++) s += n[i] * (float)v[i];
            if (s >= min) hits.Add((id, no, s));
        }
        return [.. hits.OrderByDescending(h => h.Score).Take(k)];
    }

    public byte[] Write()
    {
        using var ms = new MemoryStream();
        using (var w = new BinaryWriter(ms))
        {
            w.Write(Magic);
            w.Write(_dim);
            w.Write(_rows.Count);
            foreach (var (id, no, v) in _rows)
            {
                w.Write(id);
                w.Write(no);
                foreach (var x in v) w.Write(x);
            }
        }
        return ms.ToArray();
    }

    /// <summary>Null when the bytes are not an index.</summary>
    public static VectorIndex? Read(byte[] bytes)
    {
        try
        {
            using var r = new BinaryReader(new MemoryStream(bytes));
            if (r.ReadInt32() != Magic) return null;
            var ix = new VectorIndex { _dim = r.ReadInt32() };
            int count = r.ReadInt32();
            if (ix._dim is < 0 or > 16_384 || count < 0) return null;
            for (int i = 0; i < count; i++)
            {
                var id = r.ReadString();
                int no = r.ReadInt32();
                var v = new Half[ix._dim];
                for (int j = 0; j < v.Length; j++) v[j] = r.ReadHalf();
                ix._rows.Add((id, no, v));
            }
            return ix;
        }
        catch (Exception e) when (e is IOException or ArgumentException or FormatException) { return null; }
    }

    internal static float[]? Normalize(float[] v)
    {
        double sum = 0;
        foreach (var x in v) sum += (double)x * x;
        if (!double.IsFinite(sum) || sum < 1e-12) return null;
        float by = (float)(1 / Math.Sqrt(sum));
        return [.. v.Select(x => x * by)];
    }
}
