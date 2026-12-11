using System.Text.Json.Serialization;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Mind.Approvals;

/// <summary>A moment is answered now (2 min); a wait may sit in the book for a day; a question (2د) is text only, lives
/// seven days, and its yes runs nothing. A MemoryFix (2هـ-2) is a question with options: his pick runs one exact change.</summary>
public enum ApprovalKind { Moment, Wait, Question, MemoryFix }

/// <summary>Failed carries Reason "stale" or "failed"; Refused carries "no", "changed" or "guard".</summary>
public enum ApprovalState { Pending, Approved, Done, Failed, Refused, Expired, Dropped }

/// <summary>Where the ask came from; part of the fingerprint (TurnId, Source) and of how the engine words the answer.</summary>
public sealed record ApprovalTurn(string TurnId, string TurnKind, ActSource Source, bool Tainted, string? Line, bool LinkFromHim);

/// <summary>One ask. <see cref="Args"/> is the canonical JSON of the (pinned) args; <see cref="Print"/> seals tool,
/// args, source, turn and id so an edit of the stored record is noticed before anything runs.</summary>
public sealed record Approval(string Id, string Print, ApprovalKind Kind, ApprovalState State, string Tool, string Args,
    ApprovalTurn Turn, string Question, DateTimeOffset AskedAt, DateTimeOffset ExpiresAt,
    DateTimeOffset? AnsweredAt = null, bool InBox = false, DateTimeOffset? NotAfter = null, string? Target = null,
    string? Reason = null, string? Said = null, IReadOnlyList<FixOption>? Options = null);

/// <summary>The file: live records plus the prints of pruned ones.</summary>
internal sealed record ApprovalFile(List<Approval> Items, List<string> Used);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(ApprovalFile))]
internal sealed partial class ApprovalJson : JsonSerializerContext;
