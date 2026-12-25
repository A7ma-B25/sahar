using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sahar.Core.Mind.Tools;

/// <summary>The autonomy class of a tool (spec §3.7). Read tools only report; A is her own reversible world; B leaves it
/// or is harder to undo (always asks); C never decides alone (no such tool exists in 0.14; the class exists so a
/// proposal naming one is refused).</summary>
public enum ActionClass { Read, A, B, C }

public enum ArgType { Int, String, Bool, Enum, Time }

/// <summary>One argument's schema: the same rule builds the model's JSON schema (grammar) and re-validates in Core.</summary>
public sealed record ArgSpec(string Name, ArgType Type, bool Required = true, int? Min = null, int? Max = null,
    int? MaxLength = null, IReadOnlyList<string>? Values = null);

/// <summary>A tool she may propose (spec §3.4): <c>{name, description_ar, args, class, readOnly, undo}</c>.
/// <see cref="Class"/> can depend on the arguments (settings.set: A or B by key): see <see cref="IToolRegistry.ClassOf"/>.
/// 2ج <see cref="HisContent"/> (spec §6ب.3): its output is his (page, screen, clipboard, his files, his day): it never goes to
/// an online brain; her local brain answers from it.
/// 2ب <see cref="Waits"/>: his request for it may wait in the approval book up to a day (spec §2.1).
/// 25/12 <see cref="AsksOnline"/>: under «محلي فقط» this one can only be done by sending his question to an online brain: he is asked
/// every time, whatever the grant, and his yes travels with the answer (<see cref="ToolGrants.Leave"/>).</summary>
public sealed record ToolSpec(string Name, string DescriptionAr, IReadOnlyList<ArgSpec> Args, ActionClass Class,
    bool ReadOnly = false, bool Undoable = false,
    ToolSource Source = ToolSource.Builtin, string? ServerId = null, string? DescriptorHash = null, bool Sensitive = false,
    ToolGrant Grant = ToolGrant.Ask, bool HisContent = false,
    bool Waits = false, bool AsksOnline = false)
{
    /// <summary>0.19: an MCP or media tool runs in the Mind after the engine's yes (the engine only validates, decides, shows).</summary>
    [JsonIgnore] public bool MindSide => Source != ToolSource.Builtin;
}

/// <summary>0.19 spec §5: where a tool comes from. Builtin = her engine abilities; Mcp = a server he added; Media =
/// image.make / voice.make (online providers, run by the Mind); Hermes (0.27 Jarvis) = research.start, handed to Hermes by
/// the Mind's job loop.</summary>
public enum ToolSource { Builtin, Mcp, Media, Hermes }

/// <summary>0.19 spec §5 ToolGrants, per tool, set by him on «الأدوات»: ask every time, always allowed, or read-only
/// («بس بتقرا», never asks). Sensitive tools are always <see cref="Ask"/> (D4).</summary>
public enum ToolGrant { Ask, Always, Read }

/// <summary>A proposed call, as the Mind sends it (args = the JSON object the grammar produced).</summary>
/// <param name="OnlineOk">25/12: he said yes to sending this one online under «محلي فقط» (set from the engine's answer only).</param>
public sealed record ToolCall(string Tool, JsonElement Args, string? Why = null, bool OnlineOk = false);

/// <summary>What the engine did. <see cref="Summary"/> is her truthful confirmation from Core templates (never the
/// model's words); <see cref="Data"/> is the read result as JSON text; <see cref="UndoToken"/> is set while undo
/// is meaningful.</summary>
public sealed record ToolOutcome(bool Ok, string Summary, string? Data = null, string? UndoToken = null, string? Error = null)
{
    public static ToolOutcome Fail(string error, string summary = "") => new(false, summary, Error: error);
}

/// <summary>The re-validation verdict: <see cref="Error"/> is invalid | unknown-tool | not-announced.</summary>
public sealed record ToolCheck(bool Ok, string? Error = null, string? Field = null)
{
    public static readonly ToolCheck Valid = new(true);
}

/// <summary>An ability the engine runs (stream C maps each to existing engine code). Runs on the UI thread.</summary>
public interface ITool
{
    ToolSpec Spec { get; }
    ToolOutcome Run(ToolCall call);
    /// <summary>Reverses a run while it still means something (a timer still running, a note still there). False when
    /// the inverse no longer applies.</summary>
    bool Undo(string undoToken);
}

/// <summary>The tool list (stream C). Announced in hello; the grammar allows only these names; every call is
/// re-validated against the same schema before anything runs.</summary>
public interface IToolRegistry
{
    IReadOnlyList<ToolSpec> Announced { get; }
    ToolCheck Validate(ToolCall call);
    /// <summary>The call's class (args may raise it: settings.set of a B key is B).</summary>
    ActionClass ClassOf(ToolCall call);
    /// <summary>The model's decision JSON schema (spec §3.5) for these tools, as JSON text.</summary>
    string DecisionSchema();
}
