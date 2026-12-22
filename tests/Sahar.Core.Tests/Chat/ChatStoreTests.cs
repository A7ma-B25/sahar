using System.Text;
using Sahar.Core.Chat;
using Sahar.Core.Mind.Memory;
using Xunit;

namespace Sahar.Core.Tests.Chat;

public class ChatStoreTests
{
    private sealed class Box : ISecretBox
    {
        public readonly Dictionary<string, byte[]> Files = [];
        public bool Locked;
        /// <summary>Reads fail (the mutex is held elsewhere), writes still work: the review I5 case.</summary>
        public bool Busy;
        public readonly List<string> Writes = [];
        /// <summary>Files that are there but do not open (damaged): Read is null, TryRead still true.</summary>
        public readonly HashSet<string> Damaged = [];
        /// <summary>Files that cannot be read this moment (busy, locked): TryRead is false.</summary>
        public readonly HashSet<string> BusyFiles = [];
        public byte[]? Read(string name) => Locked || Busy || Damaged.Contains(name) || BusyFiles.Contains(name) ? null : Files.TryGetValue(name, out var b) ? b : null;
        public readonly List<string> TryReads = [];
        public bool TryRead(string name, out byte[]? data) { TryReads.Add(name); data = Read(name); return !Locked && !Busy && !BusyFiles.Contains(name); }
        public IReadOnlyList<string> Names() => [.. Files.Keys.Where(k => !k.EndsWith(".bad", StringComparison.Ordinal))];
        public bool KeepAside(string name)
        {
            if (Locked || BusyFiles.Contains(name) || !Files.Remove(name, out var b)) return false;
            Files[name + ".bad"] = b;
            Damaged.Remove(name);
            return true;
        }
        /// <summary>Names whose write or delete fails (a disk error on that one file).</summary>
        public readonly HashSet<string> FailNames = [];
        public void Write(string name, ReadOnlySpan<byte> data) { if (Locked) throw new MindStoreException("locked"); if (FailNames.Contains(name)) throw new IOException("disk"); Files[name] = data.ToArray(); Writes.Add(name); }
        public void Delete(string name) { if (Locked) throw new MindStoreException("locked"); if (FailNames.Contains(name)) throw new IOException("disk"); Files.Remove(name); }
    }

    private DateTimeOffset _now = new(2026, 11, 20, 9, 30, 0, TimeSpan.FromHours(3));
    private int _days = 30;
    private ChatStore Store(Box box) => new(box, () => _now, () => _days);
    private ChatEntry Me(string text) => new(_now, ChatWho.Me, ChatLine.Text, text);
    private ChatEntry Her(string text) => new(_now, ChatWho.Her, ChatLine.Text, text);

    [Fact]
    public void ToolCards_RoundTripWithTheirToolLabel()
    {
        var box = new Box();
        var id = Store(box).Append(null, Me("اقرالي الملف"));
        Store(box).Append(id, new ChatEntry(_now, ChatWho.Her, ChatLine.Tool, "محتوى") { Tool = "mcp.files.read_file" });
        Store(box).Append(id, new ChatEntry(_now, ChatWho.Her, ChatLine.Image, "sahar-image-20261128-090507.jpg") { Tool = "image.make" });
        Store(box).Append(id, new ChatEntry(_now, ChatWho.Her, ChatLine.Voice, "sahar-voice-20261128-090507.wav") { Tool = "voice.make" });
        var back = Store(box).Load(id);
        Assert.Equal([ChatLine.Text, ChatLine.Tool, ChatLine.Image, ChatLine.Voice], back.Select(m => m.Kind));
        Assert.Equal("mcp.files.read_file", back[1].Tool);
        Assert.Equal("اقرالي الملف", Store(box).List()[0].Title);
    }

    [Fact]
    public void Append_NewConversation_TitleFromTheFirstLineAboutFourWords()
    {
        var box = new Box();
        var s = Store(box);
        var id = s.Append(null, Me("صباح الخير يا سحورة كيفك اليوم"));
        s.Append(id, Her("صباح النور!"));
        var list = s.List();
        Assert.Single(list);
        Assert.Equal("صباح الخير يا سحورة", list[0].Title);
        Assert.Equal(2, list[0].Count);
        Assert.Equal("صباح النور!", list[0].LastLine);
        Assert.Equal(2, s.Load(id).Count);
        Assert.Equal(ChatWho.Her, s.Load(id)[1].Who);
    }

    [Fact]
    public void List_NewestFirst_RenameAndDelete()
    {
        var s = Store(new Box());
        var a = s.Append(null, Me("أول"));
        _now = _now.AddMinutes(5);
        var b = s.Append(null, Me("تاني"));
        Assert.Equal([b, a], s.List().Select(c => c.Id));
        s.Rename(a, "سمّيته");
        Assert.Equal("سمّيته", s.List().Single(c => c.Id == a).Title);
        s.Delete(b);
        Assert.Equal([a], s.List().Select(c => c.Id));
        Assert.Empty(s.Load(b));
    }

    // Ahmed's decision 2: deleting a conversation strikes it (2هـ-2): gone from the list, its file kept, in the archive.
    [Fact]
    public void Delete_StrikesNotRemoves()
    {
        var box = new Box();
        var s = Store(box);
        var a = s.Append(null, Me("أول سطر عن الشغل"));
        var b = s.Append(null, Me("تاني"));
        _now = _now.AddMinutes(3);
        s.Delete(a);
        Assert.Equal([b], s.List().Select(c => c.Id));
        Assert.Empty(s.Load(a));
        Assert.Contains(ChatStore.FileName(a), box.Files.Keys);   // the file is never removed
        var fresh = Store(box);   // the strike is in the index, so a new process sees it too
        Assert.Equal([b], fresh.List().Select(c => c.Id));
        var struck = Assert.Single(fresh.Struck());
        Assert.Equal((a, "أول سطر عن الشغل", _now), (struck.Id, struck.Title, struck.StruckAt));
        Assert.Equal(0, fresh.OldCount());
        _now = _now.AddDays(40);
        Store(box).Prune();
        Assert.Contains(ChatStore.FileName(a), box.Files.Keys);   // nor by the days
    }

    [Fact]
    public void Restore_ChatBack()
    {
        var box = new Box();
        var s = Store(box);
        var a = s.Append(null, Me("رجّعيها"));
        s.Append(a, Her("أكيد"));
        s.Delete(a);
        Assert.False(s.Restore("nope"));
        Assert.True(Store(box).Restore(a));
        var back = Store(box);
        Assert.Equal([a], back.List().Select(c => c.Id));
        Assert.Equal(2, back.Load(a).Count);
        Assert.Empty(back.Struck());
        Assert.False(back.Restore(a));   // already live
    }

    [Fact]
    public void Delete_ThenNewLine_GoesToAFreshConversation_TheStruckOneKept()
    {
        var box = new Box();
        var s = Store(box);
        var a = s.Append(null, Me("قديمة"));
        s.Delete(a);
        var b = s.Append(a, Her("جواب متأخر"));
        Assert.NotEqual(a, b);
        Assert.Single(Store(box).Struck());
        Assert.Single(Store(box).Load(b));
    }

    // Review ruling: a struck Claude conversation goes to the archive under an id of its own; Claude's next line starts a
    // fresh one; it never comes back unless he asks («رجّعيها»).
    [Fact]
    public void Strike_LinkChat_NextLinkLineStartsFresh_OldStaysInArchive()
    {
        var box = new Box();
        var s = Store(box);
        s.Append(ChatStore.LinkId, Me("من Claude"));
        s.Append(ChatStore.LinkId, Her("أهلين"));
        s.Delete(ChatStore.LinkId);
        Assert.Empty(s.Load(ChatStore.LinkId));
        var old = Assert.Single(Store(box).Struck());
        Assert.NotEqual(ChatStore.LinkId, old.Id);
        Assert.Contains(ChatStore.FileName(old.Id), box.Files.Keys);   // its words moved under its own id, nothing lost
        // review M4: before Claude's next line, the old link file is gone or holds nothing
        Assert.True(!box.Files.TryGetValue(ChatStore.FileName(ChatStore.LinkId), out var left) || Encoding.UTF8.GetString(left) == "[]");
        s.Append(ChatStore.LinkId, Me("جلسة جديدة"));
        var fresh = Store(box);
        Assert.Equal(["جلسة جديدة"], fresh.Load(ChatStore.LinkId).Select(m => m.Text));
        Assert.Equal(old.Id, Assert.Single(fresh.Struck()).Id);   // still in the archive
        Assert.DoesNotContain(fresh.List(), c => c.Id == old.Id);
    }

    // Review I1: the old link file left behind (its clean-up failed, or a crash came first) never comes back as a live
    // Claude conversation with the old words; the struck copy stays in the archive.
    [Fact]
    public void Strike_LinkChat_OrphanLinkFileAfterReload_DoesNotComeBack()
    {
        var box = new Box();
        var s = Store(box);
        s.Append(ChatStore.LinkId, Me("من Claude"));
        s.Append(ChatStore.LinkId, Her("أهلين"));
        var oldFile = box.Files[ChatStore.FileName(ChatStore.LinkId)];
        s.Delete(ChatStore.LinkId);
        box.Files[ChatStore.FileName(ChatStore.LinkId)] = oldFile;   // the clean-up never happened
        var after = Store(box);
        Assert.Empty(after.Load(ChatStore.LinkId));
        Assert.DoesNotContain(after.List(), c => c.Id == ChatStore.LinkId);
        var old = Assert.Single(after.Struck());
        Assert.True(after.Restore(old.Id));
        Assert.Equal(2, Store(box).Load(old.Id).Count);
    }

    // Review M1: the old link file that cannot be cleaned stops nothing else: what is said next is still saved.
    [Fact]
    public void Strike_LinkChat_CleanUpFails_SavingGoesOn()
    {
        var box = new Box();
        var s = Store(box);
        s.Append(ChatStore.LinkId, Me("من Claude"));
        box.FailNames.Add(ChatStore.FileName(ChatStore.LinkId));
        Assert.True(s.Delete(ChatStore.LinkId));
        Assert.True(s.Saving);
        var b = s.Append(null, Me("بعدها"));
        Assert.Single(Store(box).Load(b));
        Assert.Empty(Store(box).Load(ChatStore.LinkId));
        Assert.Single(Store(box).Struck());
    }

    // Review M2: a link chat that cannot be read this moment is not struck, and Delete says so (the window keeps it).
    [Fact]
    public void Delete_UnreadableLinkChat_NotStruck_SaysFalse()
    {
        var box = new Box();
        Store(box).Append(ChatStore.LinkId, Me("من Claude"));
        box.BusyFiles.Add(ChatStore.FileName(ChatStore.LinkId));
        var s = Store(box);
        Assert.False(s.Delete(ChatStore.LinkId));
        Assert.Empty(s.Struck());
        var a = s.Append(null, Me("عادية"));
        Assert.True(s.Delete(a));
        Assert.False(s.Delete(a));   // already struck
        Assert.False(s.Delete("nope"));
    }

    [Fact]
    public void Restore_StruckLinkChat_ComesBackWithItsMessages()
    {
        var box = new Box();
        var s = Store(box);
        s.Append(ChatStore.LinkId, Me("من Claude"));
        s.Append(ChatStore.LinkId, Her("أهلين"));
        s.Delete(ChatStore.LinkId);
        s.Append(ChatStore.LinkId, Me("جلسة جديدة"));
        var old = Assert.Single(Store(box).Struck());
        Assert.True(Store(box).Restore(old.Id));
        var back = Store(box);
        Assert.Equal(["من Claude", "أهلين"], back.Load(old.Id).Select(m => m.Text));
        Assert.Single(back.Load(ChatStore.LinkId));   // the new session's conversation is its own
        Assert.Empty(back.Struck());
    }

    // Review minor 8: the daily prune never removes a struck conversation that has messages, nor its file.
    [Fact]
    public void Prune_KeepsStruckChatsWithMessages()
    {
        var box = new Box();
        var s = Store(box);
        var a = s.Append(null, Me("محذوفة بس محفوظة"));
        s.Delete(a);
        _now = _now.AddDays(400);
        Store(box).Prune();
        Assert.Contains(ChatStore.FileName(a), box.Files.Keys);
        Assert.Equal(a, Assert.Single(Store(box).Struck()).Id);
        Assert.True(Store(box).Restore(a));
    }

    [Fact]
    public void Prune_PastCut_KeptButHidden()
    {
        var box = new Box();
        var s = Store(box);
        var old = s.Append(null, Me("OLDMARK"));
        _now = _now.AddDays(20);
        var mixed = s.Append(null, Me("بالنص"));
        _now = _now.AddDays(11);   // the first is now 31 days old, the second 11
        s.Append(mixed, Her("جديد"));
        s.Prune();
        Assert.DoesNotContain(s.List(), c => c.Id == old);
        Assert.Equal(2, s.Load(mixed).Count);
        _now = _now.AddDays(20);   // «بالنص» is 31 days old now, «جديد» 20
        s.Prune();
        Assert.Equal(["جديد"], s.Load(mixed).Select(m => m.Text));
        Assert.Empty(s.Load(old));
        Assert.True(box.Files.ContainsKey(ChatStore.FileName(old)));   // kept in the box
        Assert.Contains("OLDMARK", Encoding.UTF8.GetString(box.Files[ChatStore.FileName(old)]));
        Assert.Equal(2, System.Text.Json.JsonDocument.Parse(box.Files[ChatStore.FileName(mixed)]).RootElement.GetArrayLength());
    }

    [Fact]
    public void Save_PastCut_KeptButHidden()
    {
        var box = new Box();
        var s = Store(box);
        var id = s.Append(null, Me("OLDMARK"));
        _now = _now.AddDays(31);
        s.Append(id, Her("جديد"));   // Save runs on every append
        Assert.Equal(["جديد"], s.Load(id).Select(m => m.Text));
        Assert.Contains("OLDMARK", Encoding.UTF8.GetString(box.Files[ChatStore.FileName(id)]));
    }

    [Fact]
    public void ReplaceAt_IndexIsWhatLoadShowed_HiddenOldLinesAreNotCounted()
    {
        var s = Store(new Box());
        var id = s.Append(null, Me("OLDMARK"));
        _now = _now.AddDays(31);
        s.Append(id, new ChatEntry(_now, ChatWho.Her, ChatLine.Ask, "بتسمحلي؟"));
        s.ReplaceAt(id, 0, m => m with { Answer = "yes" });
        Assert.Equal("yes", s.Load(id)[0].Answer);
        _days = 90;
        Assert.Null(s.Load(id)[0].Answer);
    }

    [Fact]
    public void Prune_UnreadableChatFile_IsNeverDeleted()
    {
        var box = new Box();
        var id = Store(box).Append(null, Me("هلا"));
        box.Files[ChatStore.FileName(id)] = [1, 2, 3];   // garbage that decrypts to no JSON
        Store(box).Prune();
        Assert.Equal([1, 2, 3], box.Files[ChatStore.FileName(id) + ".bad"]);
    }

    [Fact]
    public void Prune_DamagedChatFile_KeptAsideNotDeleted()
    {
        var box = new Box();
        var id = Store(box).Append(null, Me("OLDMARK"));
        var old = box.Files[ChatStore.FileName(id)];
        box.Damaged.Add(ChatStore.FileName(id));
        Store(box).Prune();
        Assert.Equal(old, box.Files[ChatStore.FileName(id) + ".bad"]);
    }

    [Fact]
    public void Append_ToDamagedChat_KeptAsideAndNewLineSaved()
    {
        var box = new Box();
        var id = Store(box).Append(null, Me("OLDMARK"));
        var old = box.Files[ChatStore.FileName(id)];
        box.Damaged.Add(ChatStore.FileName(id));
        Store(box).Append(id, Me("جديد"));
        Assert.Equal(["جديد"], Store(box).Load(id).Select(m => m.Text));
        Assert.Equal(old, box.Files[ChatStore.FileName(id) + ".bad"]);
    }

    [Fact]
    public void Prune_BusyChat_NotDeleted()
    {
        var box = new Box();
        var id = Store(box).Append(null, Me("OLDMARK"));
        var old = box.Files[ChatStore.FileName(id)];
        box.BusyFiles.Add(ChatStore.FileName(id));
        Store(box).Prune();
        Assert.Equal(old, box.Files[ChatStore.FileName(id)]);
        Assert.Contains(id, IndexText(box));
    }

    [Fact]
    public void Append_ToBusyChat_WrittenWhenReadable()
    {
        var box = new Box();
        var id = Store(box).Append(null, Me("قبل"));
        box.BusyFiles.Add(ChatStore.FileName(id));
        var s = Store(box);
        s.Append(id, Me("بعد"));
        box.BusyFiles.Clear();
        _now = _now.AddMinutes(2);
        s.Prune();   // the file reads again: his line is written next to what was there
        Assert.Equal(["قبل", "بعد"], Store(box).Load(id).Select(m => m.Text));
    }

    [Fact]
    public void Heal_WaitsItsTurn_OneTryPerWindow()
    {
        var box = new Box();
        var id = Store(box).Append(null, Me("قبل"));
        var file = ChatStore.FileName(id);
        box.BusyFiles.Add(file);
        var s = Store(box);
        box.TryReads.Clear();
        s.Append(id, Me("1"));   // loads the chat: one try, busy
        s.Append(id, Me("2"));
        s.Append(id, Me("3"));
        Assert.Equal(1, box.TryReads.Count(n => n == file));
        box.BusyFiles.Clear();
        _now = _now.AddMinutes(2);
        s.Append(id, Me("4"));   // the window passed: tried again, healed, written
        Assert.Equal(2, box.TryReads.Count(n => n == file));
        Assert.Equal(["قبل", "1", "2", "3", "4"], Store(box).Load(id).Select(m => m.Text));
    }

    [Fact]
    public void Prune_DamagedIndex_NeverSweepsTheChats_AndIsKeptAside()
    {
        var box = new Box();
        var a = Store(box).Append(null, Me("أول"));
        var b = Store(box).Append(null, Me("تاني"));
        var bad = new byte[] { 9, 9, 9 };
        box.Files[ChatStore.IndexName] = bad;
        int kept = 0;
        var s = Store(box);
        s.KeptAside = () => kept++;
        s.Prune();
        Assert.True(box.Files.ContainsKey(ChatStore.FileName(a)));
        Assert.True(box.Files.ContainsKey(ChatStore.FileName(b)));
        Assert.Equal(bad, box.Files[ChatStore.IndexName + ".bad"]);
        Assert.Equal(1, kept);
    }

    [Fact]
    public void Restart_AfterDamagedIndex_OldChatsSurviveAndShowAgain()
    {
        var box = new Box();
        var a = Store(box).Append(null, Me("أول حكي"));
        _now = _now.AddMinutes(1);
        var b = Store(box).Append(null, Me("تاني حكي"));
        box.Files[ChatStore.IndexName] = [9, 9, 9];
        Store(box).Prune();   // A: finds the damaged index
        Store(box).Prune();   // B: after a restart
        var c = Store(box);
        c.Prune();
        Assert.True(box.Files.ContainsKey(ChatStore.FileName(a)));
        Assert.True(box.Files.ContainsKey(ChatStore.FileName(b)));
        Assert.Equal([b, a], c.List().Select(x => x.Id));
        Assert.Equal(["أول حكي"], c.Load(a).Select(m => m.Text));
        Assert.Equal(["تاني حكي"], c.Load(b).Select(m => m.Text));
    }

    [Fact]
    public void MissingIndex_ChatFilesAdopted_NotDeleted()
    {
        var box = new Box();
        var a = Store(box).Append(null, Me("وين صرنا بالشغل اليوم يا سحر"));
        _now = _now.AddMinutes(1);
        var b = Store(box).Append(null, Me("هلا"));
        box.Files.Remove(ChatStore.IndexName);
        Store(box).Prune();
        var s = Store(box);
        Assert.True(box.Files.ContainsKey(ChatStore.FileName(a)));
        Assert.True(box.Files.ContainsKey(ChatStore.FileName(b)));
        Assert.Equal([b, a], s.List().Select(x => x.Id));
        Assert.Equal("وين صرنا بالشغل اليوم", s.List().Single(x => x.Id == a).Title);
        Assert.Contains(a, IndexText(box));
        Assert.Contains(b, IndexText(box));
    }

    [Fact]
    public void Prune_NeverDeletesUnlistedChatFile()
    {
        var box = new Box();
        var a = Store(box).Append(null, Me("أول"));
        var indexWithA = box.Files[ChatStore.IndexName];
        _now = _now.AddMinutes(1);
        var extra = Store(box).Append(null, Me("مو بالفهرس"));
        var file = box.Files[ChatStore.FileName(extra)];
        box.Files[ChatStore.IndexName] = indexWithA;   // the index lost its row
        var s = Store(box);
        s.Prune();
        Assert.Equal(file, box.Files[ChatStore.FileName(extra)]);
        Assert.Equal([extra, a], s.List().Select(x => x.Id));
        Assert.Contains(extra, IndexText(box));
    }

    [Fact]
    public void RaiseDays_ShowsKeptAgain()
    {
        var s = Store(new Box());
        var id = s.Append(null, Me("قديم"));
        _now = _now.AddDays(31);
        s.Prune();
        Assert.Empty(s.List());
        _days = 90;
        Assert.Equal(["قديم"], s.Load(id).Select(m => m.Text));
    }

    [Fact]
    public void OldCount_CountsHiddenConversations()
    {
        var s = Store(new Box());
        s.Append(null, Me("قديم 1"));
        s.Append(null, Me("قديم 2"));
        _now = _now.AddDays(20);
        var mixed = s.Append(null, Me("بالنص"));
        _now = _now.AddDays(11);
        s.Append(mixed, Her("جديد"));   // «بالنص» is hidden, but «جديد» keeps the conversation alive
        Assert.Equal(2, s.OldCount());
        _days = 90;
        Assert.Equal(0, s.OldCount());
    }

    [Fact]
    public void ForgetAll_StillDeletesOldChats()
    {
        var dir = Directory.CreateTempSubdirectory("chatold").FullName;
        try
        {
            var box = new SecretBox(dir, new TestKeyWrap());
            var s = new ChatStore(box, () => _now, () => _days);
            var id = s.Append(null, Me("SENTINEL قديم"));
            _now = _now.AddDays(31);
            s.Prune();
            Assert.Equal(1, s.OldCount());
            box.ForgetAll();
            Assert.Equal(0, new ChatStore(new SecretBox(dir, new TestKeyWrap()), () => _now, () => 3650).OldCount());
            Assert.Empty(new ChatStore(new SecretBox(dir, new TestKeyWrap()), () => _now, () => 3650).Load(id));
        }
        finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
    }

    [Fact]
    public void Prune_FollowsTheDaysSetting()
    {
        var s = Store(new Box());
        var id = s.Append(null, Me("هلا"));
        _now = _now.AddDays(8);
        _days = 7;
        Assert.Empty(s.List());
        _days = 90;
        Assert.Single(s.List());
    }

    [Fact]
    public void Files_HoldNoPlaintext_ThroughTheBox()
    {
        // The box encrypts; the store never writes anything outside it (names carry no text).
        var box = new Box();
        var s = Store(box);
        s.Append(null, Me("SENTINEL-سطر-سري"));
        Assert.All(box.Files.Keys, k => Assert.DoesNotContain("SENTINEL", k));
        Assert.Contains(box.Files.Values, v => Encoding.UTF8.GetString(v).Contains("SENTINEL"));   // the fake box is plain: the real one seals it
    }

    [Fact]
    public void LockedBox_ChatStillWorksForTheSession_NotSaved()
    {
        var box = new Box { Locked = true };
        var s = Store(box);
        var id = s.Append(null, Me("بدون حفظ"));
        Assert.False(s.Saving);
        Assert.Single(s.Load(id));
        Assert.Single(s.List());
        Assert.Empty(box.Files);
    }

    // 1أ (8): one failed save does not end saving for the session: what waits goes with a later line, or at her exit.
    [Fact]
    public void AFailedSave_GoesWithALaterLine()
    {
        var box = new Box();
        var s = Store(box);
        var a = s.Append(null, Me("أول"));
        box.Locked = true;
        s.Append(a, Me("تاني"));
        s.Rename(a, "اسم جديد");
        Assert.False(s.Saving);
        box.Locked = false;
        _now = _now.AddMinutes(2);
        var b = s.Append(null, Me("محادثة تانية"));
        Assert.True(s.Saving);
        var back = Store(box);
        Assert.Equal(["أول", "تاني"], back.Load(a).Select(m => m.Text));
        Assert.Equal("اسم جديد", back.List().Single(c => c.Id == a).Title);
        Assert.Single(back.Load(b));
    }

    /// <summary>The real box can make her wait seconds when it is busy: after a refusal she asks it once a minute, not with
    /// every line.</summary>
    [Fact]
    public void AfterARefusal_TheBoxIsAskedOnceAMinute()
    {
        var box = new Box();
        var s = Store(box);
        var a = s.Append(null, Me("أول"));
        box.Locked = true;
        s.Append(a, Me("تاني"));
        box.Locked = false;
        int writes = box.Writes.Count;
        _now = _now.AddSeconds(20);
        s.Append(a, Me("تالت"));
        Assert.Equal(writes, box.Writes.Count);
        Assert.False(s.Saving);
        Assert.True(s.Flush());   // her exit does not wait for the minute
        Assert.Equal(3, Store(box).Load(a).Count);
        Assert.True(s.Saving);
    }

    /// <summary>The box was busy since her start: her exit asks it once more, so the session's lines are not lost.</summary>
    [Fact]
    public void Flush_ReadsTheIndexOnceMore()
    {
        var box = new Box();
        var old = Store(box).Append(null, Me("قديم"));
        box.Busy = true;
        var s = Store(box);
        var fresh = s.Append(null, Me("جديد"));
        box.Busy = false;
        Assert.True(s.Flush());
        Assert.Equal(new[] { fresh, old }.Order(), Store(box).List().Select(c => c.Id).Order());
        Assert.Single(Store(box).Load(fresh));
    }

    /// <summary>One file with a disk error of its own does not hold back the other conversations.</summary>
    [Fact]
    public void OneFileThatFails_DoesNotHoldBackTheOthers()
    {
        var box = new Box();
        var s = Store(box);
        var a = s.Append(null, Me("أول"));
        box.FailNames.Add(ChatStore.FileName(a));
        s.Append(a, Me("تاني"));
        _now = _now.AddMinutes(2);
        var b = s.Append(null, Me("محادثة تانية"));
        Assert.False(s.Saving);
        Assert.Single(Store(box).Load(b));
        Assert.Contains(Store(box).List(), c => c.Id == b);
    }

    [Fact]
    public void Forget_DropsWhatWaitedToBeSaved()
    {
        var box = new Box();
        var s = Store(box);
        var a = s.Append(null, Me("أول"));
        box.Locked = true;
        s.Append(a, Me("سر"));
        box.Locked = false;
        box.Files.Clear();
        s.Forget();
        s.Flush();
        Assert.Empty(box.Files);
    }

    [Fact]
    public void Forget_EmptiesTheSessionCopyToo()
    {
        var box = new Box();
        var s = Store(box);
        s.Append(null, Me("شي"));
        box.Files.Clear();   // «انسي كل شي» shredded the folder
        s.Forget();
        Assert.Empty(s.List());
    }

    // ---- review I5 ----

    private static string IndexText(Box box) => Encoding.UTF8.GetString(box.Files[ChatStore.IndexName]);

    [Fact]
    public void BusyIndexRead_NeverWritesTheIndex_AndOlderChatsComeBackLater()
    {
        var box = new Box();
        var old = Store(box).Append(null, Me("قديم"));
        box.Busy = true;   // her other process holds the box this moment
        var s = Store(box);
        _now = _now.AddMinutes(1);
        var fresh = s.Append(null, Me("جديد"));
        Assert.False(s.Saving);
        Assert.Contains(old, IndexText(box));   // the older chat is still in the index (it was orphaned)
        Assert.DoesNotContain(fresh, IndexText(box));
        box.Busy = false;
        _now = _now.AddMinutes(2);
        Assert.Equal([fresh, old], s.List().Select(c => c.Id));
        Assert.True(s.Saving);
        Assert.Contains(old, IndexText(box));
        Assert.Contains(fresh, IndexText(box));
        Assert.Single(Store(box).Load(fresh));
    }

    [Fact]
    public void NewConversation_TheIndexIsWrittenBeforeItsFile()
    {
        var box = new Box();
        var id = Store(box).Append(null, Me("هلا"));
        Assert.True(box.Writes.IndexOf(ChatStore.IndexName) < box.Writes.IndexOf(ChatStore.FileName(id)));   // a crash between them leaves no orphan
    }

    [Fact]
    public void Prune_DamagedUnlistedFile_KeptAside_AndRowsWithoutAFileDropped()
    {
        var box = new Box();
        var s = Store(box);
        var kept = s.Append(null, Me("باقي"));
        var gone = s.Append(null, Me("راح"));
        box.Files.Remove(ChatStore.FileName(gone));          // a crash before its file
        box.Files[ChatStore.FileName("orphan01")] = [1, 2];   // a file no index row names
        box.Files["memory-facts"] = [3];                       // not hers: never touched
        var t = Store(box);
        t.Prune();
        Assert.False(box.Files.ContainsKey(ChatStore.FileName("orphan01")));
        Assert.Equal([1, 2], box.Files[ChatStore.FileName("orphan01") + ".bad"]);   // adopted, did not open: kept aside, never deleted
        Assert.True(box.Files.ContainsKey("memory-facts"));
        Assert.DoesNotContain(gone, IndexText(box));
        Assert.Contains(kept, IndexText(box));
    }

    [Fact]
    public void Prune_WithTheIndexUnreadable_DeletesNothing()
    {
        var box = new Box();
        var id = Store(box).Append(null, Me("هلا"));
        box.Busy = true;
        Store(box).Prune();
        Assert.True(box.Files.ContainsKey(ChatStore.FileName(id)));
        Assert.Contains(id, IndexText(box));
    }

    [Fact]
    public void AskMessages_KeepTheirAnswer()
    {
        var s = Store(new Box());
        var id = s.Append(null, new ChatEntry(_now, ChatWho.Her, ChatLine.Ask, "بدي احفظ ملاحظة. بتسمحلي؟") { Answer = "yes" });
        Assert.Equal("yes", s.Load(id)[0].Answer);
    }

    [Fact]
    public void Brain_RoundTrips_AndOldLinesHaveNone()
    {
        var box = new Box();
        var id = Store(box).Append(null, Me("اشرحلي شي"));
        Store(box).Append(id, Her("هيك…") with { Brain = "online" });
        var again = Store(box).Load(id);
        Assert.Null(again[0].Brain);
        Assert.Equal("online", again[1].Brain);
    }

    // «مكان الخصوصية» (0.41): «امسح نهائياً» and «فضّي الأرشيف»
    [Fact]
    public void PurgeChat_Struck_GoneWithItsFile()
    {
        var box = new Box();
        var s = Store(box);
        var a = s.Append(null, Me("سفرة حلب"));
        s.Delete(a);
        Assert.True(Store(box).Purge(a));
        var after = Store(box);
        Assert.Empty(after.Struck());
        Assert.DoesNotContain(ChatStore.FileName(a), box.Files.Keys);
        Assert.False(after.Restore(a));
        Assert.False(after.Purge(a));
    }

    // final review I2: a Claude chat whose emptying failed at strike time stays hidden only while its struck copy exists;
    // purging the copy takes the leftover with it, or the next load would adopt the purged words back as live.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PurgeChat_StruckLinkCopy_LeftoverDoesNotComeBack(bool all)
    {
        var box = new Box();
        var s = Store(box);
        s.Append(ChatStore.LinkId, Me("سر من Claude"));
        var full = box.Files[ChatStore.FileName(ChatStore.LinkId)];
        s.Delete(ChatStore.LinkId);
        box.Files[ChatStore.FileName(ChatStore.LinkId)] = full;   // the emptying failed
        var copy = Assert.Single(Store(box).Struck()).Id;
        if (all) Assert.NotNull(Store(box).PurgeArchive());
        else Assert.True(Store(box).Purge(copy));
        var after = Store(box);
        Assert.DoesNotContain(after.List(), c => c.Id == ChatStore.LinkId);
        Assert.Empty(after.Load(ChatStore.LinkId));
    }

    // 0.41 note 2: the index could not be written: not «done» (its row would stay listed until the next start).
    [Fact]
    public void Purge_IndexWriteFails_NotDone()
    {
        var box = new Box();
        var s = Store(box);
        var a = s.Append(null, Me("سفرة حلب"));
        var b = s.Append(null, Me("سفرة حمص"));
        s.Delete(a);
        s.Delete(b);
        box.FailNames.Add(ChatStore.IndexName);
        Assert.False(Store(box).Purge(a));
        Assert.Null(Store(box).PurgeArchive());
    }

    [Fact]
    public void PurgeChat_Live_Refused()
    {
        var box = new Box();
        var s = Store(box);
        var a = s.Append(null, Me("لسا حيّة"));
        Assert.False(s.Purge(a));
        Assert.False(s.Purge("nope"));
        Assert.Equal([a], Store(box).List().Select(c => c.Id));
    }

    [Fact]
    public void PurgeArchive_OldMessagesInLiveChat_RestStays()
    {
        var box = new Box();
        var real = _now;
        _now = real.AddDays(-40);
        var a = Store(box).Append(null, Me("حكي قديم"));
        _now = real;
        Store(box).Append(a, Me("حكي اليوم"));
        Assert.Equal(new ChatPurge(0, 1), Store(box).PurgeArchive());
        Assert.Equal([a], Store(box).List().Select(c => c.Id));
        _days = 3650;   // raising the days brings back nothing: the old line is gone, not hidden
        Assert.Equal(["حكي اليوم"], Store(box).Load(a).Select(m => m.Text));
    }

    [Fact]
    public void PurgeArchive_CountsWhatGoes()
    {
        var box = new Box();
        var real = _now;
        _now = real.AddDays(-40);
        var old = Store(box).Append(null, Me("كلها قديمة"));
        var mixed = Store(box).Append(null, Me("قديم"));
        _now = real;
        Store(box).Append(mixed, Me("جديد"));
        var struck = Store(box).Append(null, Me("مشطوبة"));
        var live = Store(box).Append(null, Me("حيّة"));
        Store(box).Delete(struck);
        Assert.Equal(new ChatPurge(2, 1), Store(box).Purgeable());
        Assert.Equal(new ChatPurge(2, 1), Store(box).PurgeArchive());
        Assert.Equal(new ChatPurge(0, 0), Store(box).Purgeable());
        Assert.DoesNotContain(ChatStore.FileName(old), box.Files.Keys);
        Assert.DoesNotContain(ChatStore.FileName(struck), box.Files.Keys);
        Assert.Equal(new[] { live, mixed }.Order(), Store(box).List().Select(c => c.Id).Order());
    }
}

public class ChatStoreRealBoxTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("chatbox").FullName;
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    [Fact]
    public void WorksInTheRealSecretBox_EncryptedAtRest_AndGoneAfterForgetAll()
    {
        var box = new SecretBox(_dir, new TestKeyWrap());
        var now = DateTimeOffset.Now;
        var s = new ChatStore(box, () => now);
        var id = s.Append(null, new ChatEntry(now, ChatWho.Me, ChatLine.Text, "SENTINEL سطر سري"));
        Assert.True(s.Saving);
        foreach (var f in Directory.EnumerateFiles(_dir))
            Assert.DoesNotContain("SENTINEL", System.Text.Encoding.UTF8.GetString(File.ReadAllBytes(f)));
        Assert.Single(new ChatStore(new SecretBox(_dir, new TestKeyWrap()), () => now).Load(id));
        var order = new List<string>();
        box.Deleting += order.Add;
        box.ForgetAll();
        Assert.Equal(SecretBox.KeyFile, order[0]);   // the key goes first (crypto-shred)
        Assert.Empty(new ChatStore(new SecretBox(_dir, new TestKeyWrap()), () => now).List());
    }

    [Fact]
    public void ForgetAll_StillErasesStruckChats()
    {
        var box = new SecretBox(_dir, new TestKeyWrap());
        var now = DateTimeOffset.Now;
        var s = new ChatStore(box, () => now);
        var id = s.Append(null, new ChatEntry(now, ChatWho.Me, ChatLine.Text, "SENTINEL محذوفة"));
        s.Delete(id);
        Assert.Contains(ChatStore.FileName(id), box.Names());   // struck, kept
        box.ForgetAll();
        var after = new ChatStore(new SecretBox(_dir, new TestKeyWrap()), () => now, () => 3650);
        Assert.Empty(after.Struck());
        Assert.Empty(after.Load(id));
        Assert.DoesNotContain(ChatStore.FileName(id), new SecretBox(_dir, new TestKeyWrap()).Names());
    }

    [Fact]
    public void RealBox_TryRead_MissingIsTrue_AndNamesListsItsFiles()
    {
        var box = new SecretBox(_dir, new TestKeyWrap());
        Assert.True(((ISecretBox)box).TryRead("chat-none", out var none));
        Assert.Null(none);
        box.Write("chat-abc", [1, 2, 3]);
        Assert.Contains("chat-abc", box.Names());
        Assert.True(box.TryRead("chat-abc", out var data));
        Assert.Equal([1, 2, 3], data);
    }
}
