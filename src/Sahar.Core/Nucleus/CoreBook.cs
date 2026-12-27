using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Nucleus;

/// <summary>Where a job of the seven stands, in the order it goes; after <see cref="Checking"/> it has ended.</summary>
public enum CoreState { Planning, Asking, Working, Making, Checking, Done, Failed, Stopped, Refused }

public sealed record CorePart(string Ask, string JobId);

/// <summary>One request of his. <see cref="Print"/> seals the plan he saw on the card: a yes to anything else runs nothing.</summary>
public sealed record CoreRun(string Id, string Job, CoreState State, DateTimeOffset Started, CorePlan? Plan = null, string? Print = null,
    IReadOnlyList<CorePart>? Parts = null, string? File = null, string? Code = null, DateTimeOffset? Ended = null, int Caught = 0, int Left = 0);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true, DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(List<CoreRun>))]
internal sealed partial class CoreBookJson : JsonSerializerContext;

/// <summary>The seven's jobs, in the sealed box beside the ledger (<see cref="Teams.TeamBook"/>'s shape): one lock, each change reads, edits and
/// writes back. A box that cannot be read gives null and changes nothing; a damaged one is kept aside. Never throws, never logs.</summary>
// ponytail: every ended job is kept (his history, a few hundred bytes each). Prune only if it passes a few MB.
public sealed class CoreBook(ISecretBox box)
{
    public const string File = "core";
    private static readonly object _gate = new();

    public IReadOnlyList<CoreRun>? Read() { lock (_gate) return Load(); }

    /// <summary>One run changed (or added, when <paramref name="id"/> is not there and <paramref name="edit"/> makes one of null); null: nothing was written.</summary>
    public CoreRun? Change(string id, Func<CoreRun?, CoreRun?> edit)
    {
        lock (_gate)
        {
            if (Load() is not { } all) return null;
            int at = all.FindIndex(r => r.Id == id);
            if (edit(at < 0 ? null : all[at]) is not { } next) return null;
            if (at < 0) all.Add(next); else all[at] = next;
            try { box.Write(File, JsonSerializer.SerializeToUtf8Bytes(all, CoreBookJson.Default.ListCoreRun)); return next; }
            catch (Exception) { return null; }
        }
    }

    private List<CoreRun>? Load()
    {
        byte[]? bytes;
        try { if (!box.TryRead(File, out bytes)) return null; }
        catch (Exception) { return null; }
        List<CoreRun>? all = null;
        if (bytes is not null)
            try { all = JsonSerializer.Deserialize(bytes, CoreBookJson.Default.ListCoreRun); }
            catch (JsonException) { }
        if (all is null && (bytes is not null || box.Names().Contains(File)) && !box.KeepAside(File)) return null;
        return all ?? [];
    }
}
