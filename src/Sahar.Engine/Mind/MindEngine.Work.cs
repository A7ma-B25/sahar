using System.Globalization;
using Sahar.Core.Jobs;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Initiative;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Protocol;
using Sahar.Core.Settings;
using Sahar.Core.Text;
using Sahar.Engine.Diagnostics;

namespace Sahar.Engine.Mind;

/// <summary>
/// 0.30 her initiative about his work: one morning line of numbers and, for a research he left without a choice, a line a day later
/// (at most twice). Fixed lines, no brain asked. Laptop lines wait for her moment; out there only the fixed outside line.
/// </summary>
internal sealed partial class MindEngine
{
    private static readonly TimeSpan JobsEvery = TimeSpan.FromMinutes(10), BetweenWork = TimeSpan.FromHours(2);
    private Windows.System.DispatcherQueueTimer? _workTimer;
    private WorkMemo? _workMemo;   // read when first needed: a busy box is tried again
    private DateTimeOffset? _workLooked, _workSaid;

    partial void AttachWork()
    {
        _workTimer = Ui.CreateTimer();
        _workTimer.Interval = TimeSpan.FromMinutes(1);
        _workTimer.Tick += (_, _) => Safe(() => { LookTick(); WorkTick(DateTimeOffset.Now); });
        if (!TestMode) _workTimer.Start();
        // the UI stage: an hour of his day, the same gates
        else Pipe.Register("work-now", r =>
        {
            _workLooked = _workSaid = null;
            if (!int.TryParse(Arg(r, "hour"), NumberStyles.None, CultureInfo.InvariantCulture, out int hour) || hour > 23) return new PipeReply(false, "bad hour");
            var day = DateTimeOffset.Now;
            return new PipeReply(true, $"did={WorkTick(new DateTimeOffset(day.Year, day.Month, day.Day, hour, 30, 0, day.Offset))}");
        });
    }

    private string WorkTick(DateTimeOffset now)
    {
        if (Settings() is not { MindEnabled: true } s) return "off";
        if (SayPages(now) is { } page) return page;   // he asked for it, like a reminder: not her initiative
        if (s.MindInitiative == InitiativeLevel.Off) return "off";
        if ((_workMemo ??= WorkMemo.Load(_box)) is not { } memo) return "locked";
        if (_workSaid is { } said && now - said < BetweenWork) return "spacing";
        var gate = _gate.Check(JobGate());
        bool morning = WorkNews.MorningDue(now, memo.Morning);
        if (!(morning && gate.Open) && _workLooked is { } looked && now - looked < JobsEvery) return "looked";
        bool outside = gate.ClosedBy is "away" or "locked";
        if (!gate.Open && !outside) return gate.ClosedBy ?? "closed";
        if (morning && gate.Open) return Morning(memo, now);
        _workLooked = now;
        if (DecisionNudge.Next(Jobs(), memo, now) is not { } job) return "nothing";
        var next = memo.Nudged(job.Id, now);
        if (gate.Open)
        {
            if (!Keep(next)) return "not-kept";
            SayWork(DecisionNudge.Line(job), now);
            Sahar.Core.Mind.Log.OwnDecisions.Add(_log, "decision");   // 0.31
            Log.Write($"mind: work decision said {job.Id}");
            return "decision";
        }
        if (!ReachHim("decision", DecisionNudge.OutsideLine)) return "not-here";
        Keep(next);
        return "decision-outside";
    }

    private string Morning(WorkMemo memo, DateTimeOffset now)
    {
        if (!Keep(memo with { Morning = DateOnly.FromDateTime(now.DateTime) })) return "not-kept";
        var jobs = Jobs();
        var due = _tools?.RemindersToday(now) ?? [];
        var pages = Watches.Unsaid();
        var facts = new WorkFacts(due.Count, due.Count > 0 ? TimeOnly.FromDateTime(due[0].LocalDateTime) : null,
            jobs.Count(j => j is { State: JobState.Ready, Shown: true, Choice: null } && now - j.Created <= DecisionNudge.Until),
            jobs.Count(j => j.State is JobState.Queued or JobState.Running or JobState.Verifying), pages.Count);
        if (WorkNews.Morning(facts) is not { } line) { Log.Write("mind: work morning, nothing"); return "nothing"; }
        Watches.Said(pages);   // he may ask which: watch.list knows
        SayWork(line, now);
        Sahar.Core.Mind.Log.OwnDecisions.Add(_log, "morning");   // 0.31
        Log.Write(FormattableString.Invariant($"mind: work morning reminders={facts.Reminders} decisions={facts.Decisions} running={facts.Running} pages={facts.Pages}"));
        return "morning";
    }

    private void SayWork(string line, DateTimeOffset now)
    {
        _workSaid = now;
        _lastLine = DateTimeOffset.Now;   // her other initiative waits its gap after this one
        var said = Address.For(Address.You, line);
        Speech.Say(said, comment: true);
        SpeakOwn(said);
    }

    private bool Keep(WorkMemo m)
    {
        if (!m.Save(_box)) { Log.Write("mind: work not kept"); return false; }
        _workMemo = m;
        return true;
    }

    /// <summary>Read only: the Mind is the one writer of the ledger.</summary>
    private static IReadOnlyList<Job> Jobs()
    {
        try { return new JobLedger(MindParts.SecretBox(MindPaths.Jobs), () => DateTimeOffset.Now).All(); }
        catch (Exception e) when (e is MindStoreException or IOException or UnauthorizedAccessException) { return []; }
    }
}
