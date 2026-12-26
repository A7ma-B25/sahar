using System.Text.Json;
using Sahar.Core.Mind.Approvals;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Log;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Protocol;
using Sahar.Engine.Diagnostics;
using Sahar.Engine.Mind.Tools;

namespace Sahar.Engine.Mind;

// 2ب (spec §8.3): every ask goes through the approval book before its card shows; one answer wins; a wait outlives
// its turn in the book and runs later with no turn. Logs carry codes only (no tool text, args or request id).
internal sealed partial class MindEngine
{
    private ApprovalBook _approvals = null!;
    private readonly HashSet<string> _askTurns = [];   // this run's turns that opened a request (turn ids restart with the engine)

    /// <summary>For the «الصندوق» page.</summary>
    public IReadOnlyList<Approval> ApprovalsPending() => _approvals?.Pending() ?? [];
    public IReadOnlyList<Approval> ApprovalsRecent() => _approvals?.Recent() ?? [];

    /// <summary>His answer on the «الصندوق» page: only a request already in the box (one still on a card is the card's).
    /// False when it did not move (answered, expired, changed, or the box would not save).</summary>
    public bool AnswerFromBox(string id, bool yes)
    {
        if (_approvals?.Pending().FirstOrDefault(r => r.Id == id) is not { InBox: true }) return false;
        var (a, first) = _approvals.Answer(id, yes);
        if (!first || a is null) { Log.Write(a is { State: ApprovalState.Refused, Reason: "changed" } ? "approval: refused changed" : "approval: not moved"); return false; }
        if (a.Kind == ApprovalKind.Question) { Log.Write(yes ? "approval: suggestion yes" : "approval: suggestion no"); return true; }   // recorded only: nothing is enqueued
        Ui.TryEnqueue(() => Safe(() =>
        {
            if (yes) { RunLate(a); return; }
            Log.Write("approval: no late");
            if (a.Tool == Sahar.Core.Nucleus.CoreWire.Go) { CoreAnswered(a, false); return; }
            using var args = JsonDocument.Parse(a.Args);
            Append(a.Tool, new ToolCall(a.Tool, args.RootElement.Clone()), a.Turn.Source, a.Turn.Line, ActionOutcome.AskedNo, null, "سألتك: " + a.Question);
            SayLate(ToolTemplates.AskedNo);
        }));
        return true;
    }

    /// <summary>2هـ-2: his pick on a memory fix in the box. One pick, one exact change, only if nothing it names moved since the
    /// question was built; the executor is <see cref="Sahar.Core.Mind.Memory.MemoryFix.Apply"/> on this engine's store, never a
    /// tool (nothing for the brain to call, no late run). Null when it was done; else the page's reason: "changed" (something it
    /// names moved since, nothing was changed) or "answered" (it did not move: answered, expired, bad pick) or "unavailable" (her memory is not open)
    /// or "failed" (her memory could not be written: nothing was changed, and it is settled as Failed "failed", never Refused, so the tidy asks again).</summary>
    public string? AnswerFixFromBox(string id, int pick)
    {
        if (_approvals?.Pending().FirstOrDefault(r => r.Id == id) is not { InBox: true, Kind: ApprovalKind.MemoryFix }) return "answered";
        if (_memory is null) { Log.Write("approval: fix refused unavailable"); return "unavailable"; }   // nothing consumed: the ask stays pending
        var (a, opt, first) = _approvals.Choose(id, pick);
        if (!first || opt is null)
        {
            bool changed = a is { State: ApprovalState.Refused, Reason: "changed" };
            Log.Write(changed ? "approval: fix refused changed" : "approval: not moved");
            return changed ? "changed" : "answered";
        }
        bool applied;
        try { applied = Sahar.Core.Mind.Memory.MemoryFix.Apply(opt, _memory); }
        catch (Exception)   // the pick is already Done in the book: it must not stay Done when nothing was written
        {
            _approvals.Settle(id, ApprovalState.Failed, "failed");
            Log.Write("approval: fix failed");
            return "failed";
        }
        if (!applied)
        {
            _approvals.Settle(id, ApprovalState.Refused, "changed");   // something it names moved (or the store would not): nothing was changed
            Log.Write("approval: fix refused changed");
            return "changed";
        }
        Log.Write($"memory: fix done strike={opt.Strike.Count} confirm={opt.Confirm.Count}");
        return null;
    }

    /// <summary>One-time tokens of the last <c>approvals-list</c>, by request id (engine memory only).</summary>
    private readonly Dictionary<string, string> _boxTokens = new(StringComparer.Ordinal);

    // ---- «الصندوق» for the settings app (spec §8.4): only his click, in her settings app in front, answers (ApprovalGate) ----

    private void RegisterApprovalCommands()
    {
        string settings = Sahar.Engine.Host.SettingsLauncher.ExePath;
        Pipe.Register("approvals-list", r =>
        {
            var box = ApprovalView.Box(ApprovalsPending());
            bool tokens = ApprovalGate.GetsTokens(r.ClientPath, settings, TestMode);   // anyone else: the list, no tokens, his kept
            if (tokens)
            {
                _boxTokens.Clear();
                foreach (var a in box) _boxTokens[a.Id] = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(16));
            }
            var json = ApprovalView.Json(box, ApprovalsRecent(), tokens ? _boxTokens : new Dictionary<string, string>());
            return new PipeReply(true, "json64=" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json)));
        });
        // ok=true means his answer was taken: a yes runs later (on Ui), so stale/guard show in the list, not here.
        Pipe.Register("approvals-answer", r =>
        {
            if (r.Args?.TryGetValue("id", out var id) != true || r.Args.TryGetValue("token", out var token) != true)
                return new PipeReply(false, "bad approvals-answer");
            // exactly one of: yes (true|false), or pick (the index of a memory fix's option)
            bool hasYes = r.Args.TryGetValue("yes", out var yes) && yes is "true" or "false";
            bool hasPick = r.Args.TryGetValue("pick", out var ps) && int.TryParse(ps, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out _);
            if (hasYes == hasPick) return new PipeReply(false, "bad approvals-answer");
            string? why = ApprovalGate.Why(r.ClientPath, settings, r.ClientPid, Native.WindowProcessId(Native.GetForegroundWindow()), TestMode,
                    _linkTurns.Count > 0, () => TokenOk(id!, token!))
                ?? (hasPick ? AnswerFixFromBox(id!, int.Parse(r.Args["pick"], System.Globalization.CultureInfo.InvariantCulture))
                    : AnswerFromBox(id!, yes == "true") ? null : "answered");
            Log.Write(why is null ? "approval: box answered" : $"approval: box refused {why}");
            return new PipeReply(true, why is null ? "ok=true" : "ok=false why=" + why);
        });
    }

    /// <summary>The token the last list made for this id; used up by any try, right or wrong.</summary>
    private bool TokenOk(string id, string token) =>
        _boxTokens.Remove(id, out var made) && System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(
            System.Text.Encoding.UTF8.GetBytes(made), System.Text.Encoding.UTF8.GetBytes(token));

    private void NewApprovals()
    {
        _approvals = new ApprovalBook(_box, () => DateTimeOffset.Now);
    }

    /// <summary>A new run: moments of the last run are dropped; its waits are in the box now (their cards are gone).</summary>
    private void ApprovalsStarted()
    {
        _approvals.Restarted();
        if (_approvals.TakeDamaged()) Log.Write("approval: damaged book kept aside");
        foreach (var a in _approvals.Pending().Where(r => !r.InBox)) _approvals.ToBox(a.Id);
    }

    /// <summary>The record for an Ask verdict, written before the card shows; null when the box cannot be written (the
    /// ask then stays a moment in memory, as before 2ب).</summary>
    private Approval? OpenApproval(string turnId, ToolCall call, ToolSpec spec, (ActSource Source, string? Line, string Kind) turn,
        bool link, bool tainted, string question)
    {
        var kind = ApprovalRules.KindFor(spec, turn.Source, link);
        DateTimeOffset? notAfter = null;
        string? target = null;
        if (kind == ApprovalKind.Wait)
        {
            (call, notAfter, target) = ApprovalRules.Pin(call, DateTimeOffset.Now, n => Watches.Live is var live && n >= 1 && n <= live.Count ? live[n - 1].Id : null);
            // The box's line says what it will do, as pinned (the reminder's clock time, the watched page's name).
            question = ToolTemplates.Question(call, Watches.Live.FirstOrDefault(w => w.Id == target)?.Label);
        }
        bool fromHim = EngineTools.Str(call, "url") is { } url && Sahar.Core.Mind.Hands.HandsRules.FromHim(url, _links.GetValueOrDefault(turnId) ?? [], tainted);
        var a = _approvals.Open(call, kind, new ApprovalTurn(turnId, turn.Kind, turn.Source, tainted, turn.Line, fromHim), question, notAfter, target);
        if (a is null) return null;
        _askTurns.Add(turnId);
        Log.Write($"approval: ask kind={(kind == ApprovalKind.Wait ? "wait" : "moment")}");
        return a;
    }

    /// <summary>The card's answer through the book, and what its timeout does. One answer wins; a moment's yes for a
    /// dead turn runs nothing; a wait's yes after its turn runs late; a moment's timeout is «خلص وقتو» and still a «لا»
    /// to the brain; a wait's timeout goes to the box. <paramref name="now"/> is what the answer did before 2ب.</summary>
    private (Action<bool> Answer, Action? TimedOut) Answered(Approval? a, string turnId, int n, Action<bool> now)
    {
        if (a is null)   // box unwritable: the old in-memory way, but a yes after the turn died runs nothing (as the book's dropped case)
            return (yes =>
            {
                if (yes && !_turns.ContainsKey(turnId)) { Log.Write("approval: dropped dead-turn"); return; }
                now(yes);
            }, null);
        void Answer(bool yes)
        {
            var (r, first) = _approvals.Answer(a.Id, yes);
            if (r is { State: ApprovalState.Expired }) { if (yes) TooLate(); else Expired(); return; }   // past its card's two minutes
            if (!first || r is null)
            {
                Log.Write(r is { State: ApprovalState.Refused, Reason: "changed" } ? "approval: refused changed" : "approval: not moved");
                if (_turns.ContainsKey(turnId)) Reply(turnId, n, false, "refused", ToolTemplates.Failed);   // the brain still waits for this call
                return;
            }
            if (yes && !_turns.ContainsKey(turnId))
            {
                if (r.Kind == ApprovalKind.Wait) { RunLate(r); return; }
                _approvals.Settle(r.Id, ApprovalState.Dropped);
                Log.Write("approval: dropped dead-turn");
                return;
            }
            now(yes);
        }
        void Expired()
        {
            _approvals.Settle(a.Id, ApprovalState.Expired);
            Log.Write("approval: expired");
            now(false);
        }
        // His yes came just after the book's clock: never «ما وافقت» (he did agree); nothing ran, and she says why.
        void TooLate()
        {
            _approvals.Settle(a.Id, ApprovalState.Expired);
            Log.Write("approval: expired");
            if (_turns.ContainsKey(turnId)) Reply(turnId, n, false, "expired", ToolTemplates.TooLate);
        }
        void ToBox()
        {
            _approvals.ToBox(a.Id);
            Log.Write("approval: to-box");
            Reply(turnId, n, false, "in-box", ToolTemplates.ToBox);
        }
        return (Answer, () => Safe(a.Kind == ApprovalKind.Wait ? ToBox : Expired));
    }

    /// <summary>A run ended for an approved request (in its turn): Approved → Done or Failed.</summary>
    private void Ran(string? approval, ToolOutcome o)
    {
        if (approval is not null) _approvals.Settle(approval, o.Ok ? ApprovalState.Done : ApprovalState.Failed, o.Ok ? null : "failed", o.Summary);
    }

    /// <summary>The turn ended (Forget): its moments are dropped, its waits go to the box, their cards go.</summary>
    private void TurnGone(string turnId)
    {
        if (_approvals is null || !_askTurns.Remove(turnId)) return;
        foreach (var a in _approvals.Pending().Where(r => r.Turn.TurnId == turnId && !r.InBox))
        {
            if (a.Kind == ApprovalKind.Moment)
            {
                _approvals.Settle(a.Id, ApprovalState.Dropped);
                Log.Write("approval: dropped dead-turn");
            }
            else
            {
                _approvals.ToBox(a.Id);
                Log.Write("approval: to-box");
                SayLate(ToolTemplates.ToBoxNamed(ToolTemplates.Thing(a.Tool)));
            }
            _ask.Withdraw(a.Id);
        }
    }

    /// <summary>His yes came after the turn (the box, or a wait's card): the meaning and the guard again, then the run
    /// with no turn; her line says what ran and when he was asked.</summary>
    private void RunLate(Approval a)
    {
        if (a.Kind == ApprovalKind.Question) return;   // second wall: a question never runs
        if (a.Tool == Sahar.Core.Nucleus.CoreWire.Go) { CoreAnswered(a, true); return; }   // «القلب»: no tool; his yes goes to the seven with the print he saw
        var call = ApprovalRules.Unpin(a, DateTimeOffset.Now, WatchIndexOf);
        if (call is null)
        {
            _approvals.Settle(a.Id, ApprovalState.Failed, "stale");
            Log.Write("approval: stale");
            SayLate(ToolTemplates.Stale);
            return;
        }
        if (!ApprovalRules.LateOk(_registry, _policy, a, call, Context(a.Turn.TurnKind), _tools.HisTimerRunning))
        {
            _approvals.Settle(a.Id, ApprovalState.Refused, "guard");
            Log.Write("approval: refused guard");
            SayLate(ToolTemplates.LateRefused);
            return;
        }
        if (_tools.Get(call.Tool) is not { } tool)
        {
            _approvals.Settle(a.Id, ApprovalState.Failed, "failed");
            SayLate(ToolTemplates.Unavailable);
            return;
        }
        Log.Write("approval: yes late");
        _tools.Source = a.Turn.Source;
        tool.RunAsync(call).ContinueWith(t => Ui.TryEnqueue(() => Safe(() =>
        {
            var o = t.IsCompletedSuccessfully ? t.Result : ToolOutcome.Fail("failed", ToolTemplates.Failed);
            Log.Write($"mind: ran {LogName(call.Tool)} {(o.Ok ? "ok" : o.Error ?? "failed")}");
            Append(call.Tool, call, a.Turn.Source, a.Turn.Line, o.Ok ? ActionOutcome.AskedYes : ActionOutcome.Failed, o.UndoToken,
                o.Ok ? o.Summary : "ما زبطت: " + ToolTemplates.Done(call));
            _approvals.Settle(a.Id, o.Ok ? ApprovalState.Done : ApprovalState.Failed, o.Ok ? null : "failed", o.Summary);
            if (!tool.Spec.ReadOnly) Feel(o.Ok ? "task.done" : "task.failed");
            SayLate(o.Ok ? ToolTemplates.LateDone(o.Summary, a.AskedAt.ToLocalTime()) : o.Summary);
        })), TaskScheduler.Default);
    }

    private int? WatchIndexOf(string id)
    {
        var live = Watches.Live;
        for (int i = 0; i < live.Count; i++) if (live[i].Id == id) return i + 1;
        return null;
    }

    /// <summary>Her line with no turn: in the chat (its conversation keeps it), else in her bubble.</summary>
    private void SayLate(string line)
    {
        var said = Sahar.Core.Settings.Address.For(Sahar.Core.Settings.Address.You, line);
        if (Chat is { } chat) chat.Said(ChatWords(said));
        else Speech.Say(Words(said));
    }
}
