using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Teams;

public enum TeamRunState { Planning, Working, Composing, Done, Failed, Stopped }

public sealed record TeamPartRec(int Staff, string Ask, string JobId);

public sealed record TeamRun(string Id, string Question, string Dept, TeamRunState State, IReadOnlyList<TeamPartRec> Parts,
    DateTimeOffset Started, int? Exam = null, string? File = null, string? Code = null, DateTimeOffset? Ended = null,
    bool OnlineOk = false);   // 25/12: his yes to the online brain under «محلي فقط», for this request

/// <summary>Failed entries look like <c>q3:cite</c>.</summary>
public sealed record TeamScore(int Score, DateTimeOffset At, IReadOnlyList<string> Failed);

public sealed record TeamExamState(int Next, IReadOnlyList<string> Results, string? RunId);

public sealed record TeamCorrection(string RunId, DateTimeOffset At, string? Why);

public sealed record TeamOutcome(DateTimeOffset At, bool Ok, string? Code);

public sealed record TeamFile(IReadOnlyList<TeamRun> Runs, TeamScore? Score, TeamExamState? Exam,
    IReadOnlyList<TeamCorrection> Corrections, IReadOnlyList<TeamOutcome> Outcomes, TeamScore? Security = null, TeamScore? Memory = null);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(TeamFile))]
internal sealed partial class TeamJson : JsonSerializerContext;

/// <summary>
/// The team book, in the encrypted box beside the ledger (never a plain file): runs, exam state, score, his corrections and
/// outcomes. <see cref="ApprovalBook"/>'s shape: one lock, each operation reads the box, changes it, writes it back. A box
/// that cannot be read gives <see cref="Read"/> null and <see cref="Change"/> false; a file that does not open is kept aside
/// (never written over) and the book starts empty. Never throws, never logs.
/// </summary>
// ponytail: runs, corrections and outcomes are kept, never pruned (his data; a few hundred bytes a request). Prune only if it passes a few MB.
public sealed class TeamBook(ISecretBox box, Func<DateTimeOffset> now)
{
    /// <summary>The box name (lower-case letters, digits, - and _ only).</summary>
    public const string File = "team";
    // Process-wide: the engine rebuilds its stores, so several books can share one box.
    private static readonly object _gate = new();

    private bool _damaged;

    /// <summary>The book's clock, so the runner stamps runs and outcomes with the same time.</summary>
    public DateTimeOffset Now => now();

    /// <summary>True once after a box file that did not open was kept aside (the book then started empty).</summary>
    public bool TakeDamaged()
    {
        lock (_gate)
        {
            bool was = _damaged;
            _damaged = false;
            return was;
        }
    }

    /// <summary>The whole book; empty on a first start; null when the box cannot be read this moment.</summary>
    public TeamFile? Read()
    {
        lock (_gate) return Load();
    }

    /// <summary>Read, edit, write, under one lock. False when the box could not be read or written (nothing changed).</summary>
    public bool Change(Func<TeamFile, TeamFile> edit)
    {
        lock (_gate)
        {
            if (Load() is not { } f) return false;
            try { return Save(edit(f)); }
            catch (Exception) { return false; }
        }
    }

    private TeamFile? Load()
    {
        byte[]? bytes;
        try { if (!box.TryRead(File, out bytes)) return null; }
        catch (Exception) { return null; }
        TeamFile? f = null;
        if (bytes is not null)
        {
            try { f = JsonSerializer.Deserialize(bytes, TeamJson.Default.TeamFile); }
            catch (JsonException) { }
        }
        if (f is null && (bytes is not null || box.Names().Contains(File)))
        {
            if (!box.KeepAside(File)) return null;
            _damaged = true;
        }
        return new TeamFile(f?.Runs ?? [], f?.Score, f?.Exam, f?.Corrections ?? [], f?.Outcomes ?? [], f?.Security, f?.Memory);
    }

    private bool Save(TeamFile f)
    {
        try { box.Write(File, JsonSerializer.SerializeToUtf8Bytes(f, TeamJson.Default.TeamFile)); return true; }
        catch (Exception) { return false; }
    }
}
