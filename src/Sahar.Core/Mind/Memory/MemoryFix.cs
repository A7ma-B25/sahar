using System.Text.Json;
using Sahar.Core.Mind.Safety;

namespace Sahar.Core.Mind.Memory;

/// <summary>One answer the box offers on a memory question: ids to strike and ids to re-confirm. <see cref="Seen"/> holds, for
/// each target id, a hash of that item's text and status as it was when the question was built (ruling R1): the change runs
/// only if every target is still live and still that.</summary>
public sealed record FixOption(string Label, IReadOnlyList<string> Strike, IReadOnlyList<string> Confirm, IReadOnlyDictionary<string, string>? Seen = null);

/// <summary>2هـ-2 Task 5: turns a tidy finding into a box question with options, and is the one executor of his pick. It is
/// no tool: nothing in a registry or catalog names it, so the brain can never call it.</summary>
public static class MemoryFix
{
    private sealed record Look(string Id, string Text, string Seen, bool Confirmed, DateTimeOffset At, bool Sensitive);

    private static Look? Find(IMindStore s, string id)
    {
        static bool Sens(Sensitivity k, string t) => k != Sensitivity.None || Safety.Sensitive.Check(t) != Sensitivity.None;
        // live rows only: a struck one is not found, so «struck since» and «changed since» are the same refusal
        if (s.Profile().FirstOrDefault(i => i.Id == id && i.IsLive) is { } p)
            return new(p.Id, p.Text, MindStore.Hash(p.Text) + "|" + p.Status, p.ShapesHer, p.ConfirmedAt ?? p.CreatedAt, Sens(p.Sensitive, p.Text));
        if (s.Memories().FirstOrDefault(m => m.Id == id && m.IsLive) is { } m)
            return new(m.Id, m.Text, MindStore.Hash(m.Text) + "|m", true, m.At, Sens(m.Sensitive, m.Text));
        return null;
    }

    /// <summary>The question and its options. A sensitive finding (or a sensitive item) gets its fixed line and no options, with
    /// no item text. An empty question means a target is no longer live: nothing to ask.</summary>
    public static (string Question, IReadOnlyList<FixOption>? Options) Build(TidyFinding f, IMindStore s)
    {
        var a = Find(s, f.A);
        var b = f.B is null ? null : Find(s, f.B);
        if (a is null || (f.B is not null && b is null)) return ("", null);
        if (f.Sensitive || a.Sensitive || b is { Sensitive: true })
            return (f.Kind switch { TidyKind.Dup => MemoryLines.SensitiveDup, TidyKind.Contra => MemoryLines.SensitiveContra, _ => MemoryLines.SensitiveStale }, null);

        FixOption Opt(string label, string[] strike, string[] confirm) => new(label, strike, confirm,
            strike.Concat(confirm).Distinct().ToDictionary(id => id, id => id == a.Id ? a.Seen : b!.Seen));
        switch (f.Kind)
        {
            case TidyKind.Dup:
                // the newer goes; a confirmed one stays over one that is not (a tie goes to B)
                var gone = a.Confirmed != b!.Confirmed ? (a.Confirmed ? b : a) : a.At > b.At ? a : b;
                return (MemoryLines.Dup(a.Text, b.Text), [Opt("إي، خلّي وحدة", [gone.Id], []), Opt("لا، خلّين التنتين", [], [])]);
            case TidyKind.Contra:
                return (MemoryLines.Contra(a.Text, b!.Text), [Opt("الأولى", [b.Id], []), Opt("التانية", [a.Id], []), Opt("التنتين غلط", [a.Id, b.Id], [])]);
            default:
                return (MemoryLines.Stale(a.Text), [Opt("إي، لسّا", [], [a.Id]), Opt("لا، مش صحيح", [a.Id], [])]);
        }
    }

    /// <summary>Runs the option, or nothing at all: false when any target is struck, gone or no longer what it was when asked.</summary>
    public static bool Apply(FixOption o, IMindStore s)
    {
        var targets = o.Strike.Concat(o.Confirm).Distinct().ToList();
        foreach (var id in targets)
            if (o.Seen is null || !o.Seen.TryGetValue(id, out var seen) || Find(s, id) is not { } now || now.Seen != seen) return false;
        foreach (var id in o.Strike) if (!s.Strike(id, StruckBy.Tidy)) return false;
        foreach (var id in o.Confirm) if (!s.Confirm(id)) return false;
        return true;
    }

    /// <summary>The args a fix is sealed with: <c>{"options":[{label, strike, confirm, seen}]}</c>.</summary>
    internal static JsonElement ArgsOf(IReadOnlyList<FixOption> options)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteStartArray("options");
            foreach (var o in options)
            {
                w.WriteStartObject();
                w.WriteString("label", o.Label);
                w.WriteStartArray("strike"); foreach (var id in o.Strike) w.WriteStringValue(id); w.WriteEndArray();
                w.WriteStartArray("confirm"); foreach (var id in o.Confirm) w.WriteStringValue(id); w.WriteEndArray();
                w.WriteStartObject("seen"); foreach (var (id, h) in o.Seen ?? new Dictionary<string, string>()) w.WriteString(id, h); w.WriteEndObject();
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return JsonDocument.Parse(ms.ToArray()).RootElement.Clone();
    }

    /// <summary>The options back out of sealed args; null when they are not that shape.</summary>
    internal static IReadOnlyList<FixOption>? Parse(string args)
    {
        try
        {
            using var doc = JsonDocument.Parse(args);
            if (doc.RootElement.ValueKind != JsonValueKind.Object || !doc.RootElement.TryGetProperty("options", out var arr) || arr.ValueKind != JsonValueKind.Array) return null;
            var list = new List<FixOption>();
            foreach (var e in arr.EnumerateArray())
                list.Add(new(e.GetProperty("label").GetString()!,
                    [.. e.GetProperty("strike").EnumerateArray().Select(x => x.GetString()!)],
                    [.. e.GetProperty("confirm").EnumerateArray().Select(x => x.GetString()!)],
                    e.GetProperty("seen").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!)));
            return list;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException or KeyNotFoundException) { return null; }
    }

    /// <summary>True when the stored options field says the same as the sealed args.</summary>
    internal static bool Same(IReadOnlyList<FixOption> sealedOpts, IReadOnlyList<FixOption>? stored) =>
        stored is not null && stored.Count == sealedOpts.Count && sealedOpts.Zip(stored).All(p =>
            p.First.Label == p.Second.Label && p.First.Strike.SequenceEqual(p.Second.Strike) && p.First.Confirm.SequenceEqual(p.Second.Confirm)
            && (p.First.Seen ?? new Dictionary<string, string>()).Count == (p.Second.Seen?.Count ?? 0)
            && (p.First.Seen ?? new Dictionary<string, string>()).All(kv => p.Second.Seen!.TryGetValue(kv.Key, out var v) && v == kv.Value));
}
