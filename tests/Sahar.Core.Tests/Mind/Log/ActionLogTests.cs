using Sahar.Core.Mind;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Log;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Tests.Mind.Log;

/// <summary>C3: «شو عملت اليوم» — through the encrypted box only, a file a month and nothing dropped, undo while it still means something.</summary>
public sealed class ActionLogTests
{
    private sealed class Box : ISecretBox
    {
        public readonly Dictionary<string, byte[]> Files = [];
        public byte[]? Read(string name) => Files.TryGetValue(name, out var b) ? b : null;
        public void Write(string name, ReadOnlySpan<byte> data) => Files[name] = data.ToArray();
        public void Delete(string name) => Files.Remove(name);
    }

    /// <summary>A timer: its undo means something only while "running" holds its token.</summary>
    private sealed class FakeTimer : ITool
    {
        public string? Running = "t1";
        public int Undos;
        public ToolSpec Spec => ToolCatalog.Get("timer.start")!;
        public ToolOutcome Run(ToolCall call) => new(true, "");
        public bool Undo(string token)
        {
            if (Running != token) return false;
            Running = null;
            Undos++;
            return true;
        }
    }

    private DateTimeOffset _now = new(2026, 11, 13, 10, 12, 0, TimeSpan.FromHours(3));
    private readonly Box _box = new();
    private readonly FakeTimer _timer = new();

    private IActionLog Log() => MindParts.ActionLog(_box, t => t == "timer.start" ? _timer : null, () => _now);

    [Fact]
    public void Log_AppendsAndReadsBack_ThroughTheBoxOnly()
    {
        var log = Log();
        var e = log.Append("timer.start", "شغّلت مؤقت ٢٥ دقيقة", ActSource.User, "ركّزني شي ربع ساعة", ActionOutcome.Done, "t1");
        Assert.Single(_box.Files);
        Assert.Equal("actions-202611", _box.Files.Keys.Single());
        var again = Log().All().Single();   // a second reader (the settings app) sees the same line
        Assert.Equal(e, again);
        Assert.Equal(e, Log().Day(new DateOnly(2026, 11, 13)).Single());
        Assert.Empty(Log().Day(new DateOnly(2026, 11, 12)));
    }

    [Fact]
    public void Log_UndoOnlyWhileMeaningful()
    {
        var log = Log();
        var asked = log.Append("settings.set", "سألتك", ActSource.Self, null, ActionOutcome.AskedNo, "x");
        Assert.Null(asked.UndoToken);   // nothing changed, nothing to undo
        Assert.False(log.Undo(asked.Id));
        var noToken = log.Append("timer.start", "شغّلت", ActSource.User, null, ActionOutcome.Done, null);
        Assert.False(log.Undo(noToken.Id));
        var stale = log.Append("timer.start", "شغّلت", ActSource.User, null, ActionOutcome.Done, "old");
        Assert.False(log.Undo(stale.Id));   // that timer is gone: the inverse no longer applies
        Assert.Equal(ActionOutcome.Done, log.All().First(x => x.Id == stale.Id).Outcome);
        var live = log.Append("timer.start", "شغّلت", ActSource.User, null, ActionOutcome.Done, "t1");
        Assert.True(log.Undo(live.Id));
        Assert.Equal(1, _timer.Undos);
        var after = log.All().First(x => x.Id == live.Id);
        Assert.Equal(ActionOutcome.Undone, after.Outcome);
        Assert.Null(after.UndoToken);
        Assert.False(log.Undo(live.Id));   // once
        Assert.False(log.Undo("nope"));
        Assert.False(log.Undo(log.Append("note.save", "حفظت", ActSource.User, null, ActionOutcome.Done, "n1").Id));   // no such tool here
    }

    /// <summary>Owner 24/12/2026: nothing is dropped any more; the page still shows the last 30 days.</summary>
    [Fact]
    public void Log_KeepsEverything_AndShowsThirtyDays()
    {
        var log = Log();
        var old = log.Append("timer.start", "قديم", ActSource.User, null, ActionOutcome.Done, null);
        _now = _now.AddDays(29);
        var mid = log.Append("timer.start", "وسط", ActSource.User, null, ActionOutcome.Done, null);
        Assert.Equal([mid.Id, old.Id], log.All().Select(e => e.Id));   // two months, one list
        _now = _now.AddDays(1).AddMinutes(1);
        Assert.Equal([mid.Id], log.All().Select(e => e.Id));
        log.Append("hush.on", "سكتّ", ActSource.User, null, ActionOutcome.Done, null);
        _now = _now.AddYears(2);
        log.Append("hush.on", "سكتّ", ActSource.User, null, ActionOutcome.Done, null);
        Assert.Single(log.All());
        Assert.Equal(old, Log().Day(DateOnly.FromDateTime(old.At.ToLocalTime().DateTime)).Single());   // and the old day is still there
        Assert.Equal(["actions-202611", "actions-202612", "actions-202812"], _box.Files.Keys.Order());
    }

    /// <summary>His log of before 24/12/2026 is one file: read as it is, and its lines still take «رجّعيها» and «منيح».</summary>
    [Fact]
    public void Log_TheOneFileOfBefore_IsReadWithTheRest_AndNothingLeavesIt()
    {
        ActionEntry Line(string id, int days, string? undo = null) => new(id, _now.AddDays(-days), "timer.start", id, ActSource.User, null, ActionOutcome.Done, undo);
        _box.Files[ActionLog.File] = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes([Line("a", 40), Line("b", 2), Line("c", 1, "t1")], ActionLogJson.Default.ListActionEntry);
        var before = _box.Files[ActionLog.File];
        var log = Log();
        var e = log.Append("hush.on", "جديد", ActSource.User, null, ActionOutcome.Done, null);
        Assert.Same(before, _box.Files[ActionLog.File]);   // a new line never touches it
        Assert.Equal([e.Id, "c", "b"], log.All().Select(x => x.Id));
        log.Feedback("b", 1);
        Assert.True(log.Undo("c"));
        Assert.Equal(1, log.All().First(x => x.Id == "b").Feedback);
        Assert.Equal(ActionOutcome.Undone, log.All().First(x => x.Id == "c").Outcome);
        Assert.Equal(["a", "b", "c"], System.Text.Json.JsonSerializer.Deserialize(_box.Files[ActionLog.File], ActionLogJson.Default.ListActionEntry)!.Select(x => x.Id));
    }

    /// <summary>After years, one more line still reads and writes this month only.</summary>
    [Fact]
    public void Log_ANewLine_TouchesOnlyThisMonth()
    {
        for (int m = 0; m < 24; m++) { Log().Append("timer.start", "سطر", ActSource.User, null, ActionOutcome.Done, null); _now = _now.AddMonths(1); }
        var box = new CountingBox(_box);
        MindParts.ActionLog(box, _ => null, () => _now).Append("hush.on", "سطر", ActSource.User, null, ActionOutcome.Done, null);
        Assert.Equal(["read actions-202811", "write actions-202811"], box.Calls);
        box.Calls.Clear();
        _ = MindParts.ActionLog(box, _ => null, () => _now).All();
        Assert.Equal(["read actions", "read actions-202810", "read actions-202811"], box.Calls.Order());
    }

    private sealed class CountingBox(Box inner) : ISecretBox
    {
        public readonly List<string> Calls = [];
        public byte[]? Read(string name) { Calls.Add("read " + name); return inner.Read(name); }
        public void Write(string name, ReadOnlySpan<byte> data) { Calls.Add("write " + name); inner.Write(name, data); }
        public void Delete(string name) => Calls.Add("delete " + name);
    }

    /// <summary>A day at the edge of a month is whole wherever his clock stands: his midnight is not the file's.</summary>
    [Fact]
    public void Log_ADayAtTheEdgeOfAMonth_IsWhole()
    {
        var log = Log();
        var local = new DateTimeOffset(new DateTime(2026, 12, 1, 0, 30, 0, DateTimeKind.Local));
        foreach (var at in new[] { local, local.AddHours(12), local.AddHours(23) }) { _now = at; log.Append("hush.on", "x", ActSource.User, null, ActionOutcome.Done, null); }
        Assert.Equal(3, log.Day(new DateOnly(2026, 12, 1)).Count);
        Assert.Empty(log.Day(new DateOnly(2026, 11, 30)));
    }

    [Fact]
    public void Log_FeedbackIsOneOfThree()
    {
        var log = Log();
        var e = log.Append("timer.start", "x", ActSource.Self, "بلّشت مكالمة", ActionOutcome.Done, null);
        log.Feedback(e.Id, 5);
        Assert.Equal(1, log.All().Single().Feedback);
        log.Feedback(e.Id, -2);
        Assert.Equal(-1, log.All().Single().Feedback);
        log.Feedback(e.Id, 0);
        Assert.Equal(0, log.All().Single().Feedback);
    }

    [Fact]
    public void Log_NewestFirst_AndWhyClipped()
    {
        var log = Log();
        log.Append("a", "1", ActSource.User, new string('x', 200), ActionOutcome.Done, null);
        _now = _now.AddMinutes(1);
        log.Append("b", "2", ActSource.User, null, ActionOutcome.Done, null);
        Assert.Equal(["b", "a"], log.All().Select(e => e.Tool));
        Assert.Equal(80, log.All()[1].Why!.Length);
    }

    /// <summary>0.31: a box that is busy now and then; «busy» reads as nothing, like SecretBox.</summary>
    private sealed class BusyBox(Box inner) : ISecretBox
    {
        public bool Busy { get; set; }
        public bool Throws { get; set; }
        public byte[]? Read(string name) => Busy ? null : inner.Read(name);
        public bool TryRead(string name, out byte[]? data) { if (Throws) throw new IOException("held"); data = Read(name); return !Busy; }
        public void Write(string name, ReadOnlySpan<byte> data) => inner.Write(name, data);
        public void Delete(string name) => inner.Delete(name);
    }

    [Fact]
    public void Log_ABusyBoxLosesOneLine_NeverTheMonth()
    {
        Log().Append("timer.start", "قديم", ActSource.User, null, ActionOutcome.Done, null);
        var busy = new BusyBox(_box) { Busy = true };
        var log = MindParts.ActionLog(busy, _ => null, () => _now);
        log.Append("timer.start", "ضاع", ActSource.User, null, ActionOutcome.Done, null);
        Assert.Empty(log.All());
        busy.Busy = false;
        busy.Throws = true;   // review M10: an error while reading is busy too
        log.Append("timer.start", "ضاع كمان", ActSource.User, null, ActionOutcome.Done, null);
        busy.Throws = false;
        Assert.Equal(["قديم"], log.All().Select(e => e.Summary));
    }

    [Fact]
    public void Own_HerSpokenDecisions_HaveTheirOwnList_AndAreNotCountedAsThingsSheDid()
    {
        var log = Log();
        log.Append("timer.start", "هو", ActSource.User, "x", ActionOutcome.Done, null);
        log.Append("music.control", "هي", ActSource.Self, "مكالمة", ActionOutcome.Done, null);
        log.Append("claude.permission", "Claude", ActSource.Self, null, ActionOutcome.Refused, null);
        _now = _now.AddMinutes(1);
        foreach (var kind in OwnDecisions.Kinds) OwnDecisions.Add(log, kind, "سطر");
        Assert.Equal(8, OwnDecisions.Kinds.Count);
        Assert.Equal(2, log.All().Count(e => e.Source == ActSource.Self && e.Tool is "music.control" or "claude.permission"));
        Assert.Equal(3, ActionLogView.Pick(log, "today", _now).Count);
        Assert.Equal(3, ActionLogView.Pick(log, "all", _now).Count);
        var own = ActionLogView.Pick(log, "own", _now);
        Assert.Equal(9, own.Count);   // the eight, and what she did by herself
        Assert.Equal("هي", own[^1].Summary);
        Assert.All(own, e => Assert.Equal(ActSource.Self, e.Source));
        Assert.All(own, e => Assert.False(string.IsNullOrEmpty(e.Why)));
        Assert.All(own.Take(8), e => Assert.Null(e.UndoToken));
        Assert.Equal(2, ActionLogView.DoneToday(log, _now));
        _now = _now.AddDays(1);
        OwnDecisions.Add(log, "line", "اليوم");
        Assert.Equal(10, ActionLogView.Pick(log, "own", _now).Count);
        Assert.Single(ActionLogView.Pick(log, "own-today", _now));
        Assert.Equal(9, ActionLogView.Pick(log, "own-yesterday", _now).Count);
    }

    [Fact]
    public void Own_ALineIsQuotedShort_AndNeverBreaksAnEmoji()
    {
        var log = Log();
        OwnDecisions.Add(log, "line", new string('أ', OwnDecisions.Quote - 1) + "🌙 والباقي");
        var s = log.All()[0].Summary;
        Assert.True(s.Length < OwnDecisions.Quote + 30);
        Assert.DoesNotContain(s, c => char.IsSurrogate(c));
    }

    [Fact]
    public void Log_BrokenBoxStartsEmpty()
    {
        _box.Files[ActionLog.File] = "not json"u8.ToArray();
        Assert.Empty(Log().All());
        _box.Files[ActionLog.FileOf(_now)] = "not json"u8.ToArray();
        Assert.Empty(Log().All());
    }

    [Fact]
    public void Log_WorksThroughTheRealSecretBox()
    {
        var dir = Path.Combine(Path.GetTempPath(), "sahar-log-" + Guid.NewGuid().ToString("n"));
        try
        {
            var log = MindParts.ActionLog(MindParts.SecretBox(dir), _ => null, () => _now);
            var e = log.Append("timer.start", "شغّلت مؤقت ٥ دقيقة", ActSource.User, "مؤقت ٥", ActionOutcome.Done, "t");
            Assert.Equal(e.Id, MindParts.ActionLog(MindParts.SecretBox(dir), _ => null, () => _now).All().Single().Id);
            Assert.DoesNotContain("مؤقت", string.Concat(Directory.GetFiles(dir, "*", SearchOption.AllDirectories).Select(File.ReadAllText)));
            _now = _now.AddMonths(1);   // «انسي كل شي» takes every month with it
            log.Append("timer.start", "x", ActSource.User, null, ActionOutcome.Done, null);
            Assert.Equal(2, Directory.GetFiles(dir, "actions-*.enc").Length);
            new SecretBox(dir, KeyWrap.Default).ForgetAll();
            Assert.False(Directory.Exists(dir));
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    [Fact]
    public void Log_AFailingBoxNeverThrows()
    {
        var log = MindParts.ActionLog(new ThrowingBox(), _ => null, () => _now);
        var e = log.Append("timer.start", "x", ActSource.User, null, ActionOutcome.Done, null);
        Assert.Equal("timer.start", e.Tool);
        Assert.Empty(log.All());
        log.Feedback(e.Id, 1);
        Assert.False(log.Undo(e.Id));
    }

    private sealed class ThrowingBox : ISecretBox
    {
        public byte[]? Read(string name) => throw new IOException("locked");
        public void Write(string name, ReadOnlySpan<byte> data) => throw new IOException("locked");
        public void Delete(string name) => throw new IOException("locked");
    }
}
