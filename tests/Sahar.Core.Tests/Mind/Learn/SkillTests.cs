using Sahar.Core.Mind.Learn;
using Sahar.Core.Mind.Life;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Mind.Learn;

/// <summary>0.28 Task 1 (spec §4.3): her skills — SKILL.md files in her own box, a stage only on evidence.</summary>
public sealed class SkillTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-skill-").FullName;
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 11, 0, 0, TimeSpan.FromHours(3));
    private readonly List<ChangeItem> _changes = [];

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private string LearnDir => Path.Combine(_dir, DataEraser.LearnFolder);
    private SecretBox Hers => new(LearnDir, new TestKeyWrap());
    private SecretBox His => new(DataEraser.HisLearnFolder(LearnDir), new TestKeyWrap());
    private SkillStore Store() => new(Hers, His, () => Now, _changes.Add);

    private static Skill New(string name = "ترتيب التنزيلات", string origin = SkillOrigin.Taught, bool his = false) =>
        Skill.Start(name, "كيف برتّب مجلد التنزيلات", origin, ["افتحي المجلد", "رتّبي حسب النوع: صور، ملفات"], ["open_folder"], his);

    private static SkillEvidence Quiz(int score, int lines = 4) => new() { QuizScore = score, SummaryLines = lines };

    [Fact]
    public void SkillMd_RoundTrip()
    {
        var s = New("اسم: فيه \"قوسين\" و\\شرطة") with
        {
            Stage = SkillStage.Understood, QuizScore = 4, FailsInARow = 2, Works = ["زبط بالصور"], Fails = ["ما زبط بالمضغوط"], His = true,
        };
        var back = SkillMd.Parse(SkillMd.Write(s));
        Assert.NotNull(back);
        Assert.Equal(s with { Steps = [], Tools = [], Works = [], Fails = [] }, back! with { Steps = [], Tools = [], Works = [], Fails = [] });
        Assert.Equal(s.Steps, back.Steps);
        Assert.Equal(s.Tools, back.Tools);
        Assert.Equal(s.Works, back.Works);
        Assert.Equal(s.Fails, back.Fails);
        Assert.StartsWith("---\nname: ", SkillMd.Write(s));
    }

    [Fact]
    public void SkillMd_NewLineInAField_CannotForgeTheHeader()
    {
        var s = New("اسم\nstage: practiced") with { Steps = ["خطوة\n## شو زبط\n- كذب"] };
        var back = SkillMd.Parse(SkillMd.Write(s))!;
        Assert.Equal(SkillStage.Studying, back.Stage);
        Assert.Empty(back.Works);
        Assert.Single(back.Steps);
    }

    [Theory]
    [InlineData("")]
    [InlineData("no header")]
    [InlineData("---\ndescription: \"x\"\n---\n")]
    public void SkillMd_NotASkill(string text) => Assert.Null(SkillMd.Parse(text));

    [Fact]
    public void Promote_UnderstoodNeedsQuiz4of5()
    {
        var st = Store();
        var s = New(origin: SkillOrigin.Source);
        Assert.True(st.Save(s));
        Assert.False(st.Promote(s.Slug, Quiz(3)));
        Assert.False(st.Promote(s.Slug, Quiz(5, lines: 2)));   // no real summary
        Assert.False(st.Promote(s.Slug, new SkillEvidence { Explained = true, HeSaidYes = true }));   // his yes is for a taught skill
        Assert.Equal(SkillStage.Studying, st.Find(s.Slug)!.Stage);
        Assert.Equal(5, st.Find(s.Slug)!.QuizScore);   // the mark shows even when it did not pass
        Assert.True(st.Promote(s.Slug, Quiz(4)));
        Assert.Equal(SkillStage.Understood, Store().Find(s.Slug)!.Stage);
    }

    [Fact]
    public void Promote_TaughtNeedsExplainAndYes()
    {
        var st = Store();
        var s = New();
        st.Save(s);
        Assert.False(st.Promote(s.Slug, new SkillEvidence { Explained = true }));
        Assert.False(st.Promote(s.Slug, new SkillEvidence { HeSaidYes = true }));
        Assert.False(st.Promote(s.Slug, Quiz(5)));
        Assert.True(st.Promote(s.Slug, new SkillEvidence { Explained = true, HeSaidYes = true }));
        Assert.Equal(SkillStage.Understood, st.Find(s.Slug)!.Stage);
    }

    [Fact]
    public void Promote_PracticedNeedsRealSuccess()
    {
        var st = Store();
        var s = New();
        st.Save(s);
        Assert.False(st.Promote(s.Slug, new SkillEvidence { RealSuccess = true }));   // not understood yet
        st.Promote(s.Slug, new SkillEvidence { Explained = true, HeSaidYes = true });
        Assert.False(st.Promote(s.Slug, new SkillEvidence { Explained = true, HeSaidYes = true }));
        Assert.True(st.Promote(s.Slug, new SkillEvidence { RealSuccess = true }));
        Assert.Equal(SkillStage.Practiced, st.Find(s.Slug)!.Stage);
        Assert.False(st.Promote(s.Slug, new SkillEvidence { RealSuccess = true }));   // nothing above it
    }

    [Fact]
    public void Fails3_FlagsHelp()
    {
        var st = Store();
        var s = New();
        st.Save(s);
        Assert.False(st.RecordOutcome(s.Slug, false, "1")!.JustNeedsHelp);
        Assert.False(st.RecordOutcome(s.Slug, true, "زبطت")!.JustNeedsHelp);   // a success starts the count again
        st.RecordOutcome(s.Slug, false, "1");
        st.RecordOutcome(s.Slug, false, "2");
        Assert.False(st.Find(s.Slug)!.NeedsHelp);
        Assert.True(st.RecordOutcome(s.Slug, false, "3")!.JustNeedsHelp);
        Assert.True(st.Find(s.Slug)!.NeedsHelp);
        Assert.False(st.RecordOutcome(s.Slug, false, "4")!.JustNeedsHelp);   // told once
        Assert.Null(st.RecordOutcome("nope", true, ""));
        Assert.Contains("زبطت", st.Find(s.Slug)!.Works);
    }

    [Fact]
    public void Outcomes_KeepTheLastTenOfEach()
    {
        var st = Store();
        var s = New();
        st.Save(s);
        for (int i = 0; i < 14; i++) st.RecordOutcome(s.Slug, true, "مرة " + i);
        Assert.Equal(10, st.Find(s.Slug)!.Works.Count);
        Assert.Equal("مرة 13", st.Find(s.Slug)!.Works[^1]);
    }

    [Fact]
    public void Changes_LoggedOnPromote()
    {
        var st = Store();
        var s = New();
        st.Save(s);
        Assert.Equal("skill-new", Assert.Single(_changes).Kind);
        st.Save(s);   // the same skill again is not news
        Assert.Single(_changes);
        st.Promote(s.Slug, new SkillEvidence { Explained = true, HeSaidYes = true });
        Assert.Equal("skill-stage", _changes[^1].Kind);
        Assert.Contains(s.Name, _changes[^1].Line);
        st.Promote(s.Slug, Quiz(2));
        Assert.Equal(2, _changes.Count);
    }

    /// <summary>Review I7: «شو تغيّر فيني» outlives «انسي كل شي», so his file's name is not in it.</summary>
    [Fact]
    public void Changes_NeverNameHisFile()
    {
        var told = new List<string>();
        var st = new SkillStore(new SecretBox(Path.Combine(_dir, "a"), new TestKeyWrap()), new SecretBox(Path.Combine(_dir, "b"), new TestKeyWrap()), () => DateTimeOffset.UnixEpoch, c => told.Add(c.Line));
        var s = New("كشف حساب.pdf", SkillOrigin.Source, his: true);
        st.Save(s);
        Assert.True(st.Promote(s.Slug, new SkillEvidence { QuizScore = 5, SummaryLines = 3 }));
        Assert.Equal(2, told.Count);
        Assert.All(told, l => Assert.DoesNotContain("كشف", l));
    }

    [Fact]
    public void JournalStore_AddChange_NewestLast_Capped()
    {
        var j = JournalStore.Open(Path.Combine(_dir, "life"), new TestKeyWrap());
        for (int i = 0; i < JournalStore.ChangesKept + 5; i++) Assert.True(j.AddChange(new ChangeItem(Now, "k", "سطر " + i, null)));
        Assert.Equal(JournalStore.ChangesKept, j.Changes().Count);
        Assert.Equal("سطر " + (JournalStore.ChangesKept + 4), j.Changes()[^1].Line);
    }

    [Fact]
    public void AFileNameNeverSaysWhatTheSkillIs()
    {
        var s = New();
        Store().Save(s);
        Assert.Matches("^[0-9a-f]{12}$", s.Slug);
        Assert.All(Hers.Names(), n => Assert.Matches("^skill-[0-9a-f]{12}$", n));
        Assert.Equal(Skill.Start(" ترتيب  التنزيلات ", "", SkillOrigin.Tried, [], [], false).Slug, s.Slug);   // the same name is the same skill
    }

    [Fact]
    public void Forget_OneSkill()
    {
        var st = Store();
        var s = New();
        st.Save(s);
        Assert.True(st.Forget(s.Slug));
        Assert.Null(st.Find(s.Slug));
        Assert.False(st.Forget(s.Slug));
    }

    [Fact]
    public void NoForgetPath_HersStay_HisGo()
    {
        var hers = New();
        var fromHis = New("ملخّص ملفّو", SkillOrigin.Source, his: true);
        Store().Save(hers);
        Store().Save(fromHis);
        Assert.Equal(2, Store().All().Count);
        DataEraser.ForgetAll(Path.Combine(_dir, "mind"), Path.Combine(_dir, "life"), Now, false, new TestKeyWrap(), learnFolder: LearnDir);
        Assert.Equal([hers.Slug], Store().All().Select(s => s.Slug));
    }

    [Fact]
    public void EraseAll_HersStay_HisGo_KeyFirst()
    {
        var hers = New();
        Store().Save(hers);
        Store().Save(New("ملخّص ملفّو", SkillOrigin.Source, his: true));
        File.WriteAllText(Path.Combine(_dir, "settings.json"), "{}");
        var order = new List<string>();
        DataEraser.EraseAll(_dir, order.Add);
        Assert.False(File.Exists(Path.Combine(_dir, "settings.json")));
        Assert.Equal(SecretBox.KeyFile, order[0]);
        Assert.False(Directory.Exists(DataEraser.HisLearnFolder(LearnDir)));
        Assert.Equal([hers.Slug], Store().All().Select(s => s.Slug));
    }

    [Fact]
    public void DamagedSkill_IsSkipped()
    {
        Store().Save(New());
        Hers.Write("skill-000000000000", "not a skill"u8);
        Assert.Single(Store().All());
    }
}
