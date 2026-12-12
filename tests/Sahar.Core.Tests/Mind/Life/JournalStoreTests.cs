using System.Reflection;
using System.Text;
using Sahar.Core.Mind.Life;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Tests.Mind.Life;

/// <summary>0.26 «دفتري» (spec §3, §4.1, §7.1): her diary in its own locked box — written, read, never edited or
/// deleted through any API.</summary>
public sealed class JournalStoreTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-journal-").FullName;
    private static readonly TimeSpan Off = TimeSpan.FromHours(3);
    private static readonly DateOnly D10 = new(2026, 12, 10);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private JournalStore Store() => new(
        new SecretBox(Path.Combine(_dir, "life", "journal"), new TestKeyWrap()), new SecretBox(Path.Combine(_dir, "life"), new TestKeyWrap()));

    private static DateTimeOffset At(int day, int h) => new(2026, 12, day, h, 0, 0, Off);
    private static JournalOut Out(string entry, string summary = "نهار هادي") => new(entry, summary, ["فكرة"]);

    [Fact]
    public void Write_ThenDay()
    {
        var s = Store();
        Assert.True(s.Write(D10, Out("صفحة اليوم"), At(10, 21), catchUp: false));
        var d = Store().Day(D10);
        Assert.NotNull(d);
        Assert.Equal("صفحة اليوم", d!.Entry);
        Assert.Equal(At(10, 21), d.WrittenAt);
        Assert.False(d.CatchUp);
        Assert.Empty(d.Notes);
        Assert.Equal("نهار هادي", Store().Summary(D10));
        Assert.Null(Store().Day(D10.AddDays(1)));
        Assert.Null(Store().Summary(D10.AddDays(1)));
    }

    [Fact]
    public void Write_NeverOverwrites()
    {
        var s = Store();
        Assert.True(s.Write(D10, Out("الأولى"), At(10, 21), false));
        Assert.False(s.Write(D10, Out("التانية", "غير"), At(10, 22), false));
        Assert.Equal("الأولى", s.Day(D10)!.Entry);
        Assert.Equal("نهار هادي", s.Summary(D10));
    }

    [Fact]
    public void FiveNotesInADay_AllKept()
    {
        var s = Store();
        for (var i = 1; i <= 5; i++) Assert.True(s.AddNote(D10, At(10, 8 + i), "ملاحظة " + i));
        Assert.Equal(5, s.Day(D10)!.Notes.Count);
        Assert.Equal(5, s.NoteCount(D10));
    }

    [Fact]
    public void DuplicateNote_Refused()
    {
        var s = Store();
        Assert.True(s.AddNote(D10, At(10, 9), "فرحانة اليوم"));
        Assert.False(s.AddNote(D10, At(10, 10), "فرحانة اليوم"));
        Assert.False(s.AddNote(D10, At(10, 11), "  فرحانة   اليوم \n"));   // trimmed + whitespace collapsed
        Assert.True(s.AddNote(D10, At(10, 12), "فرحانة اليوم كتير"));
        Assert.True(s.AddNote(D10.AddDays(1), At(11, 9), "فرحانة اليوم"));   // another day is fine
        Assert.Equal(2, s.Day(D10)!.Notes.Count);
    }

    [Fact]
    public void Notes_AppendInOrder()
    {
        var s = Store();
        Assert.True(s.AddNote(D10, At(10, 9), "أول"));
        Assert.True(s.AddNote(D10, At(10, 12), "تاني"));
        Assert.True(s.Write(D10, Out("صفحة"), At(10, 21), false));   // a page after notes keeps them
        Assert.True(s.AddNote(D10, At(10, 22), "تالت"));
        var d = s.Day(D10)!;
        Assert.Equal(["أول", "تاني", "تالت"], d.Notes.Select(n => n.Text));
        Assert.Equal(At(10, 9), d.Notes[0].At);
        Assert.Equal("صفحة", d.Entry);
    }

    [Fact]
    public void Days_Sorted()
    {
        var s = Store();
        s.Write(D10, Out("a"), At(10, 21), false);
        s.AddNote(new DateOnly(2026, 12, 3), At(3, 9), "b");
        s.Write(new DateOnly(2026, 11, 28), Out("c"), At(10, 9), true);
        Assert.Equal([new DateOnly(2026, 11, 28), new DateOnly(2026, 12, 3), D10], s.Days());
        Assert.True(s.Day(new DateOnly(2026, 11, 28))!.CatchUp);
    }

    [Fact]
    public void Used_ResetsOnNewDay()
    {
        var s = Store();
        Assert.Equal((0, default(DateOnly)), s.Used());
        s.AddUsed(D10, 100);
        s.AddUsed(D10, 50);
        Assert.Equal((150, D10), Store().Used());
        Assert.Equal(150, s.UsedOn(D10));
        Assert.Equal(0, s.UsedOn(D10.AddDays(1)));
        s.AddUsed(D10.AddDays(1), 30);
        Assert.Equal((30, D10.AddDays(1)), s.Used());
        Assert.Empty(s.Changes());
    }

    [Fact]
    public void NoDeleteSurface()
    {
        var names = typeof(JournalStore).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static | BindingFlags.DeclaredOnly)
            .Select(m => m.Name).ToList();
        Assert.NotEmpty(names);
        foreach (var bad in new[] { "Delete", "Remove", "Edit", "Clear" })
            Assert.DoesNotContain(names, n => n.Contains(bad, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Box_OnlyEncrypted()
    {
        var s = Store();
        s.Write(D10, Out("سرّها الصغير بالدفتر", "ملخّص خاص"), At(10, 21), false);
        s.AddNote(D10, At(10, 22), "ملاحظة خاصة");
        var secrets = new[] { "سرّها الصغير بالدفتر", "ملخّص خاص", "ملاحظة خاصة" }.Select(Encoding.UTF8.GetBytes).ToList();
        foreach (var file in Directory.EnumerateFiles(_dir, "*", SearchOption.AllDirectories))
        {
            var bytes = File.ReadAllBytes(file);
            foreach (var secret in secrets) Assert.Equal(-1, bytes.AsSpan().IndexOf(secret));
        }
        Assert.Contains(Directory.EnumerateFiles(Path.Combine(_dir, "life", "journal")), f => f.EndsWith(".enc", StringComparison.Ordinal));
    }

    /// <summary>Busy reads as "nothing" (like SecretBox); TryRead says so.</summary>
    private sealed class BusyBox(ISecretBox inner) : ISecretBox
    {
        public bool Busy { get; set; }
        public byte[]? Read(string name) => Busy ? null : inner.Read(name);
        public bool TryRead(string name, out byte[]? data) { data = null; return !Busy && inner.TryRead(name, out data); }
        public void Write(string name, ReadOnlySpan<byte> data) => inner.Write(name, data);
        public void Delete(string name) => inner.Delete(name);
        public IReadOnlyList<string> Names() => inner.Names();
    }

    [Fact]
    public void ABusyBox_NeverWritesADayOver_NorResetsTheBudget()   // audit 2026-12-12
    {
        var diary = new BusyBox(new SecretBox(Path.Combine(_dir, "life", "journal"), new TestKeyWrap()));
        var life = new BusyBox(new SecretBox(Path.Combine(_dir, "life"), new TestKeyWrap()));
        var s = new JournalStore(diary, life);
        Assert.True(s.Write(D10, Out("صفحة اليوم"), At(10, 22), catchUp: false));
        Assert.True(s.AddUsed(D10, 300));
        diary.Busy = life.Busy = true;
        Assert.False(s.AddNote(D10, At(10, 23), "ملاحظة وقت الانشغال"));
        Assert.False(s.AddUsed(D10, 60));
        diary.Busy = life.Busy = false;
        Assert.Equal("صفحة اليوم", s.Day(D10)!.Entry);
        Assert.Equal(300, s.UsedOn(D10));
    }
}
