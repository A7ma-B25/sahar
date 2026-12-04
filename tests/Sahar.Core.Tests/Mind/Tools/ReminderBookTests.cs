using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Tests.Mind.Tools;

/// <summary>Her reminders survive a restart (in the encrypted box), and the ones she set herself wait for the gate.</summary>
public sealed class ReminderBookTests
{
    private sealed class Box : ISecretBox
    {
        public readonly Dictionary<string, byte[]> Files = [];
        public readonly List<string> Aside = [];
        public bool Busy, FailWrites, KeepWorks = true, Sealed;   // Sealed: the file is there and does not open (null bytes)
        public int Reads;
        public byte[]? Read(string name) => TryRead(name, out var b) ? b : null;
        public bool TryRead(string name, out byte[]? data)
        {
            Reads++;
            data = !Busy && !Sealed && Files.TryGetValue(name, out var b) ? b : null;
            return !Busy;
        }
        public void Write(string name, ReadOnlySpan<byte> data)
        {
            if (Busy || FailWrites) throw new MindStoreException("busy");
            Files[name] = data.ToArray();
        }
        public void Delete(string name) => Files.Remove(name);
        public IReadOnlyList<string> Names() => [.. Files.Keys];
        public bool KeepAside(string name)
        {
            if (Busy || !KeepWorks || !Files.Remove(name)) return false;
            Aside.Add(name);
            Sealed = false;
            return true;
        }
    }

    private DateTimeOffset _now = new(2026, 11, 14, 9, 0, 0, TimeSpan.FromHours(3));
    private readonly Box _box = new();

    [Fact]
    public void Reminders_PersistAcrossRestart()
    {
        var book = new ReminderBook(_box, () => _now);
        var a = book.Add("اشرب مي", _now.AddMinutes(30), self: false)!;
        var b = book.Add("قوم تمشّى", _now.AddHours(2), self: true)!;
        Assert.Single(_box.Files);
        Assert.DoesNotContain(".", _box.Files.Keys.Single());
        var after = new ReminderBook(_box, () => _now);   // the engine started again
        Assert.Equal([a.Id, b.Id], after.Pending().Select(r => r.Id));
        Assert.True(after.Remove(a.Id));
        Assert.False(after.Remove(a.Id));
        Assert.Equal([b.Id], new ReminderBook(_box, () => _now).Pending().Select(r => r.Id));
    }

    [Fact]
    public void Reminders_DueOnesAndTheGate()
    {
        var book = new ReminderBook(_box, () => _now);
        var his = book.Add("x", _now.AddMinutes(1), self: false)!;
        var hers = book.Add("y", _now.AddMinutes(1), self: true)!;
        Assert.Empty(book.Due());
        _now = _now.AddMinutes(2);
        Assert.Equal(2, book.Due().Count);
        Assert.Equal(ReminderStep.Speak, ReminderBook.Step(his, gateOpen: false, away: false));      // his own: like his timer, always
        Assert.Equal(ReminderStep.WaitGate, ReminderBook.Step(hers, gateOpen: false, away: false));  // hers: only when she may speak on her own
        Assert.Equal(ReminderStep.Speak, ReminderBook.Step(hers, gateOpen: true, away: false));
    }

    [Theory]
    [InlineData(false, false, true, ReminderStep.WaitHim)]    // his, away
    [InlineData(false, true, true, ReminderStep.WaitHim)]
    [InlineData(false, false, false, ReminderStep.Speak)]     // his, here, gate shut
    [InlineData(true, false, false, ReminderStep.WaitGate)]
    [InlineData(true, false, true, ReminderStep.WaitHim)]
    [InlineData(true, true, true, ReminderStep.WaitHim)]
    [InlineData(true, true, false, ReminderStep.Speak)]
    public void Step_AwayWaits(bool self, bool gate, bool away, ReminderStep want) =>
        Assert.Equal(want, ReminderBook.Step(new Reminder("a", "x", _now, self), gate, away));

    [Theory]   // idle, locked, video, full screen
    [InlineData(false, false, false, false, false)]
    [InlineData(true, false, false, false, true)]     // 5 minutes of nothing: not here
    [InlineData(true, false, true, false, false)]     // a film in a window
    [InlineData(true, false, false, true, false)]     // a game with a controller, a presentation
    [InlineData(true, false, true, true, false)]
    [InlineData(false, true, false, false, true)]     // locked: not here, whatever plays
    [InlineData(true, true, true, false, true)]
    [InlineData(true, true, false, true, true)]
    [InlineData(false, false, true, true, false)]
    public void Away_AFilmOrAFullScreenIsHere_ALockNever(bool idle, bool locked, bool video, bool fullscreen, bool want) =>
        Assert.Equal(want, ReminderBook.Away(idle, locked, video, fullscreen));

    [Theory]   // she is hidden behind a full screen: no bubble can be seen
    [InlineData(false, false, false, ReminderStep.WaitScreen)]
    [InlineData(false, false, true, ReminderStep.WaitHim)]     // away is first
    [InlineData(true, true, false, ReminderStep.WaitScreen)]
    [InlineData(true, false, false, ReminderStep.WaitGate)]
    public void Step_BehindAFullScreen_Waits(bool self, bool gate, bool away, ReminderStep want) =>
        Assert.Equal(want, ReminderBook.Step(new Reminder("a", "x", _now, self), gate, away, covered: true));

    [Fact]
    public void Reach_NotSent_IsTriedAgain_SentOnce()
    {
        var book = new ReminderBook(_box, () => _now);
        var r = book.Add("x", _now, false)!;
        int asked = 0;
        Assert.False(book.Reach(r, _ => { asked++; return false; }));   // quiet hours, no Mind…
        Assert.Throws<IOException>(() => book.Reach(r, _ => throw new IOException()));
        Assert.True(book.Reach(r with { Due = _now.AddSeconds(15) }, t => { asked++; return t == "x"; }));
        Assert.False(book.Reach(r, _ => { asked++; return true; }));    // sent: never again this run
        Assert.Equal(2, asked);
        Assert.False(book.Reach(new Reminder("hers", "y", _now, true), _ => { asked++; return true; }));   // hers never goes out
        Assert.Equal(2, asked);
    }

    [Fact]
    public void Due_SurvivesRestart()
    {
        var r = new ReminderBook(_box, () => _now).Add("x", _now.AddMinutes(1), false)!;
        _now = _now.AddHours(3);
        Assert.Equal(r.Id, Assert.Single(new ReminderBook(_box, () => _now).Due()).Id);
    }

    [Fact]
    public void Reminders_ABrokenBoxStartsEmpty()
    {
        _box.Files[ReminderBook.File] = "nope"u8.ToArray();
        var book = new ReminderBook(_box, () => _now);
        Assert.Empty(book.Pending());
        Assert.Equal([ReminderBook.File], _box.Aside);   // put aside, never written over
        Assert.True(book.TakeDamaged());                 // said once
        Assert.False(book.TakeDamaged());
        Assert.True(book.Loaded);
    }

    [Fact]
    public void Damaged_AFileThatDoesNotOpen_IsPutAsideToo()
    {
        _box.Files[ReminderBook.File] = "sealed"u8.ToArray();
        _box.Sealed = true;
        var book = new ReminderBook(_box, () => _now);
        Assert.Empty(book.Pending());
        Assert.True(book.TakeDamaged());
        Assert.NotNull(book.Add("x", _now, false));
    }

    [Fact]
    public void Damaged_NotPutAside_WritesNothing()
    {
        _box.Files[ReminderBook.File] = "nope"u8.ToArray();
        _box.KeepWorks = false;
        var book = new ReminderBook(_box, () => _now);
        Assert.Null(book.Add("x", _now, false));
        Assert.False(book.Loaded);
        Assert.False(book.TakeDamaged());
        Assert.Equal("nope"u8.ToArray(), _box.Files[ReminderBook.File]);
    }

    [Fact]
    public void AFirstStart_IsLoaded_NotDamaged()
    {
        var book = new ReminderBook(_box, () => _now);
        Assert.Empty(book.Pending());
        Assert.True(book.Loaded);
        Assert.False(book.TakeDamaged());
    }

    [Fact]
    public void Add_WhileBusy_RefusesAndKeepsTheFile()
    {
        new ReminderBook(_box, () => _now).Add("قديم", _now.AddHours(1), false);
        var before = _box.Files[ReminderBook.File];
        _box.Busy = true;
        var book = new ReminderBook(_box, () => _now);
        Assert.Empty(book.Pending());
        Assert.False(book.Loaded);
        Assert.Null(book.Add("جديد", _now.AddHours(2), false));
        Assert.Equal(before, _box.Files[ReminderBook.File]);
        _box.Busy = false;
        _now = _now.AddSeconds(31);
        Assert.Equal("قديم", Assert.Single(book.Pending()).Text);
    }

    [Fact]
    public void Busy_IsAskedOnceIn30Seconds()
    {
        _box.Busy = true;
        var book = new ReminderBook(_box, () => _now);
        for (int i = 0; i < 5; i++) book.Pending();
        Assert.Equal(1, _box.Reads);
    }

    [Fact]
    public void Add_WriteFails_SaysSo_AndForgetsIt()
    {
        _box.FailWrites = true;
        var book = new ReminderBook(_box, () => _now);
        Assert.Null(book.Add("x", _now, false));
        Assert.Empty(book.Pending());
        _box.FailWrites = false;
        Assert.Empty(book.Pending());
        Assert.Empty(_box.Files);   // what he was told was not saved never appears later
    }

    [Fact]
    public void Reset_OldWordsNeverReturn()
    {
        var book = new ReminderBook(_box, () => _now);
        var gone = book.Add("سرّ قديم", _now.AddHours(1), false)!;
        _box.FailWrites = true;
        book.Remove(gone.Id);   // a removal not written yet: the forget drops it too
        _box.FailWrites = false;
        var old = _box.Files[ReminderBook.File];
        var fresh = new Box();
        book.Reset(fresh);
        Assert.Empty(book.Pending());
        Assert.Empty(fresh.Files);   // forgetting alone writes nothing
        Assert.NotNull(book.Add("جديد", _now.AddHours(1), false));
        Assert.Equal(["جديد"], new ReminderBook(fresh, () => _now).Pending().Select(r => r.Text));
        Assert.Equal(old, _box.Files[ReminderBook.File]);   // the old box is never written again
    }

    [Fact]
    public void Reset_AnOldFileTheShredLeft_IsNeverReadAgain()
    {
        var book = new ReminderBook(_box, () => _now);
        book.Add("سرّ قديم", _now.AddHours(1), false);
        book.Reset(_box);   // the file is still there
        Assert.Empty(book.Pending());
        Assert.Empty(new ReminderBook(_box, () => _now).Pending());   // nor after a restart
    }

    [Fact]
    public void Reset_AfterARealShred_WritesOnlyTheNewOne()
    {
        var dir = Directory.CreateTempSubdirectory("sahar-remind-").FullName;
        try
        {
            var wrap = new TestKeyWrap();
            var book = new ReminderBook(new SecretBox(dir, wrap), () => _now);
            book.Add("سرّ قديم", _now.AddHours(1), false);
            new SecretBox(dir, wrap).ForgetAll();
            var fresh = new SecretBox(dir, wrap);
            fresh.Write("settings", "x"u8);   // a new key exists: the old box works again
            book.Reset(fresh);
            Assert.NotNull(book.Add("جديد", _now.AddHours(1), false));
            Assert.Equal(["جديد"], new ReminderBook(new SecretBox(dir, wrap), () => _now).Pending().Select(r => r.Text));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void Remove_WriteFails_IsTriedAgain()
    {
        var book = new ReminderBook(_box, () => _now);
        var r = book.Add("x", _now, false)!;
        _box.FailWrites = true;
        Assert.True(book.Remove(r.Id));
        _box.FailWrites = false;
        book.Pending();
        Assert.Empty(new ReminderBook(_box, () => _now).Pending());
    }
}
