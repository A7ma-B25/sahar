using System.Globalization;
using System.Text;
using System.Text.Json;
using Sahar.Core.Heart;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Initiative;
using Sahar.Core.Mind.Life;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Protocol;
using Sahar.Engine.Diagnostics;
using Sahar.Core.Protocol;
using Windows.System;

namespace Sahar.Engine.Mind;

// 0.26 «دفتري»: the engine decides WHEN her inner life may run (it owns the senses and the heart); the Mind decides
// WHAT (its local brain, her diary box, the budget). Each minute: a journal after 21:00 (or yesterday's, caught up
// before 21:00); on a strong feeling: a short note. The ideas her day review gives wait in the queue (bug 16).
internal sealed partial class MindEngine
{
    private DispatcherQueueTimer? _lifeTimer;
    private ISecretBox? _lifeBox;
    private DiaryState _diary = DiaryState.Empty;
    private string? _lifeId;               // the life job in flight (one at a time)
    private string? _lifeOp;               // journal | note | study
    private DateOnly _lifeDay;             // the day it writes
    private DateTimeOffset _lifeSince;     // when it was asked (a Mind that died never answers: 20 min, then forgotten)
    private string? _lifeNoteFamily;       // the family of the note in flight
    private HeartEngine? _noteHeart;       // the heart whose Notable we listen to
    private int _lifeSeq;
    private readonly IdeaQueue _ideas = new();

    /// <summary>0.26 bug 16: an idea from her journal waits (Task 7 reads it as a reason to speak).</summary>
    internal IdeaQueue Ideas => _ideas;

    partial void AttachLife()
    {
        _lifeBox = new SecretBox(MindPaths.Life, KeyWrap.Default);
        _diary = DiaryState.Load(_lifeBox);
        if (_diary.LastJournalDay is null)
        {
            // A first start of 0.26, or a lost schedule: her diary itself says when she last wrote.
            try
            {
                var j = JournalStore.Open(MindPaths.Life, KeyWrap.Default);
                var last = j.Days().LastOrDefault(d => j.Day(d)?.Entry is not null);
                if (last != default) _diary = _diary with { LastJournalDay = last };
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or MindStoreException) { }
        }
        Received += OnLife;
        ListenHeart();
        _lifeTimer = Ui.CreateTimer();
        _lifeTimer.Interval = TimeSpan.FromMinutes(1);
        _lifeTimer.Tick += (_, _) => Safe(() => LifeTick(force: false));
        if (!TestMode) _lifeTimer.Start();   // the UI stage asks with life-now
        if (TestMode) RegisterLifeTestCommands();
    }

    private void ListenHeart()
    {
        if (Heart is not { } h || ReferenceEquals(h, _noteHeart)) return;
        if (_noteHeart is { } old) old.Notable -= OnNotable;
        h.Notable += OnNotable;
        _noteHeart = h;
    }

    private LifeMoment LifeNow()
    {
        var now = DateTimeOffset.Now;
        var today = LifeSchedule.Today(now);
        var (_, onBattery, percent) = Battery();
        return new LifeMoment(now, onBattery, percent,
            Fullscreen: Director.Where != Sahar.Core.Brain.FullscreenWhere.None, Video: VideoPlaying(), CallActive: CameraMic.InUse,
            Locked: SessionLocked(), MindBusy: _chatTurn is not null || _lifeId is not null,
            _diary.LastJournalDay, _diary.NotesOn(today), _diary.FamilyOn(today));
    }

    /// <summary>Each minute: is a page due, may she write now, and is her brain there? Returns why not (tests, logs).</summary>
    private string LifeTick(bool force)
    {
        ListenHeart();
        if (Settings().MindLifeMinutes == 0 && !force) return "off";
        if (!MindReady()) return "no-mind";
        ForgetLateLife();
        if (_lifeId is not null) return "running";
        var m = LifeNow();
        var job = force ? LifeJob.Journal : LifeSchedule.Due(m);
        if (job == LifeJob.None) return "not-due";
        var day = LifeSchedule.DayFor(job, m.Now);
        if (!force && !_diary.MayTry(day)) return "tried";
        if (!force && !LifeSchedule.MayRun(m)) return "not-now";
        if (!force && BudgetSpent(m.Now)) return "budget";
        // The heart's marks are today's: a catch-up page has none (the day it writes about is gone from her heart).
        var heart = job == LifeJob.CatchUp ? [] : Heart?.Day ?? [];
        var data = new StringBuilder("{\"day\":\"").Append(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))
            .Append("\",\"catchUp\":").Append(job == LifeJob.CatchUp ? "true" : "false").Append(",\"heart\":[");
        for (int i = 0; i < heart.Count; i++)
        {
            var mk = heart[i];
            if (i > 0) data.Append(',');
            data.Append("{\"at\":\"").Append(mk.At.ToString("HH:mm:ss", CultureInfo.InvariantCulture))
                .Append("\",\"f\":\"").Append(Feelings.Of(mk.Feeling).Wire)
                .Append("\",\"v\":").Append(mk.Value.ToString("0.###", CultureInfo.InvariantCulture))
                .Append(",\"ev\":").Append(JsonSerializer.Serialize(mk.Event, LifeEngineJson.Default.String)).Append('}');
        }
        data.Append("]}");
        return SendLife("journal", day, data.ToString(), null) ? (job == LifeJob.CatchUp ? "catch-up" : "journal") : "no-mind";
    }

    /// <summary>A Mind that died never answers: after 20 quiet minutes its job is forgotten.</summary>
    private void ForgetLateLife()
    {
        if (_lifeId is null || DateTimeOffset.Now - _lifeSince <= TimeSpan.FromMinutes(20)) return;
        _lifeId = null;
        StudyFace(false);
        Log.Write("life: no reply, forgotten");
    }

    /// <summary>Today's budget is spent (read from her life box): no job is sent, so her brain is not even started.</summary>
    private bool BudgetSpent(DateTimeOffset now)
    {
        try
        {
            var today = LifeSchedule.Today(now);
            return !new LifeBudget(Settings().MindLifeMinutes).Allows(today, JournalStore.Open(MindPaths.Life, KeyWrap.Default).UsedOn(today));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or MindStoreException) { return false; }   // the Mind checks again
    }

    private bool SendLife(string op, DateOnly day, string data, string? family)
    {
        var id = "l" + (++_lifeSeq).ToString(CultureInfo.InvariantCulture);
        if (!SendMind(new MindMsg { T = "life", Id = id, Op = op, Data = data })) return false;
        _lifeId = id;
        _lifeOp = op;
        _lifeSince = DateTimeOffset.Now;
        _lifeDay = day;
        _lifeNoteFamily = family;
        Log.Write($"life: {op} asked");
        return true;
    }

    /// <summary>A feeling first reached 0.7: a short note, when it is worth one and she may think now.</summary>
    private void OnNotable(Feeling f, float value) => Ui.TryEnqueue(() => Safe(() =>
    {
        if (Settings().MindLifeMinutes == 0 || !MindReady() || _lifeId is not null) return;
        var m = LifeNow();
        var family = Feelings.FamilyWires[(int)Feelings.Of(f).Family];
        if (!LifeSchedule.NoteWorthy(m, family, value) || !LifeSchedule.MayRun(m) || BudgetSpent(m.Now)) return;
        var ev = Heart?.Reasons is { Count: > 0 } r ? r[^1].Event : HeartDay.TimeEvent;
        var day = LifeSchedule.Today(m.Now);
        var data = "{\"day\":\"" + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "\",\"note\":{\"f\":\"" + Feelings.Of(f).Wire
            + "\",\"ev\":" + JsonSerializer.Serialize(ev, LifeEngineJson.Default.String) + "}}";
        SendLife("note", day, data, family);
    }));

    private void OnLife(MindMsg m)
    {
        if (m.T != "life-done") return;
        if (m.Id is null || m.Id != _lifeId) { Log.Write("life: late reply dropped"); return; }
        _lifeId = null;
        if (m.Op == "study") { StudyEnded(m); return; }   // 0.28
        var day = _lifeDay;
        var now = DateTimeOffset.Now;
        if (m.Op == "note")
        {
            if (m.Ok == true) Sahar.Core.Mind.Log.OwnDecisions.Add(_log, "note");   // 0.31
            if (m.Ok == true && _lifeNoteFamily is { } fam) SaveDiary(_diary.Noted(day, fam));
            Log.Write($"life: note {(m.Ok == true ? "kept" : m.Error ?? "failed")}");
            return;
        }
        if (m.Ok == true)
        {
            SaveDiary(_diary with { LastJournalDay = day });
            Sahar.Core.Mind.Log.OwnDecisions.Add(_log, "diary");   // 0.31
            int ideas = 0;
            if (m.Text is { Length: > 0 } text)
            {
                try
                {
                    var list = JsonSerializer.Deserialize(text, LifeEngineJson.Default.StringArray) ?? [];
                    _ideas.Add(now, list);
                    ideas = list.Length;
                }
                catch (JsonException) { }
            }
            Log.Write($"life: journal kept ({ideas} ideas)");
            return;
        }
        // budget: no more tries today; bad output or a model error: one more try at the next good moment;
        // cancelled (a chat came) or busy: the next minute tries again.
        if (m.Error == "budget") SaveDiary(_diary.GaveUp(LifeSchedule.Today(now)));
        else if (m.Error is "bad-output" or "model") SaveDiary(_diary.Tried(day));
        Log.Write($"life: journal {m.Error ?? "failed"}");
    }

    private void SaveDiary(DiaryState s)
    {
        _diary = s;
        if (_lifeBox is not null && !DiaryState.Save(_lifeBox, s)) Log.Write("life: schedule not kept");
    }

    /// <summary>«انسي كل شي»: the diary started a new first page today; tonight's page may still come, no catch-up of
    /// the days before, and the ideas from those days go.</summary>
    private void LifeForgot()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        SaveDiary(DiaryState.Empty with { LastJournalDay = today.AddDays(-1) });
        while (_ideas.Take(DateTimeOffset.Now) is not null) { }
    }

    private void RegisterLifeTestCommands()
    {
        // The UI stage (debug-life is the 0.25 life director's): a journal job now, whatever the hour and the senses (its fake brain answers it).
        Pipe.Register("life-now", _ => new PipeReply(true, "life=" + LifeTick(force: true)));
        Pipe.Register("debug-diary", _ => new PipeReply(true,
            $"running={(_lifeId is null ? "false" : "true")} last={_diary.LastJournalDay?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "-"} ideas={(_ideas.Any(DateTimeOffset.Now) ? "true" : "false")}"));
    }
}

[System.Text.Json.Serialization.JsonSerializable(typeof(string))]
[System.Text.Json.Serialization.JsonSerializable(typeof(string[]))]
internal sealed partial class LifeEngineJson : System.Text.Json.Serialization.JsonSerializerContext;
