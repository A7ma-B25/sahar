using System.Text.Json;
using Sahar.Core.Mind.Approvals;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Nucleus;
using Sahar.Core.Settings;
using Sahar.Core.Teams;
using Sahar.Engine.Diagnostics;

namespace Sahar.Engine.Mind;

// 26/12 «القلب» (spec 2026-12-26-sahar-core-design): the seven as he meets them — one card for the whole job, a live line, the file. The card is an
// ordinary request in the approval book: unanswered it waits in «الصندوق» for a day, one answer wins, and his yes carries the print of the plan he
// read. Logs: codes only.
internal sealed partial class MindEngine
{
    private void CoreSeen(MindMsg m)
    {
        if (m.Id is not { } run && m.Op != "now") return;
        switch (m.Op)
        {
            case "ask" when CoreWire.Ask(m) is { } ask: CoreAsk(m.Id!, ask.Plan, ask.Print); break;
            case "now": Chat?.Live(m.Id, CoreWords.Now(m.Phase)); break;
            case "ready":
                var (caught, left) = CoreWire.Challenger(m.Error);
                var line = CoreWords.Ready(caught, left, file: m.Data is { Length: > 0 });
                Chat?.TeamCard(line, new TeamCardData(m.Id!, (m.Text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries), m.Data ?? "", Core: true));
                Log.Write("core: card shown");
                JobSay(line, chat: false);
                Feel("task.done");
                break;
            case "failed":
                CardGone(m.Id!);
                Log.Write("core: failed " + Code(m.Error));
                JobSay(CoreWords.Failed(m.Error));
                Feel("task.failed");
                break;
            case "stopped": CardGone(m.Id!); JobSay(CoreWords.Stopped); break;
        }
    }

    /// <summary>Its job ended while the card waited: the card goes with it, here and in «الصندوق», so no later yes promises what nobody does.</summary>
    private void CardGone(string run)
    {
        foreach (var a in _approvals.Pending().Where(p => p.Tool == CoreWire.Go && p.Turn.TurnId == run))
        {
            _approvals.Settle(a.Id, ApprovalState.Dropped);
            _ask.Withdraw(a.Id);
        }
    }

    private void CoreAsk(string run, CorePlan plan, string print)
    {
        var args = CoreWire.Args(run, print);
        switch (CoreWire.Before(_approvals.Recent(), args))
        {
            case CardStep.Shown: return;   // the card he has, or the one in «الصندوق», is this plan's
            case CardStep.Yes: Log.Write("core: said yes before"); Send(new MindMsg { T = "core-op", Op = "go", Id = run, Data = print }); return;
            case CardStep.No: Log.Write("core: said no before"); Send(new MindMsg { T = "core-op", Op = "no", Id = run }); return;
        }
        var text = CoreWords.Card(plan);
        var a = _approvals.Open(new ToolCall(CoreWire.Go, args), ApprovalKind.Wait, new ApprovalTurn(run, "core", ActSource.User, false, null, false), text);
        if (a is null) { Log.Write("core: card not kept"); JobSay(ToolTemplates.Failed); Send(new MindMsg { T = "core-op", Op = "no", Id = run }); return; }
        Log.Write("core: card asked");
        _ask.Ask(Address.ToYou(text), yes => Safe(() =>
        {
            var (r, first) = _approvals.Answer(a.Id, yes);
            if (first && r is not null) CoreAnswered(r, yes);
        }), key: a.Id, timedOut: () => Safe(() =>
        {
            _approvals.ToBox(a.Id);
            Log.Write("approval: to-box");
            JobSay(CoreWords.ToBox);
        }), waits: true, whole: true);
    }

    /// <summary>His answer, from the card or from «الصندوق»: a yes goes with the print of exactly the plan he read.</summary>
    private void CoreAnswered(Approval a, bool yes)
    {
        using var args = JsonDocument.Parse(a.Args);
        if (EngineToolsText(args.RootElement, "run") is not { } run || EngineToolsText(args.RootElement, "print") is not { } print) return;
        bool sent = Send(new MindMsg { T = "core-op", Op = yes ? "go" : "no", Id = run, Data = yes ? print : null });
        if (yes) _approvals.Settle(a.Id, sent ? ApprovalState.Done : ApprovalState.Failed, sent ? null : "failed");
        Log.Write($"core: {(yes ? "yes" : "no")}{(sent ? "" : " not sent")}");
        Chat?.JobLine(Address.ToYou(!sent ? ToolTemplates.Failed : yes ? CoreWords.Went : CoreWords.Refused));
    }

    private static string? EngineToolsText(JsonElement o, string name) => o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
