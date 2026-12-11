using System.Text;
using System.Text.Json;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Online;

namespace Sahar.Core.Tests.Mind.Memory;

/// <summary>2هـ-2 Task 1 (spec §5.1): nothing in her memory of him is removed; it is struck, archived, restorable.</summary>
public sealed class MindStoreStrikeTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sahar-strike-" + Guid.NewGuid().ToString("N"));
    private DateTimeOffset _now = new(2026, 12, 11, 10, 0, 0, TimeSpan.FromHours(3));
    private readonly LearnConsent _consent = new(true, true, true, true);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private SecretBox Box() => new(_dir, new TestKeyWrap());
    private MindStore Store(int days = 30) => new(Box(), () => _now, () => _consent, () => days);
    private ItemSource Chat(string? snippet = null) => new(LearnSource.Chats, _now, snippet);

    private ProfileItem Propose(MindStore s, string text) => s.Propose(text, ProfileCategory.Likes, Chat(), Sensitivity.None)!;

    /// <summary>The raw row counts on disk, struck or not: profile, memories, samples, listens.</summary>
    private int[] Raw()
    {
        int N(string file, string prop)
        {
            var b = Box().Read(file);
            if (b is null) return 0;
            using var d = JsonDocument.Parse(b);
            return d.RootElement.TryGetProperty(prop, out var a) ? a.GetArrayLength() : 0;
        }
        return [N("store", "profile"), N("store", "memories"), N("style", "samples"), N("music", "listens")];
    }

    [Fact]
    public void Delete_Strikes_CountSame()
    {
        var s = Store();
        var p = Propose(s, "بتحب القهوة");
        s.Confirm(p.Id);
        Assert.True(s.Delete(p.Id));
        Assert.Empty(s.Profile());
        Assert.Equal(1, Raw()[0]);
        var a = Assert.Single(s.Archive());
        Assert.Equal(StruckBy.Him, a.By);
        Assert.False(a.IsMemory);
        Assert.Equal(_now, a.StruckAt);
        Assert.False(s.Delete(p.Id));   // already struck
    }

    [Fact]
    public void DeleteMemory_Strikes_CountSame()
    {
        var s = Store();
        var m = s.AddMemory("بيحب الجبل", MemoryKind.Preference);
        Assert.True(s.DeleteMemory(m.Id));
        Assert.Empty(s.Memories());
        Assert.Equal(1, Raw()[1]);
        Assert.True(Assert.Single(s.Archive()).IsMemory);
    }

    [Fact]
    public void Reject_StrikesAndBlocks()
    {
        var s = Store();
        var p = Propose(s, "بتحب الشاي");
        Assert.True(s.Reject(p.Id));
        Assert.Empty(s.Profile());
        Assert.Equal(1, Raw()[0]);
        Assert.True(Assert.Single(s.Archive()).WasRejected);
        Assert.Null(s.Propose("بتحب الشاي", ProfileCategory.Likes, Chat(), Sensitivity.None));
    }

    [Fact]
    public void Restore_Rejected_BackAsProposedUnblocked()
    {
        var s = Store();
        var p = Propose(s, "بتحب الشاي");
        s.Reject(p.Id);
        Assert.True(s.Restore(p.Id));
        var back = Assert.Single(s.Profile());
        Assert.Equal(ItemStatus.Proposed, back.Status);
        Assert.Null(back.StruckAt);
        Assert.Empty(s.Archive());
        // The block is lifted: the same words fold into the restored row, not null.
        Assert.NotNull(s.Propose("بتحب الشاي", ProfileCategory.Likes, Chat(), Sensitivity.None));
        Assert.False(s.Restore(p.Id));   // not struck any more
    }

    [Fact]
    public void Restore_DeletedConfirmed_BackConfirmed()
    {
        var s = Store();
        var p = Propose(s, "بتصحى بكير");
        s.Confirm(p.Id);
        s.Delete(p.Id);
        Assert.Null(s.Propose("بتصحى بكير", ProfileCategory.Routines, Chat(), Sensitivity.None));   // no silent comeback
        Assert.True(s.Restore(p.Id));
        Assert.Equal(ItemStatus.Confirmed, Assert.Single(s.ForPrompt("", 400)).Status);
    }

    [Fact]
    public void Struck_NotInForPromptMemoriesOrOnline()
    {
        var s = Store();
        var p = Propose(s, "بتحب الجبل كتير");
        s.Confirm(p.Id);
        var m = s.AddMemory("عنده قطة اسمها نور", MemoryKind.Fact);
        Assert.Contains("الجبل", OnlinePolicy.Personal(s, "الجبل نور", 400));
        s.Delete(p.Id);
        s.DeleteMemory(m.Id);
        Assert.Empty(s.ForPrompt("", 400));
        Assert.Empty(s.Memories());
        Assert.Empty(s.Memories("قطة"));
        Assert.Equal("", OnlinePolicy.Personal(s, "الجبل نور", 400));
        // The policy filters by itself too, whatever it is handed.
        var raw = new ProfileItem("x", "بتحب الجبل", ProfileCategory.Likes, [Chat()], Confidence.Low, ItemStatus.Confirmed, Sensitivity.None, _now, StruckAt: _now, StruckBy: StruckBy.Him);
        Assert.Empty(OnlinePolicy.Profile([raw]));
        Assert.Empty(OnlinePolicy.Memories([new MemoryItem("y", "قطة", MemoryKind.Fact, _now, StruckAt: _now, StruckBy: StruckBy.Tidy)]));
    }

    [Fact]
    public void Caps_ConfirmedNeverTrimmed()
    {
        var s = Store();
        for (int i = 0; i < 600; i++)
        {
            _now = _now.AddMinutes(1);
            s.Confirm(Propose(s, $"شي مؤكد رقم {i}").Id);
        }
        Assert.Equal(600, s.Profile().Count);
        Assert.Equal(600, Raw()[0]);
    }

    [Fact]
    public void Caps_OnlyProposalsTrimmed()
    {
        var s = Store();
        var keep = Propose(s, "أول شي أكّدو");
        s.Confirm(keep.Id);
        var gone = Propose(s, "هاد رح ينحذف هو والباقي");
        s.Delete(gone.Id);   // struck rows never count and never go
        for (int i = 0; i < MindStore.MaxProfile + 5; i++)
        {
            _now = _now.AddMinutes(1);
            Propose(s, $"اقتراح رقم {i}");
        }
        var live = s.Profile();
        Assert.Equal(MindStore.MaxProfile, live.Count(i => i.Status == ItemStatus.Proposed));
        Assert.Contains(live, i => i.Id == keep.Id);
        Assert.DoesNotContain(live, i => i.Text == "اقتراح رقم 0");
        Assert.Single(s.Archive());   // the struck one is still there
    }

    [Fact]
    public void AddMemory_Over2000_NoneRemoved()
    {
        var s = Store();
        for (int i = 0; i < MindStore.MaxMemories + 5; i++)
        {
            _now = _now.AddSeconds(1);
            s.AddMemory($"ذكرى {i}", MemoryKind.Event);
        }
        Assert.Equal(MindStore.MaxMemories + 5, s.Memories().Count);
        Assert.Equal(MindStore.MaxMemories + 5, Raw()[1]);
    }

    [Fact]
    public void SampleAndListenCaps_StrikeOldestDays_NotRemove()
    {
        var s = Store(days: 3650);
        for (int i = 0; i < MindStore.MaxSamples + 3; i++) s.AddSamples(LearnSource.Examples, [$"مثال {i}"]);
        Assert.Equal(MindStore.MaxSamples, s.Style().Samples);
        Assert.Equal(MindStore.MaxSamples + 3, Raw()[2]);
        for (int i = 0; i < MindStore.MaxListens + 2; i++) s.AddListen($"أغنية {i}", _now.AddSeconds(i));
        Assert.Equal(MindStore.MaxListens, s.Listens().Count);
        Assert.Equal(MindStore.MaxListens + 2, Raw()[3]);
    }

    [Fact]
    public void Retain_ChatSamplesPastDays_StruckNotRemoved()
    {
        var s = Store(days: 7);
        s.AddSamples(LearnSource.Chats, ["شو عم تعمل هلق"]);
        s.AddSamples(LearnSource.Examples, ["هلا والله"]);
        s.AddListen("Shams", _now);
        _now = _now.AddDays(8);
        s.AddMemory("بعد أسبوع", MemoryKind.Event);   // any write applies the rule
        s.AddSamples(LearnSource.Examples, ["تاني مثال"]);
        Assert.Equal(2, s.Samples("", 10).Count);   // the chat line is not shown
        Assert.Equal(3, Raw()[2]);   // the chat line is struck, not gone
        Assert.Empty(s.Listens());
        Assert.Equal(1, Raw()[3]);
    }

    [Fact]
    public void Retain_SnippetsKept()
    {
        var s = Store(days: 7);
        s.Propose("بتحب المشي", ProfileCategory.Likes, Chat("طلعت مشيت ساعة"), Sensitivity.None);
        _now = _now.AddDays(8);
        s.AddMemory("بعد أسبوع", MemoryKind.Event);
        Assert.Equal("طلعت مشيت ساعة", Assert.Single(s.Profile()).Sources[0].Snippet);
    }

    [Fact]
    public void OldFile_NoStruckField_ReadsLive()
    {
        // A 0.38 file: no struckAt / struckBy / source / confirmedAt on memories.
        const string old = """
            {"profile":[{"item":{"id":"aa","text":"بتحب الجبل","category":"Likes","sources":[{"kind":"Chats","at":"2026-12-01T10:00:00+03:00"}],"confidence":"Low","status":"Confirmed","sensitive":"None","createdAt":"2026-12-01T10:00:00+03:00","confirmedAt":"2026-12-02T10:00:00+03:00"},"hashes":["h1"]}],
             "rejected":[],"memories":[{"id":"bb","text":"عنده قطة","kind":"Fact","at":"2026-12-01T10:00:00+03:00","sensitive":"None"}]}
            """;
        Box().Write("store", Encoding.UTF8.GetBytes(old));
        var s = Store();
        Assert.Equal("aa", Assert.Single(s.Profile()).Id);
        var m = Assert.Single(s.Memories());
        Assert.True(m.IsLive);
        Assert.Null(m.Source);
        Assert.Empty(s.Archive());
    }

    [Fact]
    public void Confirm_SetsConfirmedAt()
    {
        var s = Store();
        var m = s.AddMemory("بيشرب قهوة", MemoryKind.Preference, source: ItemSourceKind.ByHand);
        Assert.Null(m.ConfirmedAt);
        _now = _now.AddDays(40);
        Assert.True(s.Confirm(m.Id));
        var back = Assert.Single(s.Memories());
        Assert.Equal(_now, back.ConfirmedAt);
        Assert.Equal(ItemSourceKind.ByHand, back.Source);
        s.DeleteMemory(m.Id);
        Assert.False(s.Confirm(m.Id));   // a struck one is not «لسّا»
        Assert.False(s.Confirm("nope"));
    }

    [Fact]
    public void Archive_ListsStruckNewestFirst()
    {
        var s = Store();
        var a = s.AddMemory("أولى", MemoryKind.Fact);
        var b = Propose(s, "تانية");
        var c = s.AddMemory("تالتة", MemoryKind.Fact);
        s.DeleteMemory(a.Id);
        _now = _now.AddMinutes(5);
        s.Delete(b.Id);
        _now = _now.AddMinutes(5);
        s.Strike(c.Id, StruckBy.Tidy);
        Assert.Equal([c.Id, b.Id, a.Id], s.Archive().Select(x => x.Id).ToArray());
        Assert.Equal(StruckBy.Tidy, s.Archive()[0].By);
    }

    [Fact]
    public void ForgetAll_StillDeletesEverything()
    {
        var s = Store();
        s.Delete(Propose(s, "بتحب الجبل").Id);
        s.AddMemory("شي", MemoryKind.Fact);
        s.ForgetAll();
        Assert.False(Directory.Exists(_dir));
        Assert.Empty(Store().Archive());
    }

    [Fact]
    public void NoOperation_DropsRowCount()
    {
        var s = Store(days: 3650);
        var p = Propose(s, "اقتراح أول");
        var q = Propose(s, "اقتراح تاني");
        var m = s.AddMemory("ذكرى", MemoryKind.Fact);
        s.AddSamples(LearnSource.Examples, ["مثال واحد"]);
        s.AddListen("Shams", _now);
        var before = Raw();
        Assert.Equal([2, 1, 1, 1], before);

        s.Confirm(p.Id); s.Edit(p.Id, "اقتراح أول معدّل"); s.Confirm(m.Id);
        s.Reject(q.Id); s.Restore(q.Id); s.Delete(q.Id); s.Restore(q.Id);
        s.Strike(p.Id, StruckBy.Tidy); s.Restore(p.Id);
        s.DeleteMemory(m.Id); s.Restore(m.Id);
        s.Propose("اقتراح تاني", ProfileCategory.Likes, Chat(), Sensitivity.None);
        s.AddSamples(LearnSource.Examples, ["مثال واحد", "مثال اتنين"]);
        s.AddListen("Shams", _now);
        _ = s.Profile(); _ = s.Memories(); _ = s.ForPrompt("", 100); _ = s.Archive(); _ = s.Style(); _ = s.Samples("", 5); _ = s.Listens(); _ = s.Export();

        var after = Raw();
        Assert.Equal(before[0], after[0]);
        Assert.Equal(before[1], after[1]);
        Assert.Equal(before[2] + 1, after[2]);
        Assert.Equal(before[3] + 1, after[3]);
    }
}
