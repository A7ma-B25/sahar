using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Log;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Reach;
using Sahar.Engine.Diagnostics;

namespace Sahar.Engine.Mind;

/// <summary>
/// 0.30 «بتوصلني من برا»: his line from Telegram (Hermes → the relay → her Mind → here) is a turn with almost no tools; her words
/// go back the way it came and are never drawn or said on the laptop. His own line on the laptop comes first.
/// </summary>
internal sealed partial class MindEngine
{
    private string? _outsideTurn;

    private void OnReach(MindMsg m)
    {
        if (m.T != "outside" || m.Id is not { } id) return;
        if (m.Op == "gone")
        {
            if (id == _outsideTurn) OutsideForget();
            return;
        }
        if (!Settings().ReachOn()) { OutsideSay(id, OutsideDoor.Off, "off"); return; }
        if (_chatTurn is not null || _outsideTurn is not null || Asking) { OutsideSay(id, OutsideDoor.Busy, "busy"); return; }
        Feel("talked");
        if (_awaitingAnswerSince is not null) { _awaitingAnswerSince = null; _dismissed = 0; }
        _outsideTurn = id;
        _turns[id] = (ActSource.User, Clip(m.Text, 60), "outside");
        _links[id] = [];
        Log.Write("mind: turn outside");
        if (!SendMind(new MindMsg { T = "turn", Id = id, Source = "chat", Outside = true, Text = m.Text, Situation = Moment() })) OutsideEnd(OutsideDoor.Busy);
    }

    private void OutsideEnd(string text)
    {
        if (_outsideTurn is not { } id) return;
        OutsideForget();
        OutsideSay(id, text.Trim().Length == 0 ? OutsideDoor.Late : text, "answered");
    }

    private void OutsideForget()
    {
        if (_outsideTurn is not { } id) return;
        _outsideTurn = null;
        _turns.Remove(id);
        Forget(id);
    }

    private void OutsideSay(string id, string text, string how)
    {
        SendMind(new MindMsg { T = "outside-said", Id = id, Text = text });
        Log.Write($"mind: outside {how}");
    }
}
