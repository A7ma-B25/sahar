using System.Text.Json;

namespace Sahar.Core.Heart;

/// <summary>Where one delta lands: a feeling, a need, or the bond.</summary>
public readonly record struct Delta(Feeling? Feeling, Need? Need, bool Bond, float Value);

/// <summary>
/// Spec §5.1: each event's effect on her feelings, from <c>assets/heart.json</c> (tunable without code). Keys: a feeling's
/// wire name, <c>need.&lt;name&gt;</c>, or <c>bond</c>; values in −1…1. Unknown keys and values outside the range are
/// skipped; an unknown event has no row (it is ignored: only these fixed names can ever enter her heart). Pure.
/// </summary>
public sealed class Appraisal
{
    private readonly Dictionary<string, Delta[]> _rows;

    private readonly Dictionary<string, string> _faces;

    private Appraisal(Dictionary<string, Delta[]> rows, Dictionary<string, string>? faces = null)
    {
        _rows = rows;
        _faces = faces ?? [];
    }

    /// <summary>0.22 H2: the face for a feeling (wire name, or <c>joy.high</c>), from the table's <c>faces</c>; null when
    /// the table names none. Only her expression keys pass (checked by <see cref="HeartView"/> against the catalog).</summary>
    public string? Face(string feeling) => _faces.GetValueOrDefault(feeling);
    public IReadOnlyDictionary<string, string> Faces => _faces;

    public IReadOnlyCollection<string> Events => _rows.Keys;

    public bool Knows(string ev) => _rows.ContainsKey(ev);

    public IReadOnlyList<Delta> For(string ev) => _rows.TryGetValue(ev, out var d) ? d : [];

    private static Appraisal? _default;
    /// <summary>The table she ships with.</summary>
    public static Appraisal Default => _default ??= Parse(Json.Assets.Text("heart.json"));

    public static Appraisal Parse(string json)
    {
        var rows = new Dictionary<string, Delta[]>(StringComparer.Ordinal);
        var faces = new Dictionary<string, string>(StringComparer.Ordinal);
        using var doc = JsonDocument.Parse(json, new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip });
        if (doc.RootElement.TryGetProperty("faces", out var fs) && fs.ValueKind == JsonValueKind.Object)
            foreach (var f in fs.EnumerateObject())
                if (f.Value.ValueKind == JsonValueKind.String && !f.Name.StartsWith("//", StringComparison.Ordinal) && f.Value.GetString() is { Length: > 0 and <= 40 } key)
                    faces[f.Name] = key;
        if (!doc.RootElement.TryGetProperty("events", out var events) || events.ValueKind != JsonValueKind.Object) return new(rows, faces);
        foreach (var ev in events.EnumerateObject())
        {
            if (ev.Value.ValueKind != JsonValueKind.Object) continue;
            var list = new List<Delta>();
            foreach (var p in ev.Value.EnumerateObject())
            {
                if (p.Value.ValueKind != JsonValueKind.Number || !p.Value.TryGetDouble(out var v) || double.IsNaN(v) || v < -1 || v > 1) continue;
                if (p.Name == "bond") list.Add(new(null, null, true, (float)v));
                else if (p.Name.StartsWith("need.", StringComparison.Ordinal) && Feelings.ParseNeed(p.Name[5..]) is { } n) list.Add(new(null, n, false, (float)v));
                else if (Feelings.Parse(p.Name) is { } f) list.Add(new(f, null, false, (float)v));
            }
            rows[ev.Name] = [.. list];
        }
        return new(rows, faces);
    }
}
