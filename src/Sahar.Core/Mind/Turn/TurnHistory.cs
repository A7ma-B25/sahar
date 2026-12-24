using System.Text.Json;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Mind.Turn;

/// <summary>One kept exchange: his line, hers, which brain answered (local | online). <see cref="Did"/>: what she did in it,
/// as the actions she wrote (a JSON array), or null.</summary>
public sealed record HistoryTurn(DateTimeOffset At, string User, string Her, string Brain, string? Did = null)
{
    /// <summary>24/12: she answered from his content (his screen, his page, his clipboard…): it never goes into a turn whose answer
    /// leaves the laptop (his line from outside).</summary>
    public bool His { get; init; }
}

/// <summary>
/// The last turns, kept so she remembers them after a restart (spec 0.17 §4): encrypted in her SecretBox
/// (<c>turn-history</c>), at most <see cref="Max"/> pairs, older than MindEpisodeDays dropped, gone with «انسي كل شي»
/// (the box key is shredded). Each brain reads its own budget from it (local: 6 short turns / 800 tokens as before;
/// online: only the online pairs — review I1 — up to its prompt cap). Read fresh each time (the engine clears the online
/// pairs on «حكي جديد» through the same box); a box that cannot be read this moment is never written over. Never logs.
/// </summary>
public sealed class TurnHistory(ISecretBox box, Func<DateTimeOffset> now, Func<int> days)
{
    public const string File = "turn-history";
    public const int Max = 40;
    private const int ArgChars = 80;
    private static readonly JsonWriterOptions Readable = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private readonly object _gate = new();

    public void Add(string user, string her, string brain, string? did = null, bool his = false)
    {
        if (string.IsNullOrWhiteSpace(user) || string.IsNullOrWhiteSpace(her)) return;
        lock (_gate)
        {
            if (Load() is not { } all) return;
            all.Add(new HistoryTurn(now(), user, her, brain, did) { His = his });
            if (all.Count > Max) all.RemoveRange(0, all.Count - Max);
            Save(all);
        }
    }

    /// <summary>24/12: the calls that were really done, in order, for <see cref="HistoryTurn.Did"/>; null when none was. Not one
    /// that failed or that he refused, and not a look at something (its answer needed the result, which is not kept). Once
    /// a page, his screen or his clipboard was read (or <paramref name="foreign"/>: a studied page was there from the start) her
    /// words may be someone else's: then only an act without words, and no reason. A long text is cut (the budget is small).</summary>
    public static string? Did(IEnumerable<(ToolCall Call, CallOutcome Outcome)> ran, bool foreign = false)
    {
        int n = 0;
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, Readable))
        {
            w.WriteStartArray();
            foreach (var (c, o) in ran)
            {
                var args = c.Args.ValueKind == JsonValueKind.Object ? c.Args.EnumerateObject().ToList() : [];
                if (o is { Ok: true, Read: false } && !(foreign && args.Any(a => a.Value.ValueKind == JsonValueKind.String)))
                {
                    n++;
                    w.WriteStartObject();
                    w.WriteString("tool", c.Tool);
                    w.WriteStartObject("args");
                    foreach (var a in args)
                        if (a.Value.ValueKind == JsonValueKind.String && a.Value.GetString() is { Length: > ArgChars } text) w.WriteString(a.Name, text[..ArgChars] + "…");
                        else a.WriteTo(w);
                    w.WriteEndObject();
                    if (!foreign && c.Why is { } why) w.WriteString("why", why);
                    w.WriteEndObject();
                }
                foreign |= o.Ok && Hands.HandsCatalog.ReadsUntrusted(c.Tool);
            }
            w.WriteEndArray();
        }
        return n == 0 ? null : System.Text.Encoding.UTF8.GetString(ms.ToArray());
    }

    /// <summary>Review I1: «حكي جديد» or a deleted conversation — the online pairs go (the local brain keeps its own).</summary>
    public void Clear(string brain)
    {
        lock (_gate)
        {
            if (Load() is not { } all || all.RemoveAll(t => t.Brain == brain) == 0) return;
            Save(all);
        }
    }

    public IReadOnlyList<HistoryTurn> Recent()
    {
        lock (_gate)
        {
            var cut = now() - TimeSpan.FromDays(Math.Clamp(days(), 1, 3650));
            return (Load() ?? []).Where(t => t.At >= cut).ToList();
        }
    }

    /// <summary>The kept turns, or null when the box cannot be read this moment.</summary>
    private List<HistoryTurn>? Load()
    {
        var list = new List<HistoryTurn>();
        try
        {
            if (!box.TryRead(File, out var bytes)) return null;
            if (bytes is { Length: > 0 })
            {
                using var doc = JsonDocument.Parse(bytes);
                foreach (var e in doc.RootElement.EnumerateArray())
                {
                    string S(string k) => e.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
                    if (!DateTimeOffset.TryParse(S("at"), System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var at)) continue;
                    if (S("u").Length > 0 && S("h").Length > 0) list.Add(new HistoryTurn(at, S("u"), S("h"), S("b") is "online" ? "online" : "local",
                        e.TryGetProperty("d", out var d) && d.ValueKind == JsonValueKind.Array ? d.GetRawText() : null) { His = e.TryGetProperty("s", out var his) && his.ValueKind == JsonValueKind.True });
                }
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { return box.KeepAside(File) ? [] : null; }   // 1أ: never written over
        return list;
    }

    private void Save(List<HistoryTurn> all)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, Readable))
        {
            w.WriteStartArray();
            foreach (var t in all)
            {
                w.WriteStartObject();
                w.WriteString("at", t.At.ToString("O", System.Globalization.CultureInfo.InvariantCulture));
                w.WriteString("u", t.User);
                w.WriteString("h", t.Her);
                w.WriteString("b", t.Brain);
                if (t.His) w.WriteBoolean("s", true);
                if (t.Did is { } did) { w.WritePropertyName("d"); w.WriteRawValue(did); }
                w.WriteEndObject();
            }
            w.WriteEndArray();
        }
        try { box.Write(File, ms.ToArray()); }
        catch (IOException) { }
    }
}
