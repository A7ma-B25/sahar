using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Mind.Log;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Mind.Autonomy;

/// <summary>She suggests <paramref name="To"/> for a kind: <paramref name="Count"/> yeses in a row, or acts he took back.</summary>
public sealed record TrustHint(TrustKind Kind, TrustLevel To, int Count);

/// <summary>0.31: a level changes only by his hand; she may suggest one when his answers earned it. Never out of «لا».</summary>
public static class TrustHints
{
    public const int Last = 5, TakenBack = 3;
    public static readonly TimeSpan Within = TimeSpan.FromDays(30), Quiet = TimeSpan.FromDays(14);

    public static IReadOnlyList<TrustHint> For(IReadOnlyList<ActionEntry> all, Func<TrustKind, TrustLevel> level,
        IReadOnlyDictionary<TrustKind, DateTimeOffset> declined, DateTimeOffset now)
    {
        List<TrustHint> hints = [];
        foreach (var kind in Enum.GetValues<TrustKind>())
        {
            if (declined.TryGetValue(kind, out var no) && now - no < Quiet) continue;
            var hers = all.Where(e => e.Source == ActSource.Self && now - e.At < Within && Trust.KindOf(e.Tool) == kind).OrderByDescending(e => e.At);
            if (level(kind) == TrustLevel.Ask)
            {
                var answers = hers.Where(e => e.Outcome is ActionOutcome.AskedYes or ActionOutcome.AskedNo or ActionOutcome.Undone).Take(Last).ToList();
                if (answers.Count == Last && answers.All(e => e is { Outcome: ActionOutcome.AskedYes, Feedback: >= 0 })) hints.Add(new(kind, TrustLevel.Alone, Last));
            }
            else if (level(kind) == TrustLevel.Alone)
            {
                int back = hers.Where(e => e.Outcome is ActionOutcome.Done or ActionOutcome.AskedYes or ActionOutcome.Undone).Take(Last).Count(e => e.Outcome == ActionOutcome.Undone || e.Feedback < 0);
                if (back >= TakenBack) hints.Add(new(kind, TrustLevel.Ask, back));
            }
        }
        return hints;
    }
}

/// <summary>When he said «لا» to a suggestion, per kind, in her personal box.</summary>
public static class TrustNo
{
    public const string File = "trust-no";

    /// <summary>Null = it cannot be read now: nothing is suggested then.</summary>
    public static IReadOnlyDictionary<TrustKind, DateTimeOffset>? Load(ISecretBox box) => Read(box);

    public static bool Add(ISecretBox box, TrustKind kind, DateTimeOffset now)
    {
        if (Read(box) is not { } all) return false;   // busy: never written over
        all[kind] = now;
        try { box.Write(File, JsonSerializer.SerializeToUtf8Bytes(all, TrustJson.Default.DictionaryTrustKindDateTimeOffset)); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or MindStoreException or System.Security.Cryptography.CryptographicException) { return false; }
    }

    private static Dictionary<TrustKind, DateTimeOffset>? Read(ISecretBox box)
    {
        try
        {
            if (!box.TryRead(File, out var b)) return null;
            return b is { Length: > 0 } ? JsonSerializer.Deserialize(b, TrustJson.Default.DictionaryTrustKindDateTimeOffset) ?? [] : [];
        }
        catch (JsonException) { return box.KeepAside(File) ? [] : null; }   // 1أ: never written over
    }
}

[JsonSourceGenerationOptions(UseStringEnumConverter = true)]
[JsonSerializable(typeof(Dictionary<TrustKind, DateTimeOffset>))]
internal sealed partial class TrustJson : JsonSerializerContext;
