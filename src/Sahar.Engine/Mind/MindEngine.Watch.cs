using Sahar.Core.Mind.Initiative;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Protocol;
using Sahar.Engine.Diagnostics;

namespace Sahar.Engine.Mind;

/// <summary>
/// 0.30 the pages he asked her to watch: the book is here, the Mind opens the page and answers with fingerprints of its lines
/// (the page's words never come here). What is new is said when her moment allows, at most one line a day for a page.
/// Logs: counts and codes, never a link or a label.
/// </summary>
internal sealed partial class MindEngine
{
    private static readonly TimeSpan LookLimit = TimeSpan.FromMinutes(3);
    private WatchBook? _watches;   // her personal box is there after AttachChat
    private (string Id, DateTimeOffset At)? _look;   // one page at a time

    internal WatchBook Watches => _watches ??= new WatchBook(_box, () => DateTimeOffset.Now);

    partial void AttachWatch()
    {
        Received += OnWatch;
        // 0.32.0 «محلي فقط»: a look in progress is dropped, and her Mind stops reading a link at once
        SettingsChanged += s => Ui.TryEnqueue(() => Safe(() =>
        {
            if (!s.MindLocalOnly) return;
            _look = null;
            SendIfRunning(new MindMsg { T = "learn", Op = "poke" });
        }));
        if (!TestMode) return;
        Pipe.Register("watch-now", _ => new PipeReply(true, "did=" + LookTick(all: true)));
        Pipe.Register("watch-say", _ => new PipeReply(true, "did=" + SayPages(DateTimeOffset.Now)));
    }

    /// <summary>Each minute (the work timer): the page that is due is looked at, when there is a network.</summary>
    private string LookTick(bool all = false)
    {
        if (!Settings().MindEnabled) return "off";
        if (Settings().MindLocalOnly) { _look = null; return "local-only"; }   // 0.32.0: dropped, not counted: she never says the page fails
        if (_look is { } l)
        {
            if (DateTimeOffset.Now - l.At < LookLimit) return "looking";
            _look = null;
            Watches.Looked(l.Id, null);   // a Mind that died never answers
        }
        if (!System.Net.NetworkInformation.NetworkInterface.GetIsNetworkAvailable()) return "offline";
        if ((Watches.Due() ?? (all ? Watches.Live.FirstOrDefault() : null)) is not { } page) return "none";
        if (!Send(new MindMsg { T = "watch", Id = page.Id, Text = page.Url })) return "no-mind";
        _look = (page.Id, DateTimeOffset.Now);
        return "asked";
    }

    private void OnWatch(MindMsg m)
    {
        if (m.T != "watch" || m.Id is not { } id || _look?.Id != id) return;
        _look = null;
        if (Settings().MindLocalOnly) return;   // her Mind may have refused it
        bool news = Watches.Looked(id, m.Ok == true ? m.Data ?? "" : null);   // ok with no long line: opened, not failed
        Log.Write($"mind: watch {(m.Ok != true ? "unreachable" : news ? "news" : "same")}");
    }

    /// <summary>What changed, or a page that keeps failing: one line, in a calm moment even with her initiative off (he asked for it),
    /// to his phone only when he is away (never past a pause). While the morning line is due, it carries them here. Null: nothing said.</summary>
    private string? SayPages(DateTimeOffset now)
    {
        if (_workSaid is { } said && now - said < BetweenWork) return null;
        var inputs = JobGate();
        bool off = inputs.Level == InitiativeLevel.Off;
        var gate = _gate.Check(off ? inputs with { Level = InitiativeLevel.Normal } : inputs);
        bool here = gate.Open;
        if (!here && gate.ClosedBy is not ("away" or "locked")) return null;
        if (here && !off && _workMemo is { } memo && WorkNews.MorningDue(now, memo.Morning)) return null;
        var news = Watches.Unsaid();
        if (news.Count > 0)
        {
            var line = WatchRules.Line(news);
            if (here)
            {
                SayWork(line, now);
                Sahar.Core.Mind.Log.OwnDecisions.Add(_log, "page");   // 0.31 (outside: «reach» below)
            }
            else if (!ReachHim("page", line)) return null;
            Watches.Said(news);
            Log.Write(FormattableString.Invariant($"mind: watch said {news.Count}{(here ? "" : " outside")}"));
            return "page";
        }
        if (!here || Watches.Lost() is not { Count: > 0 } lost) return null;
        SayWork(WatchRules.LostLine(lost[0]), now);
        Sahar.Core.Mind.Log.OwnDecisions.Add(_log, "page");
        Watches.SaidLost([lost[0]]);
        Log.Write("mind: watch lost said");
        return "page-lost";
    }
}
