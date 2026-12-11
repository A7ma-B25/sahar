using System.Text.Json;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Online;

namespace Sahar.Core.Tests.Mind.Memory;

/// <summary>«مكان الخصوصية» (0.41): «امسح نهائياً» and «فضّي الأرشيف» remove struck and hidden rows only, and count exactly what goes.</summary>
public sealed class PurgeTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sahar-purge-" + Guid.NewGuid().ToString("N"));
    private DateTimeOffset _now = new(2026, 12, 12, 10, 0, 0, TimeSpan.FromHours(3));
    private readonly LearnConsent _consent = new(true, true, true, true);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private SecretBox Box() => new(_dir, new TestKeyWrap());
    private MindStore Store() => new(Box(), () => _now, () => _consent, () => 30);
    private ProfileItem Propose(MindStore s, string text) =>
        s.Propose(text, ProfileCategory.Likes, new ItemSource(LearnSource.Chats, _now, null), Sensitivity.None)!;

    private sealed class NoWrap : IKeyWrap
    {
        public byte[] Wrap(byte[] key) => new TestKeyWrap().Wrap(key);
        public byte[]? Unwrap(byte[] wrapped) => null;
    }

    [Fact]
    public void Purge_StruckMemory_GoneFromArchiveAndDisk()
    {
        var s = Store();
        var m = s.AddMemory("رحنا عالبحر سوا", MemoryKind.Fact);
        Assert.True(s.DeleteMemory(m.Id));
        Assert.True(s.Purge(m.Id));
        Assert.Empty(s.Archive());
        Assert.Equal(0, s.RowCounts().Memories);
        Assert.False(s.Purge(m.Id));   // gone: nothing to purge twice
    }

    [Fact]
    public void Purge_LiveItem_Refused()
    {
        var s = Store();
        var p = Propose(s, "بيحب القهوة المرة");
        s.Confirm(p.Id);
        var m = s.AddMemory("عيد ميلاد أخته بآذار", MemoryKind.Fact);
        var before = s.RowCounts();
        Assert.False(s.Purge(p.Id));
        Assert.False(s.Purge(m.Id));
        Assert.Equal(before, s.RowCounts());
    }

    [Fact]
    public void Purge_RejectedItem_KeepsTheBlock()
    {
        var s = Store();
        var p = Propose(s, "بيكره الرياضة");
        Assert.True(s.Reject(p.Id));
        Assert.True(s.Purge(p.Id));
        Assert.Empty(s.Archive());
        Assert.Null(Propose(s, "بيكره الرياضة"));   // he refused it once: purging the words keeps the «no»
    }

    [Fact]
    public void PurgeArchive_RemovesExactlyWhatPurgeableCounted()
    {
        var s = Store();
        var struckItem = Propose(s, "بيحب المشي بالليل");
        s.Delete(struckItem.Id);
        var struckMem = s.AddMemory("نسي مفاتيحه بالشغل", MemoryKind.Fact);
        s.DeleteMemory(struckMem.Id);
        var liveItem = Propose(s, "بيحب الشاي");
        var liveMem = s.AddMemory("بيشتغل بالتسويق", MemoryKind.Fact);

        var real = _now;
        _now = real.AddDays(-40);
        s.AddSamples(LearnSource.Chats, ["سطر قديم من حكينا"]);                       // hidden by the days
        _now = real;
        s.AddSamples(LearnSource.Chats, Enumerable.Range(0, MindStore.MaxSamples + 1).Select(i => "سطر رقم " + i));   // the oldest is struck by the cap
        s.AddListen("أغنية قديمة", real.AddDays(-40));                                // hidden by the days
        s.AddListen("أغنية اليوم", real);

        Assert.Equal(new PurgeCounts(2, 2, 1), s.Purgeable());
        Assert.Equal(new PurgeCounts(2, 2, 1), s.PurgeArchive());
        Assert.Equal(new PurgeCounts(0, 0, 0), s.Purgeable());
        var rows = s.RowCounts();
        Assert.Equal((1, 1, MindStore.MaxSamples, 1), (rows.Profile, rows.Memories, rows.Samples, rows.Listens));
        Assert.Contains(s.Profile(), i => i.Id == liveItem.Id);
        Assert.Contains(s.Memories(), m => m.Id == liveMem.Id);
    }

    [Fact]
    public void Purge_LockedStore_RemovesNothing()
    {
        var s = Store();
        var m = s.AddMemory("شي مشطوب", MemoryKind.Fact);
        s.DeleteMemory(m.Id);
        var data = File.ReadAllBytes(Path.Combine(_dir, "store.enc"));
        var locked = new MindStore(new SecretBox(_dir, new NoWrap()), () => _now, () => _consent, () => 30);
        Assert.False(locked.Purge(m.Id));
        Assert.Null(locked.PurgeArchive());
        Assert.Equal(data, File.ReadAllBytes(Path.Combine(_dir, "store.enc")));
    }
}
