using Sahar.Core.Mind.Learn;
using Sahar.Core.Mind.Learn.Readers;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Protocol;

namespace Sahar.Core.Tests.Mind.Learn;

/// <summary>0.28 final review: what the whole-branch review found in the study.</summary>
public sealed partial class StudyTests
{
    /// <summary>The search model arrives in the middle of a source.</summary>
    private sealed class LateVec(int after) : IEmbedder
    {
        private readonly Vec _vec = new();
        private int _calls;
        public Task<EmbedResult> EmbedAsync(IReadOnlyList<string> texts, bool query, CancellationToken ct) =>
            ++_calls <= after ? Task.FromResult(new EmbedResult("missing", [])) : _vec.EmbedAsync(texts, query, ct);
    }

    [Fact]
    public async Task Study_SearchModelComesMidway_AllIsIndexedBeforeTheQuiz()
    {
        var lib = Lib();
        var s = Queue(lib);
        int unindexed = -1;
        var brain = new Brain((k, n) =>
        {
            if (k == "question" && n == 1) unindexed = Lib().Unindexed(s.Id).Count;
            return Good(k, n);
        });
        Assert.Equal("ok", (await Runner(brain, new LateVec(3)).RunAsync(s.Id, default)).Code);
        Assert.Equal(0, unindexed);
    }

    /// <summary>Writes of <paramref name="end"/> fail, as on a full disk.</summary>
    private sealed class FullBox(ISecretBox inner, string end) : ISecretBox
    {
        public byte[]? Read(string name) => inner.Read(name);
        public void Write(string name, ReadOnlySpan<byte> data) { if (name.EndsWith(end, StringComparison.Ordinal)) throw new IOException("full"); inner.Write(name, data); }
        public void Delete(string name) => inner.Delete(name);
        public IReadOnlyList<string> Names() => inner.Names();
    }

    [Theory]
    [InlineData("-notes")]
    [InlineData("-pieces")]
    public async Task Study_FullDisk_IsBusy_NotGone(string end)
    {
        var dir = Path.Combine(_dir, "learn");
        var lib = new Library(new FullBox(new SecretBox(dir, new TestKeyWrap()), end), new SecretBox(Path.Combine(dir, "his"), new TestKeyWrap()));
        var s = Queue(lib);
        var brain = new Brain(Good);
        Assert.Equal("busy", (await Runner(brain, new Vec(), lib: lib).RunAsync(s.Id, default)).Code);
        Assert.NotNull(lib.Find(s.Id));
        Assert.True(brain.Asked.Count <= 1);
    }

    /// <summary>Two pages with one title, and a page titled like a skill he taught: three skills, none written over.</summary>
    [Fact]
    public async Task Study_SameTitle_IsAnotherSkill()
    {
        var taught = Skill.Start("عنوان الصفحة", "هيك علّمني", SkillOrigin.Taught, ["خطوة"], [], his: false);
        Skills().Save(taught);
        var lib = Lib();
        var a = Source.New(SourceKind.Web, "a.com", "https://a.com/", false, Now);
        var b = Source.New(SourceKind.Web, "b.com", "https://b.com/", false, Now);
        lib.Add(a);
        lib.Add(b);
        await Runner(new Brain(Good), new Vec()).RunAsync(a.Id, default);
        await Runner(new Brain(Good), new Vec()).RunAsync(b.Id, default);
        Assert.Equal("هيك علّمني", Skills().Find(taught.Slug)!.Description);
        Assert.Equal(3, Skills().All().Count);
        Assert.NotEqual(Lib().Find(a.Id)!.Skill, Lib().Find(b.Id)!.Skill);
        // the same page again, after he deleted it: the skill it left is the one it goes on with
        var slug = Lib().Find(a.Id)!.Skill;
        Lib().Delete(a.Id);
        var again = Source.New(SourceKind.Web, "a.com", "https://a.com/", false, Now);
        lib.Add(again);
        await Runner(new Brain(Good), new Vec()).RunAsync(again.Id, default);
        Assert.Equal(slug, Lib().Find(again.Id)!.Skill);
    }

    /// <summary>A failed test asked again: no reading, no notes, only the test.</summary>
    [Fact]
    public async Task Study_TestAgain_OnlyTheTest()
    {
        var lib = Lib();
        var s = Queue(lib);
        await Runner(new Brain((k, n) => k == "grade" ? "{\"right\":false}" : Good(k, n)), new Vec()).RunAsync(s.Id, default);
        Assert.Equal(Library.Given, Lib().Retry(s.Id));
        var brain = new Brain(Good);
        Assert.Equal(5, (await Runner(brain, new Vec()).RunAsync(s.Id, default)).Quiz);
        Assert.Equal(1, _reads);
        Assert.False(brain.Kinds.ContainsKey("note"));
        Assert.Equal(SkillStage.Understood, Skills().Find(Lib().Find(s.Id)!.Skill!)!.Stage);
    }

    /// <summary>Review M4: her line about his unfinished file names it, so the turn stays on her local brain.</summary>
    [Fact]
    public async Task Turn_NoteAboutHisFile_IsHis()
    {
        var lib = Lib();
        lib.Add(Source.New(SourceKind.Pdf, "كشف القهوة.pdf", "c:\\x.pdf", true, Now));
        var c = await LibraryContext.ForAsync("شو صار بكشف القهوة", Lib(), Skills(), new Vec(), default);
        Assert.NotNull(c.Note);
        Assert.True(c.His);
    }

    [Fact]
    public void HeardParts_BecomeTimedPieces()
    {
        var p = HeardParts.Pieces([0, 20, 40, 61, 80], ["مرحبا", null, " كيفك ", "", "تمام"]);
        Assert.Equal(2, p.Count);
        Assert.Equal(("مرحبا\nكيفك", VttText.Clock(0)), (p[0].Text, p[0].Place));
        Assert.Equal(("تمام", VttText.Clock(80)), (p[1].Text, p[1].Place));
    }

    [Fact]
    public async Task Helper_GivesUpWaiting_WhenTheNetIsGone()
    {
        await HelperFile.Patience(TimeSpan.FromMilliseconds(1), default);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => HelperFile.Patience(TimeSpan.FromSeconds(60), default));
    }

    [Fact]
    public void Lines_PromiseOnlyWhatSheDoes()
    {
        Assert.DoesNotContain("بجرّب بعدين", LearnText.Failed("x", ReadCode.NoHelper));
        Assert.Contains("35 دقيقة", LearnText.Listening("x", 35));
    }
}
