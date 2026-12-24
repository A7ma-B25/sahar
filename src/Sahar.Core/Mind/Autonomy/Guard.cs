using System.Text.Json;
using Sahar.Core.Link;
using Sahar.Core.Mind.Reach;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Mind.Autonomy;

/// <summary>2أ: what the engine reads for one call, handed in as data. <see cref="Context"/> is the turn's senses; the
/// guard sets its <c>Tainted</c> and <c>Line</c> itself, as <c>HandleCall</c> did.</summary>
public sealed record GuardInput(
    string TurnKind, ActSource Source, bool Tainted, bool LinkTurn, string? Line,
    AutonomyContext Context, bool HisTimerRunning, bool MusicPauseForCall,
    Func<string?> GateClosedBy,          // asked only when today's code asks it (Self, not refused, not the call pause)
    Func<string, bool> LinkFromHim)      // HandsRules.FromHim for web.open / watch.add, today's arguments
{
    /// <summary>«محلي فقط» now, for a link turn; closed unless the engine says it is off.</summary>
    public bool LocalOnly { get; init; } = true;
}

/// <summary><see cref="Error"/> is "invalid" or "unavailable" when the call failed validation (then Refuse);
/// <see cref="Check"/> is the registry's own code, for the log line.</summary>
public sealed record GuardResult(Verdict Verdict, string? Reason, string? PointTo, ToolSpec? Spec, ActionClass Class, string? Error,
    string? Check = null);

/// <summary>2أ (spec §5.2): allow / ask / refuse for one tool call, moved from the engine's <c>HandleCall</c> in the
/// same order with the same strings: validate → link from him → policy → link turn → outside → gate → his timer. Pure.</summary>
public static class Guard
{
    /// <summary>No turn, a draft (words only) or a find (page text is read with no tools): every call is refused.</summary>
    public static bool TurnRefuses(string? turnKind) => turnKind is null or "draft" or "find";

    public static GuardResult Check(IToolRegistry registry, IAutonomyPolicy policy, ToolCall call, GuardInput input)
    {
        var check = registry.Validate(call);
        if (!check.Ok)
            return new(Verdict.Refuse, null, null, null, ActionClass.C, check.Error == ToolRegistry.Invalid ? "invalid" : "unavailable", check.Error);
        var spec = registry.Announced.First(t => t.Name == call.Tool);
        var cls = registry.ClassOf(call);
        // 0.23 spec §5: a link opens without asking only when it came from him in this turn (not a page, a file, a tool).
        if (call.Tool is "web.open" or "watch.add" && !input.LinkFromHim(Url(call) ?? ""))
            cls = ActionClass.B;
        var ctx = input.Context with { Tainted = input.Tainted, Line = input.LinkTurn ? null : input.Line };   // 0.19: untrusted output → ask again
        var d = policy.Decide(spec, call, cls, input.Source, ctx);
        if (input.LinkTurn)
        {
            // 0.21 review I1: in a link turn his MCP servers never run, and whatever she would just do she asks him first.
            var v = LinkTurns.Decide(d.Verdict, link: true, spec.Source, input.LocalOnly);
            if (v != d.Verdict) d = new AutonomyDecision(v, "link");
        }
        if (input.TurnKind == "outside" && OutsideDoor.Guard(call.Tool, d.Verdict) is var v2 && v2 != d.Verdict)
            d = new AutonomyDecision(v2, "outside", OutsideDoor.NeedsYou);   // 0.30: from outside nothing asks him, and only the few tools
        if (input.Source == ActSource.Self && d.Verdict != Verdict.Refuse && !input.MusicPauseForCall && input.GateClosedBy() is { } closedBy)
            d = new AutonomyDecision(Verdict.Refuse, "gate:" + closedBy);   // her own action waits for a calm moment, re-checked now
        if (d.Verdict == Verdict.Act && AutonomyPolicy.AsksOverHisTimer(call.Tool, input.Source) && input.HisTimerRunning)
            d = new AutonomyDecision(Verdict.Ask, "his-timer");   // his timer: replaced or stopped only by his own line, or his yes
        return new(d.Verdict, d.Reason, d.PointTo, spec, cls, null);
    }

    private static string? Url(ToolCall c) =>
        c.Args.ValueKind == JsonValueKind.Object && c.Args.TryGetProperty("url", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
