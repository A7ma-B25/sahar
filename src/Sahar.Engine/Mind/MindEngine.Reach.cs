using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Reach;
using Sahar.Core.Mind.Voice;
using Sahar.Core.Protocol;
using Sahar.Core.Settings;
using Sahar.Engine.Diagnostics;

namespace Sahar.Engine.Mind;

/// <summary>
/// 0.30 «بتوصلني من برا»: his line from Telegram (Hermes → the relay → her Mind → here) is a turn with almost no tools; her words
/// go back the way it came and are never drawn or said on the laptop. His own line on the laptop comes first.
/// </summary>
internal sealed partial class MindEngine
{
    private string? _outsideTurn;

    private readonly ReachOut _reach = new();
    private readonly Queue<bool> _reachOwn = new();   // each line on its way, in order: true = she decided it herself
    private Windows.System.DispatcherQueueTimer? _reachTimer;
    private string _reachStatus = "-";   // the last line to him: a code and when

    partial void AttachReach()
    {
        Pipe.Register("reach-op", r =>
        {
            if (Arg(r, "op") != "test") return new PipeReply(false, "bad reach op");
            if (!Settings().ReachOn()) return new PipeReply(true, "ok=false");
            _reachStatus = "sending";
            bool sent = Send(new MindMsg { T = "reach", Text = ReachOut.TestLine });   // his own press: not counted
            if (sent) _reachOwn.Enqueue(false);
            Log.Write($"mind: reach test{(sent ? "" : ", no mind")}");
            return new PipeReply(sent, sent ? "ok=true" : "no mind");
        });
        Pipe.Register("reach-status", _ => new PipeReply(true, $"on={Settings().ReachOn().ToString().ToLowerInvariant()} last={_reachStatus} mind={MindUp.ToString().ToLowerInvariant()}"));
        // His line can only reach a running Mind: with «بتوصلني من برا» on it is started, and started again if it went.
        _reachTimer = Ui.CreateTimer();
        _reachTimer.Interval = TimeSpan.FromSeconds(TestMode ? 5 : 60);
        _reachTimer.Tick += (_, _) => Safe(() =>
        {
            if (Settings().ReachOn() && !MindUp && Send(new MindMsg { T = "job-op", Op = "resume" })) Log.Write("mind: started for the outside door");
        });
        _reachTimer.Start();
    }

    /// <summary>A line of hers to him, when he is not at the laptop (she already said it here too). Logged: what kind, never the line.</summary>
    internal bool ReachHim(string kind, string text)
    {
        var now = DateTimeOffset.Now;
        if (!_reach.May(Settings().ReachOn(), Idle.Away || SessionLocked(), QuietHours(), now)) return false;
        if (!Send(new MindMsg { T = "reach", Text = Address.For(Address.You, ChatWords(text)) })) return false;
        _reach.Sent(now);
        _reachOwn.Enqueue(kind is "page" or "decision");   // 0.31: a reminder and a research are his
        Log.Write($"mind: reach {kind}");
        return true;
    }

    private void OnReach(MindMsg m)
    {
        if (m.T == "reach-status")
        {
            if (_reachOwn.TryDequeue(out bool own) && own && m.Data == "ok") Sahar.Core.Mind.Log.OwnDecisions.Add(_log, "reach");   // only what Hermes really sent
            _reachStatus = (m.Data ?? "-") + "@" + DateTimeOffset.Now.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture);
            return;
        }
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
        if (!Settings().ReachOn()) { OutsideSay(id, OutsideDoor.Off, "off"); return; }   // review M4: he closed the door meanwhile
        OutsideSay(id, text.Trim().Length == 0 ? OutsideDoor.Late : text, "answered");
    }

    private void OutsideForget()
    {
        if (_outsideTurn is not { } id) return;
        _outsideTurn = null;
        _turns.Remove(id);
        Forget(id);
    }

    /// <summary>Review I1: her Mind went and no new one is up: what was running there never ends by itself. 1ب: her ear («عم اسمع»), her
    /// voice, a glance and a look too, each through its own message, so every screen that follows it is told.</summary>
    private void TurnsGone()
    {
        _reachOwn.Clear();
        lock (_mindGate) if (_outbox is not null) return;
        OutsideForget();
        (_voiceTurn, _feed) = (null, null);   // first: her line is read, not spoken (speaking would start her brain again, in a loop if it keeps falling)
        if (_chatTurn is { } id) Raise(new MindMsg { T = "error", Id = id, Error = "gone" });
        if (_dig is { } dig) Raise(new MindMsg { T = "error", Id = dig.Id, Error = "gone" });
        if (Ear != EarPhase.Off) Raise(new MindMsg { T = "ear-state", Phase = EarPhase.Off });
        if (Dictating) Raise(new MindMsg { T = "heard", Op = "dictate", Ok = false, Error = "failed" });   // 25/12: his words went with it; she may speak again
        if (Speaking) Raise(new MindMsg { T = "speaking", Phase = "off" });
        foreach (var look in new[] { _glanceId, _deepId })
            if (look is not null) Raise(new MindMsg { T = "seen", Id = look, Ok = false, Error = "mind-gone" });
    }

    private void OutsideSay(string id, string text, string how)
    {
        SendMind(new MindMsg { T = "outside-said", Id = id, Text = text });
        Log.Write($"mind: outside {how}");
    }
}
