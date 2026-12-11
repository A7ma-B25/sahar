using Sahar.Core.Expressions;
using Sahar.Core.Mind.Learn;
using Sahar.Core.Mind.Life;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Protocol;
using Sahar.Engine.Diagnostics;
using Windows.System;

namespace Sahar.Engine.Mind;

// 0.28 «مهاراتي»: the engine decides WHEN she may study what he gave her (the same power rules as her diary; outside the
// 20 minutes, spec §4.3); the Mind reads and studies. Her journal goes first. A chat turn cuts in and the study goes on a
// minute later from the last kept piece. Logs: states, counts and codes — never a source's name.
internal sealed partial class MindEngine
{
    private DispatcherQueueTimer? _learnTimer;
    private bool _learnFace, _learnReading;
    private DateTimeOffset _learnNotBefore;   // after her brain failed, or nothing could be kept: not every minute
    private static readonly TimeSpan LearnRest = TimeSpan.FromMinutes(15);

    partial void AttachLearn()
    {
        Received += m => Safe(() => OnLearn(m));
        _learnTimer = Ui.CreateTimer();
        _learnTimer.Interval = TimeSpan.FromMinutes(1);
        _learnTimer.Tick += (_, _) => Safe(() => LearnTick(force: false));
        if (!TestMode) _learnTimer.Start();   // the UI stage asks with learn-now
        // his page added, deleted or asked again: she looks now
        Pipe.Register("learn-poke", _ =>
        {
            _learnNotBefore = default;
            SendIfRunning(new MindMsg { T = "learn", Op = "poke" });
            return new PipeReply(true, "learn=" + LearnTick(force: false));
        });
        if (TestMode) Pipe.Register("learn-now", _ => new PipeReply(true, "learn=" + LearnTick(force: true)));
    }

    /// <summary>A page of her diary is due and may be written: it goes before any study.</summary>
    private bool JournalFirst(LifeMoment m)
    {
        if (Settings().MindLifeMinutes == 0) return false;
        var job = LifeSchedule.Due(m);
        return job != LifeJob.None && _diary.MayTry(LifeSchedule.DayFor(job, m.Now)) && !BudgetSpent(m.Now);
    }

    private string LearnTick(bool force)
    {
        if (!MindReady()) return "no-mind";
        ForgetLateLife();
        var m = LifeNow();
        if (_learnReading && !LifeSchedule.MayRun(m with { MindBusy = false }))
        {
            // the reading runs outside a job: his game or his film stops it too (what it has is kept)
            _learnReading = false;
            SendIfRunning(new MindMsg { T = "learn", Op = "pause" });
            Log.Write("learn: reading waits");
        }
        if (_lifeId is { } running)
        {
            if (_lifeOp != "study" || force) return "running";
            // his game, his film, a call, a low battery, or her diary's time: the study waits (each piece is kept)
            if (LifeSchedule.MayRun(m with { MindBusy = false }) && !JournalFirst(m)) return "running";
            SendMind(new MindMsg { T = "cancel", Id = running });
            Log.Write("learn: study waits");
            return "waits";
        }
        if (!force && (DateTimeOffset.Now < _learnNotBefore || !LifeSchedule.MayRun(m) || JournalFirst(m))) return "not-now";
        bool open;
        try { open = Library.Open(Sahar.Core.Mind.MindPaths.Learn, KeyWrap.Default).All().Any(s => s.State is SourceState.Queued or SourceState.Studying && !StudyRunner.WaitsForNet(s, Settings().MindLocalOnly)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or MindStoreException) { return "no-library"; }
        if (!open) return "none";
        return SendLife("study", LifeSchedule.Today(m.Now), "{}", null) ? "study" : "no-mind";
    }

    private void OnLearn(MindMsg m)
    {
        if (m.T == "tainted" && m.Id is { } id)
        {
            _tainted.Add(id);
            if (m.Op == "flagged") _flagged.Add(id);   // 2هـ-1: outside text with orders in it reached a brain this turn
            return;
        }
        if (m.T != "learn") return;
        switch (m.Op)
        {
            case "say" when m.Text is { Length: > 0 } line:
                Log.Write($"learn: {m.Kind}");
                JobSay(line, chat: m.Kind != "started");
                if (m.Kind == "done")
                {
                    Feel("task.done");
                    Sahar.Core.Mind.Log.OwnDecisions.Add(_log, "study");   // 0.31: a whole source, not every piece of work that ended well
                }
                break;
            case "progress":
                if (_lifeOp == "study" && _lifeId is not null) _lifeSince = DateTimeOffset.Now;   // it is alive
                StudyFace(m.Phase != StudyRunner.Done);
                break;
            case "added": LearnTick(force: TestMode); break;
            case "reading": _learnReading = true; break;
            case "read":
                _learnReading = false;
                if (m.Error is not null) _learnNotBefore = DateTimeOffset.Now + LearnRest;
                else LearnTick(force: TestMode);
                break;
        }
    }

    /// <summary>The study's job ended (OnLife).</summary>
    private void StudyEnded(MindMsg m)
    {
        StudyFace(false);
        Log.Write($"learn: study {(m.Ok == true ? "ok" : m.Error ?? "failed")}");
        if (m.Ok != true && m.Error is "model" or "bad-output" or "not-kept") _learnNotBefore = DateTimeOffset.Now + LearnRest;
        if (m.Ok == true) Ui.TryEnqueue(() => Safe(() => LearnTick(force: false)));   // the next one, when there is one
    }

    /// <summary>Her reading face while she studies — never over a chat turn's or a research's own face.</summary>
    private void StudyFace(bool on)
    {
        if (on == _learnFace || (on && (_chatTurn is not null || _researchFace))) return;
        _learnFace = on;
        if (_chatTurn is null && !_researchFace) WorkFace(on ? WorkState.Reading : null);
    }
}
