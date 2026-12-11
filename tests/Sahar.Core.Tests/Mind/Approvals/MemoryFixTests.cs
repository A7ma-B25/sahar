using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sahar.Core.Mind.Approvals;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Tools;
using Xunit;

namespace Sahar.Core.Tests.Mind.Approvals;

/// <summary>2هـ-2 Task 5: the box's memory fix: one answer, one exact change, only if nothing moved since it was asked.</summary>
public sealed class MemoryFixTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-fix-").FullName;
    private DateTimeOffset _now = new(2026, 12, 11, 10, 0, 0, TimeSpan.Zero);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private MindStore Store() => new(new SecretBox(Path.Combine(_dir, "mind"), new TestKeyWrap()), () => _now, () => new LearnConsent(true, true, true, true), () => 30);
    private SecretBox Box() => new(Path.Combine(_dir, "box"), new TestKeyWrap());
    private ApprovalBook Book(SecretBox? box = null) => new(box ?? Box(), () => _now);

    private MemoryItem Mem(IMindStore s, string text, Sensitivity sens = Sensitivity.None)
    {
        _now += TimeSpan.FromMinutes(1);   // each one a minute newer than the last
        return s.AddMemory(text, MemoryKind.Fact, sens);
    }

    private static TidyFinding Dup(MemoryItem a, MemoryItem b, bool sens = false) => new(TidyKind.Dup, a.Id, b.Id, sens);
    private static TidyFinding Contra(MemoryItem a, MemoryItem b) => new(TidyKind.Contra, a.Id, b.Id, false);
    private static TidyFinding Contra(string a, string b) => new(TidyKind.Contra, a, b, false);
    private static TidyFinding Stale(string a) => new(TidyKind.Stale, a, null, false);
    private static TidyFinding Stale(MemoryItem a) => new(TidyKind.Stale, a.Id, null, false);
    private static bool Live(IMindStore s, string id) => s.Memories().Any(m => m.Id == id);

    [Fact]
    public void Build_Dup_ThreeChoices()
    {
        var s = Store();
        var older = Mem(s, "بحب القهوة"); var newer = Mem(s, "بحب القهوة كتير");
        var (q, opts) = MemoryFix.Build(Dup(older, newer), s);   // A is the older one: he picks which stays, not the clock
        Assert.Equal(MemoryLines.Dup("بحب القهوة", "بحب القهوة كتير"), q);
        Assert.Equal(["خلّي الأولى", "خلّي التانية", "خلّين التنتين"], opts!.Select(o => o.Label));
        Assert.Equal([newer.Id], opts[0].Strike);   // «خلّي الأولى»: the second goes
        Assert.Equal([older.Id], opts[1].Strike);   // «خلّي التانية»: the first goes
        Assert.Empty(opts[2].Strike);               // «خلّين التنتين»: nothing goes
        Assert.All(opts, o => Assert.Empty(o.Confirm));
        Assert.Equal([newer.Id], opts[0].Seen!.Keys);   // each pick carries the print of what it strikes
        Assert.Equal([older.Id], opts[1].Seen!.Keys);
        Assert.Empty(opts[2].Seen!);
    }

    /// <summary>What the tidy really sends: live confirmed profile items and live memories (a Proposed one never reaches it).</summary>
    private ProfileItem Prof(MindStore s, string text)
    {
        _now += TimeSpan.FromMinutes(1);
        var p = s.Propose("tmp " + Guid.NewGuid().ToString("N"), ProfileCategory.Likes, new ItemSource(LearnSource.Chats, _now), Sensitivity.None)!;
        s.Confirm(p.Id);
        s.Edit(p.Id, text);
        return p;
    }

    [Fact]
    public void Build_Contra_ThreeOptions()
    {
        var s = Store();
        var a = Mem(s, "بسكن بالشام"); var b = Mem(s, "بسكن بحلب");
        var (q, opts) = MemoryFix.Build(Contra(a, b), s);
        Assert.Equal(MemoryLines.Contra("بسكن بالشام", "بسكن بحلب"), q);
        Assert.Equal(["الأولى", "التانية", "التنتين غلط"], opts!.Select(o => o.Label));
        Assert.Equal([b.Id], opts[0].Strike);
        Assert.Equal([a.Id], opts[1].Strike);
        Assert.Equal([a.Id, b.Id], opts[2].Strike);
        Assert.All(opts, o => Assert.Empty(o.Confirm));
    }

    [Fact]
    public void Build_Stale_ConfirmOrStrike()
    {
        var s = Store();
        var a = Mem(s, "بشتغل بالمطعم");
        var (q, opts) = MemoryFix.Build(Stale(a), s);
        Assert.Equal(MemoryLines.Stale("بشتغل بالمطعم"), q);
        Assert.Equal(["إي، لسّا", "لا، مش صحيح"], opts!.Select(o => o.Label));
        Assert.Equal([a.Id], opts[0].Confirm);
        Assert.Empty(opts[0].Strike);
        Assert.Equal([a.Id], opts[1].Strike);
        Assert.Empty(opts[1].Confirm);
    }

    [Fact]
    public void Build_Sensitive_NoTextNoOptions()
    {
        var s = Store();
        var a = Mem(s, "عندي سكري نوع تاني"); var b = Mem(s, "عندي سكري");
        var (q, opts) = MemoryFix.Build(Dup(a, b, sens: true), s);
        Assert.Equal(MemoryLines.SensitiveDup, q);
        Assert.Null(opts);
        Assert.Equal(MemoryLines.SensitiveContra, MemoryFix.Build(new(TidyKind.Contra, a.Id, b.Id, true), s).Question);
        Assert.Equal(MemoryLines.SensitiveStale, MemoryFix.Build(new(TidyKind.Stale, a.Id, null, true), s).Question);
        // the finding said no, but the item itself is marked: the same wall
        var h = Mem(s, "شي عادي", Sensitivity.Health); var o = Mem(s, "شي تاني");
        var (q2, opts2) = MemoryFix.Build(Contra(h, o), s);
        Assert.Equal(MemoryLines.SensitiveContra, q2);
        Assert.Null(opts2);
    }

    [Fact]
    public void Build_LongText_CutTo60()
    {
        var s = Store();
        var long1 = new string('ا', 100);
        var a = Mem(s, long1); var b = Mem(s, "قصيرة");
        var (q, _) = MemoryFix.Build(Dup(a, b), s);
        Assert.DoesNotContain(long1, q);
        Assert.Contains(MemoryLines.Clip(long1), q);
        Assert.Contains("…", q);
    }

    [Fact]
    public void Build_TargetGone_NothingToAsk()
    {
        var s = Store();
        var a = Mem(s, "واحد"); var b = Mem(s, "اتنين");
        s.Strike(a.Id, StruckBy.Him);
        var (q, opts) = MemoryFix.Build(Dup(a, b), s);
        Assert.Equal("", q);
        Assert.Null(opts);
    }

    [Fact]
    public void Choose_Pick_AppliesExactlyThatOption()
    {
        var s = Store();
        var a = Mem(s, "بسكن بالشام"); var b = Mem(s, "بسكن بحلب");
        var (q, opts) = MemoryFix.Build(Contra(a, b), s);
        var book = Book();
        var r = book.AddFix(q, opts!, "m1")!;
        Assert.Equal(ApprovalKind.MemoryFix, r.Kind);
        Assert.Equal("memory.fix", r.Tool);
        Assert.True(r.InBox);
        Assert.Equal(r.AskedAt + TimeSpan.FromDays(7), r.ExpiresAt);
        var args = JsonDocument.Parse(r.Args).RootElement;
        Assert.Equal(3, args.GetProperty("options").GetArrayLength());   // every label and id is in the print
        Assert.Equal("التانية", args.GetProperty("options")[1].GetProperty("label").GetString());
        Assert.Equal(a.Id, args.GetProperty("options")[1].GetProperty("strike")[0].GetString());
        Assert.False(string.IsNullOrEmpty(args.GetProperty("options")[1].GetProperty("seen").GetProperty(a.Id).GetString()));

        var (got, opt, first) = book.Choose(r.Id, 1);   // «التانية»: strike A
        Assert.True(first);
        Assert.Equal("التانية", opt!.Label);
        Assert.Equal(ApprovalState.Done, got!.State);
        Assert.Equal("pick=1", got.Reason);
        Assert.True(MemoryFix.Apply(opt, s));
        Assert.False(Live(s, a.Id));
        Assert.True(Live(s, b.Id));
        Assert.Equal(StruckBy.Tidy, s.Archive().Single(x => x.Id == a.Id).By);
    }

    [Fact]
    public void Choose_Stale_ConfirmMovesConfirmedAt()
    {
        var s = Store();
        var a = Mem(s, "بشتغل بالمطعم");
        _now += TimeSpan.FromDays(200);
        var (q, opts) = MemoryFix.Build(Stale(a), s);
        var book = Book();
        var r = book.AddFix(q, opts!, "m1")!;
        var (_, opt, _) = book.Choose(r.Id, 0);
        Assert.True(MemoryFix.Apply(opt!, s));
        Assert.Equal(_now, s.Memories().Single().ConfirmedAt);
        Assert.True(Live(s, a.Id));
    }

    [Fact]
    public void Choose_Twice_SecondRefused()
    {
        var s = Store();
        var a = Mem(s, "واحد"); var b = Mem(s, "اتنين");
        var (q, opts) = MemoryFix.Build(Dup(a, b), s);
        var book = Book();
        var r = book.AddFix(q, opts!, "m1")!;
        Assert.True(book.Choose(r.Id, 0).First);
        var (again, opt, first) = book.Choose(r.Id, 1);
        Assert.False(first);
        Assert.Null(opt);
        Assert.Equal("pick=0", again!.Reason);
        Assert.True(book.Used(r.Print));
        Assert.False(book.Choose(r.Id, 0).First);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(3)]
    public void Choose_OutOfRange_NothingMoves(int pick)
    {
        var s = Store();
        var a = Mem(s, "واحد"); var b = Mem(s, "اتنين");
        var (q, opts) = MemoryFix.Build(Dup(a, b), s);
        var book = Book();
        var r = book.AddFix(q, opts!, "m1")!;
        var (got, opt, first) = book.Choose(r.Id, pick);
        Assert.False(first);
        Assert.Null(opt);
        Assert.Equal(ApprovalState.Pending, got!.State);
        Assert.True(book.Choose(r.Id, 0).First);   // still answerable
    }

    [Fact]
    public void Choose_TamperedOptions_RefusedChanged()
    {
        var s = Store();
        var a = Mem(s, "واحد"); var b = Mem(s, "اتنين"); var c = Mem(s, "تلاتة");
        var (q, opts) = MemoryFix.Build(Dup(a, b), s);
        var box = Box();
        var book = Book(box);
        var r = book.AddFix(q, opts!, "m1")!;
        var root = JsonNode.Parse(box.Read(ApprovalBook.File)!)!;
        root["items"]![0]!["args"] = r.Args.Replace(a.Id, c.Id);   // the strike now names another memory
        box.Write(ApprovalBook.File, Encoding.UTF8.GetBytes(root.ToJsonString()));
        var (got, opt, first) = book.Choose(r.Id, 0);
        Assert.False(first);
        Assert.Null(opt);
        Assert.Equal(ApprovalState.Refused, got!.State);
        Assert.Equal("changed", got.Reason);
        Assert.True(Live(s, c.Id));
    }

    [Fact]
    public void Choose_TamperedOptionsField_RefusedChanged()
    {
        var s = Store();
        var a = Mem(s, "واحد"); var b = Mem(s, "اتنين");
        var (q, opts) = MemoryFix.Build(Dup(a, b), s);
        var box = Box();
        var book = Book(box);
        var r = book.AddFix(q, opts!, "m1")!;
        var root = JsonNode.Parse(box.Read(ApprovalBook.File)!)!;
        root["items"]![0]!["options"]![0]!["label"] = "خلّين التنتين";
        box.Write(ApprovalBook.File, Encoding.UTF8.GetBytes(root.ToJsonString()));
        var (got, _, first) = book.Choose(r.Id, 0);
        Assert.False(first);
        Assert.Equal("changed", got!.Reason);
    }

    [Fact]
    public void Fix_TargetChanged_RefusedNothingMoves()
    {
        var s = Store();
        var a = Mem(s, "بسكن بالشام"); var b = Mem(s, "بسكن بحلب");
        var (_, opts) = MemoryFix.Build(Contra(a, b), s);
        s.Strike(b.Id, StruckBy.Him);   // his own strike in between
        Assert.False(MemoryFix.Apply(opts![2], s));
        Assert.True(Live(s, a.Id));   // A was fine, but nothing moves when any target changed

        var s2 = Store();
        var c = Mem(s2, "اسمي أحمد"); var d = Mem(s2, "اسمي محمد");
        var (_, o2) = MemoryFix.Build(Contra(c, d), s2);
        // the text of D was edited after the question was asked: same id, not the same thing
        var p = s2.Propose("tmp", ProfileCategory.Likes, new ItemSource(LearnSource.Chats, _now), Sensitivity.None)!;
        s2.Confirm(p.Id);
        var (_, o3) = MemoryFix.Build(new TidyFinding(TidyKind.Stale, p.Id, null, false), s2);
        s2.Edit(p.Id, "tmp changed");
        Assert.False(MemoryFix.Apply(o3![1], s2));
        Assert.Contains(s2.Profile(), x => x.Id == p.Id);
        Assert.True(MemoryFix.Apply(o2![2], s2));   // untouched targets still apply
        Assert.False(Live(s2, c.Id));
    }

    [Fact]
    public void Fix_NoOption_IsTrueAndMovesNothing()
    {
        var s = Store();
        var a = Mem(s, "واحد"); var b = Mem(s, "اتنين");
        var (_, opts) = MemoryFix.Build(Dup(a, b), s);
        Assert.True(MemoryFix.Apply(opts![2], s));
        Assert.True(Live(s, a.Id) && Live(s, b.Id));
    }

    [Fact]
    public void Apply_KeepSecond_StrikesFirst()
    {
        var s = Store();
        var a = Mem(s, "بحب القهوة"); var b = Mem(s, "بحب القهوة كتير");
        var (q, opts) = MemoryFix.Build(Dup(a, b), s);
        var book = Book();
        var r = book.AddFix(q, opts!, "m1")!;
        var (got, opt, first) = book.Choose(r.Id, 1);
        Assert.True(first);
        Assert.Equal(("خلّي التانية", "pick=1"), (opt!.Label, got!.Reason));
        Assert.True(MemoryFix.Apply(opt, s));
        Assert.False(Live(s, a.Id));
        Assert.True(Live(s, b.Id));
        var struck = Assert.Single(s.Archive());   // struck, not removed: he can bring it back
        Assert.Equal((a.Id, StruckBy.Tidy), (struck.Id, struck.By));
    }

    [Fact]
    public void Apply_KeepBoth_StrikesNothing()
    {
        var s = Store();
        var a = Mem(s, "بحب القهوة"); var b = Mem(s, "بحب القهوة كتير");
        var (q, opts) = MemoryFix.Build(Dup(a, b), s);
        var book = Book();
        var r = book.AddFix(q, opts!, "m1")!;
        var (got, opt, first) = book.Choose(r.Id, 2);
        Assert.True(first);
        Assert.Equal(("خلّين التنتين", "pick=2"), (opt!.Label, got!.Reason));
        Assert.True(MemoryFix.Apply(opt, s));
        Assert.True(Live(s, a.Id) && Live(s, b.Id));
        Assert.Empty(s.Archive());
    }

    [Fact]
    public void Answer_YesOnFix_Refused()
    {
        var s = Store();
        var a = Mem(s, "واحد"); var b = Mem(s, "اتنين");
        var (q, opts) = MemoryFix.Build(Dup(a, b), s);
        var book = Book();
        var r = book.AddFix(q, opts!, "m1")!;
        foreach (var yes in new[] { true, false })
        {
            var (got, first) = book.Answer(r.Id, yes);
            Assert.False(first);
            Assert.Equal(ApprovalState.Pending, got!.State);
        }
        Assert.True(Live(s, b.Id));
        Assert.True(book.Choose(r.Id, 0).First);   // only a pick answers it
    }

    [Fact]
    public void MemoryFix_NotInAnyToolRegistry()
    {
        Assert.Equal("memory.fix", ApprovalBook.FixTool);
        Assert.DoesNotContain(ToolCatalog.Core, t => t.Name == ApprovalBook.FixTool);
        Assert.DoesNotContain(ToolCatalog.All, t => t.Name == ApprovalBook.FixTool);
        Assert.DoesNotContain(ApprovalBook.FixTool, ToolCatalog.MindLocal);
        var reg = new ToolRegistry(ToolCatalog.All);
        Assert.False(reg.Validate(new ToolCall(ApprovalBook.FixTool, JsonDocument.Parse("""{"options":[]}""").RootElement)).Ok);
    }

    // ---- Task 5 review: all or nothing ----

    /// <summary>A store that hands the real one's answers, but can fail a single strike or show a stale read.</summary>
    private sealed class Spy(IMindStore inner) : IMindStore
    {
        public int Strikes;
        public IReadOnlyList<ProfileItem>? FrozenProfile;
        public IReadOnlyList<MemoryItem>? FrozenMemories;
        public IReadOnlyList<ProfileItem> Profile() => FrozenProfile ?? inner.Profile();
        public IReadOnlyList<MemoryItem> Memories(string? search = null) => FrozenMemories ?? inner.Memories(search);
        public bool Strike(string id, StruckBy by) => ++Strikes == 1 && inner.Strike(id, by);   // the second single strike would fail
        public bool Confirm(string id) => false;
        public bool ApplyFix(IReadOnlyDictionary<string, string> seen, IReadOnlyList<string> strike, IReadOnlyList<string> confirm, StruckBy by) => inner.ApplyFix(seen, strike, confirm, by);
        public ProfileItem? Propose(string text, ProfileCategory category, ItemSource source, Sensitivity sensitive) => inner.Propose(text, category, source, sensitive);
        public bool Edit(string id, string text) => inner.Edit(id, text);
        public bool Reject(string id) => inner.Reject(id);
        public bool Delete(string id) => inner.Delete(id);
        public bool Restore(string id) => inner.Restore(id);
        public int OldSamples() => inner.OldSamples();
        public int OldListens() => inner.OldListens();
        public IReadOnlyList<ArchivedItem> Archive() => inner.Archive();
        public IReadOnlyList<ProfileItem> ForPrompt(string line, int maxTokens) => inner.ForPrompt(line, maxTokens);
        public MemoryItem AddMemory(string text, MemoryKind kind, Sensitivity sensitive = Sensitivity.None, ItemSourceKind? source = null) => inner.AddMemory(text, kind, sensitive, source);
        public bool DeleteMemory(string id) => inner.DeleteMemory(id);
        public StyleCard Style() => inner.Style();
        public int AddSamples(LearnSource source, IEnumerable<string> lines) => inner.AddSamples(source, lines);
        public IReadOnlyList<string> Samples(string topic, int count) => inner.Samples(topic, count);
        public void ForgetAll() => inner.ForgetAll();
        public string Export() => inner.Export();
    }

    [Fact]
    public void Apply_SecondTargetFails_NothingMoves()
    {
        var real = Store();
        var a = Mem(real, "بسكن بالشام"); var b = Mem(real, "بسكن بحلب");
        var (_, opts) = MemoryFix.Build(Contra(a, b), real);
        var spy = new Spy(real);   // its single Strike works once, then fails: a fix made of two single strikes would half-apply
        Assert.True(MemoryFix.Apply(opts![2], spy));   // one store call does it all: the single strikes are never used
        Assert.Equal(0, spy.Strikes);
        Assert.False(Live(real, a.Id) || Live(real, b.Id));
    }

    [Fact]
    public void Apply_RealWriteFails_ThrowsNothingMoves()
    {
        var real = Store();
        var a = Mem(real, "بسكن بالشام"); var b = Mem(real, "بسكن بحلب");
        var (_, opts) = MemoryFix.Build(Contra(a, b), real);
        var tmp = Path.Combine(_dir, "mind", "store.enc.tmp");
        Directory.CreateDirectory(tmp);   // the write cannot make its temp file: the box cannot be written
        Assert.ThrowsAny<IOException>(() => MemoryFix.Apply(opts![2], real));   // a write that failed is not «changed»: the caller sees it
        Directory.Delete(tmp);
        Assert.True(Live(real, a.Id) && Live(real, b.Id));
        Assert.True(MemoryFix.Apply(opts[2], real));   // and once it can write, the same fix still applies, whole
        Assert.False(Live(real, a.Id) || Live(real, b.Id));
    }

    [Fact]
    public void Apply_ChangedBetweenCheckAndWrite_NothingMoves()
    {
        var real = Store();
        var a = Prof(real, "اسمي أحمد"); var b = Prof(real, "اسمي محمد");
        var (_, opts) = MemoryFix.Build(Contra(a.Id, b.Id), real);
        var spy = new Spy(real) { FrozenProfile = real.Profile(), FrozenMemories = real.Memories() };   // a check that still sees the old words
        real.Edit(b.Id, "اسمي مصطفى");   // he changed one after the question was built
        Assert.False(MemoryFix.Apply(opts![2], spy));
        Assert.True(real.Profile().Any(x => x.Id == a.Id) && real.Profile().Any(x => x.Id == b.Id));
    }

    [Fact]
    public void Apply_BecameSensitive_Refused()
    {
        var real = Store();
        var a = Prof(real, "بشتغل بالمطعم");
        var (_, opts) = MemoryFix.Build(Stale(a.Id), real);
        real.Propose("بشتغل بالمطعم", ProfileCategory.Likes, new ItemSource(LearnSource.Chats, _now), Sensitivity.Health);   // he marked it sensitive since: same words, same status
        Assert.False(MemoryFix.Apply(opts![1], real));
        Assert.Contains(real.Profile(), x => x.Id == a.Id);
    }

    [Fact]
    public void Apply_StoreBusy_Throws()
    {
        var real = Store();
        var a = Mem(real, "بسكن بالشام");
        var (_, opts) = MemoryFix.Build(Stale(a), real);
        var busy = new MindStore(new SecretBox(Path.Combine(_dir, "mind"), new TestKeyWrap(), TimeSpan.FromMilliseconds(30)), () => _now, () => new LearnConsent(true, true, true, true), () => 30);
        using var held = new ManualResetEventSlim();
        using var release = new ManualResetEventSlim();
        var holder = new Thread(() =>
        {
            using var m = new Mutex(false, SecretBox.MutexName);
            m.WaitOne();
            held.Set();
            release.Wait();
            m.ReleaseMutex();
        });
        holder.Start();
        held.Wait();
        try { Assert.ThrowsAny<IOException>(() => MemoryFix.Apply(opts![1], busy)); }   // the other writer holds the lock: failed, not changed
        finally { release.Set(); holder.Join(); }
        Assert.True(Live(real, a.Id));
    }

    [Fact]
    public void Build_ProposedItem_NothingToAsk()
    {
        var s = Store();
        var p = s.Propose("بحب الكاكاو", ProfileCategory.Likes, new ItemSource(LearnSource.Chats, _now), Sensitivity.None)!;
        Assert.Equal(ItemStatus.Proposed, p.Status);
        Assert.Equal(("", (IReadOnlyList<FixOption>?)null), MemoryFix.Build(Stale(p.Id), s));   // the tidy never looks at a proposal: neither does the fix
        var c = Prof(s, "بحب الشاي");
        Assert.Equal(("", (IReadOnlyList<FixOption>?)null), MemoryFix.Build(Contra(c.Id, p.Id), s));
    }
}
