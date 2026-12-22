using System.Text.Json;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Bench;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Learn;
using Sahar.Core.Settings;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Mind.Online;
using static Sahar.Core.Tests.Mind.Turn.TurnRunnerTests;

namespace Sahar.Core.Tests.Mind.Memory;

/// <summary>2هـ-2 Task 3: «انسي إنو…» strikes (never deletes), «شو بتعرفي عني عن…؟» says what, since when, from where.</summary>
public sealed class MemoryAboutTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sahar-about-" + Guid.NewGuid().ToString("N"));
    private readonly DateTimeOffset _now = new(2026, 3, 12, 10, 0, 0, TimeSpan.FromHours(3));
    private readonly List<string> _log = [];
    private readonly MindStore _store;

    public MemoryAboutTests() => _store = new(new SecretBox(_dir, new TestKeyWrap()), () => _now, () => new LearnConsent(true, true, true, true), () => 30);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private string Confirmed(string text, LearnSource src = LearnSource.Chats)
    {
        var p = _store.Propose(text, ProfileCategory.Routines, new ItemSource(src, _now), Sensitivity.None)!;
        _store.Confirm(p.Id);
        return p.Id;
    }

    private static ToolCall Call(string tool, string arg, string v) => new(tool, JsonDocument.Parse(JsonSerializer.Serialize(new Dictionary<string, string> { [arg] = v })).RootElement.Clone());

    private CallOutcome Run(string tool, string arg, string v, bool online = false, bool chatLearn = true, bool readFirst = false, bool ownTurn = true,
        MemoryMeaning? meaning = null)
    {
        var runner = new TurnRunner(new FakeLlm(), new FakePrompts(), _store) { Log = _log.Add, Meaning = meaning };
        var reg = MindParts.ToolRegistry([.. ToolCatalog.All.Where(t => t.Name is "memory.forget" or "memory.about" or "page.read")]);
        var io = new FakeIO();
        var caller = runner.Caller(io, "t1", reg, link: false, chatLearn, default, online, ownTurn, chat: true);
        if (readFirst) Assert.True(caller.Start(new ToolCall("page.read", JsonDocument.Parse("{}").RootElement.Clone()))!.Result.Ok);   // the engine's untrusted read
        var o = caller.Start(Call(tool, arg, v))!.Result;
        Assert.Empty(io.Of("call").Where(c => c.Tool != "page.read"));   // never the engine's
        return o;
    }

    private void NothingStruck(CallOutcome o)
    {
        Assert.False(o.Ok);
        Assert.Equal(MemoryLines.OutsideText, o.Summary);
        Assert.Empty(_store.Archive());
        Assert.Empty(_log);
    }

    [Fact]
    public void Forget_OneMatch_StrikesByHim()
    {
        var id = Confirmed("بيحب الشاي الأخضر");
        Confirmed("بيشتغل بالتسويق");
        var o = Run("memory.forget", "text", "الشاي الأخضر");
        Assert.True(o.Ok);
        Assert.Equal(MemoryLines.Forgot, o.Summary);
        var a = Assert.Single(_store.Archive());
        Assert.Equal((id, StruckBy.Him), (a.Id, a.By));
        Assert.DoesNotContain(_store.ForPrompt("الشاي", 1000), i => i.Id == id);
        Assert.Equal(["memory: forget meaning=0", "memory: struck by=him"], _log);
    }

    // 1أ (12): a proposal he never confirmed is not something she knows: «انسي» goes to the confirmed one, by words and by meaning.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Forget_AProposalBesideIt_StrikesTheConfirmedOne(bool byMeaning)
    {
        var id = Confirmed("بيحب الشاي الأخضر كتير");
        _store.Propose("بيحب الشاي الأخضر", ProfileCategory.Likes, new ItemSource(LearnSource.Chats, _now), Sensitivity.None);
        Assert.Equal(2, _store.Profile().Count);
        var o = Run("memory.forget", "text", "بيحب الشاي الأخضر", meaning: byMeaning ? Meaning(out _, new() { ["بيحب الشاي الأخضر"] = Q, ["بيحب الشاي الأخضر كتير"] = [0.8f, 0.6f, 0] }) : null);
        Assert.Equal(MemoryLines.Forgot, o.Summary);
        Assert.Equal(id, Assert.Single(_store.Archive()).Id);
    }

    /// <summary>What he names is only a proposal, and something confirmed looks a little like it: she asks, never strikes the wrong one.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Forget_AProposalThatFitsBetter_AsksWhichOne(bool byMeaning)
    {
        Confirmed("بيحب الشاي");
        _store.Propose("بيحب القهوة", ProfileCategory.Likes, new ItemSource(LearnSource.Chats, _now), Sensitivity.None);
        var o = Run("memory.forget", "text", "بيحب القهوة", meaning: byMeaning ? Meaning(out _, new() { ["بيحب القهوة"] = Q, ["بيحب الشاي"] = [0.6f, 0.8f, 0] }) : null);
        Assert.NotEqual(MemoryLines.Forgot, o.Summary);
        Assert.Empty(_store.Archive());
    }

    [Fact]
    public void Forget_OneMemoryMatch_StrikesIt()
    {
        var m = _store.AddMemory("بيحب الجبل", MemoryKind.Preference);
        Assert.Equal(MemoryLines.Forgot, Run("memory.forget", "text", "الجبل").Summary);
        Assert.Equal(m.Id, Assert.Single(_store.Archive()).Id);
        Assert.Empty(_store.Memories());
    }

    [Fact]
    public void Forget_None_SaysSo()
    {
        Confirmed("بيشتغل بالتسويق");
        var o = Run("memory.forget", "text", "الشاي الأخضر");
        Assert.Equal(MemoryLines.ForgetNone, o.Summary);
        Assert.Empty(_store.Archive());
        Assert.Equal(["memory: forget meaning=0"], _log);
    }

    [Fact]
    public void Forget_Tie_StrikesNothing()
    {
        Confirmed("بيحب الشاي الأخضر");
        _store.AddMemory("بيشرب الشاي الأخضر بالصبح", MemoryKind.Preference);
        var o = Run("memory.forget", "text", "الشاي الأخضر");
        Assert.Equal(MemoryLines.ForgetMany, o.Summary);
        Assert.Empty(_store.Archive());
        Assert.Equal(["memory: forget meaning=0"], _log);
    }

    [Fact]
    public void Forget_OneSharedLinkWord_StrikesNothing()
    {
        Confirmed("ساكن مع أهلو");
        var o = Run("memory.forget", "text", "انسي إني بسهر مع صحابي");   // only «مع» in common: not what he meant
        Assert.Equal(MemoryLines.ForgetNone, o.Summary);
        Assert.Empty(_store.Archive());
        Assert.Equal(["memory: forget meaning=0"], _log);
    }

    [Fact]
    public void Forget_UnderHalfOfTheItem_StrikesNothing()
    {
        Confirmed("بيسهر مع أهلو كل جمعة");
        Assert.Equal(MemoryLines.ForgetNone, Run("memory.forget", "text", "بيسهر مع صحابي").Summary);   // 2 of the item's 5: under half
        Assert.Empty(_store.Archive());
    }

    [Fact]
    public void Forget_FullSentence_StrikesMatch()
    {
        var id = Confirmed("بيحب القهوة");
        Assert.Equal(MemoryLines.Forgot, Run("memory.forget", "text", "انسي إني بحب القهوة").Summary);   // his whole sentence: the words of the ask don't count against it
        Assert.Equal(id, Assert.Single(_store.Archive()).Id);
    }

    [Fact]
    public void Forget_TieBetweenTwo_StrikesNothing()
    {
        Confirmed("بيحب القهوة");
        Confirmed("بيشرب القهوة");
        Assert.Equal(MemoryLines.ForgetMany, Run("memory.forget", "text", "انسي إني بحب القهوة").Summary);   // half of each: not one alone on top
        Assert.Empty(_store.Archive());
        Assert.Equal(["memory: forget meaning=0"], _log);
    }

    [Fact]
    public void Forget_MostWordsShared_StillStrikes()
    {
        var id = Confirmed("بيسهر مع صحابي كل خميس");
        Assert.Equal(MemoryLines.Forgot, Run("memory.forget", "text", "بيسهر مع صحابي بالليل").Summary);   // 3 of 4
        Assert.Equal(id, Assert.Single(_store.Archive()).Id);
    }

    private void Planted() => Confirmed("بيحب القهوة");

    [Fact]
    public void Forget_LearningOff_StillStrikes()
    {
        Planted();
        var o = Run("memory.forget", "text", "القهوة", chatLearn: false);   // he turned chat learning off: he can still forget
        Assert.Equal(MemoryLines.Forgot, o.Summary);
        Assert.Single(_store.Archive());
    }

    private static MindMsg Hello => new()
    {
        T = "hello", Version = "1", Lang = "ar", Address = new MindAddress(Gender.Male, null), Tools = ToolCatalog.All,
        Caps = new MindCaps(true, true, MindVoice.Complementary),
    };

    private static MindMsg Turn(string source, string text) => new() { T = "turn", Id = "t1", Source = source, Text = text, Situation = new Situation("10:12", "fri") };

    [Fact]
    public async Task Forget_DistressQuiet_StillStrikes()
    {
        Planted();
        var llm = new FakeLlm();
        var io = new FakeIO();
        var r = new TurnRunner(llm, new FakePrompts(), _store) { Log = _log.Add };
        await r.RunAsync(Turn("chat", "CUE"), Hello, io, default);   // the distress cue: her quiet day starts (learning pauses)
        llm.Reply(Decision("""[{"tool":"memory.forget","args":{"text":"القهوة"},"why":"x"}]"""));
        await r.RunAsync(Turn("chat", "انسي إني بحب القهوة"), Hello, io, default);
        Assert.Equal(MemoryLines.Forgot, io.Final.Text);
        Assert.Single(_store.Archive());
    }

    [Fact]
    public async Task Forget_ReflectTurn_StrikesNothing_NoLine()
    {
        Planted();
        var llm = new FakeLlm();
        llm.Reply(Decision("""[{"tool":"memory.forget","args":{"text":"القهوة"},"why":"x"}]"""));
        var io = new FakeIO();
        await new TurnRunner(llm, new FakePrompts(), _store) { Log = _log.Add }.RunAsync(Turn("reflect", "فكّري"), Hello, io, default);
        Assert.Empty(_store.Archive());
        Assert.Empty(_log);
        Assert.DoesNotContain(MemoryLines.OutsideText, io.Of("say").Select(m => m.Text ?? ""));
        Assert.DoesNotContain(MemoryLines.Forgot, io.Of("say").Select(m => m.Text ?? ""));
    }

    [Fact]
    public async Task Forget_LibraryTurn_StrikesNothing()
    {
        Planted();
        var learn = Path.Combine(_dir, "learn");
        var lib = Library.Open(learn, new TestKeyWrap());
        var src = Source.New(SourceKind.Text, "دفتر القهوة", "x", false, _now);
        lib.Add(src);
        lib.SetPieces(src.Id, [new Piece("القهوة العربية بتنغلى خمس دقايق على نار هادية", "صفحة 3")]);
        lib.SetNote(src.Id, 0, "ملاحظة", null);
        var skills = SkillStore.Open(learn, new TestKeyWrap(), () => _now, null);
        var skill = Skill.Start("دفتر القهوة", "", SkillOrigin.Source, [], [], false) with { Stage = SkillStage.Understood, QuizScore = 5 };
        skills.Save(skill);
        lib.Update(src.Id, x => x with { State = SourceState.Ready, Skill = skill.Slug });
        var ctx = await LibraryContext.ForAsync("كيف بعمل قهوة عربية؟", lib, skills, new NoModel(), default);
        Assert.True(ctx.Any);
        var llm = new FakeLlm();
        llm.Reply(Decision("""[{"tool":"memory.forget","args":{"text":"القهوة"},"why":"x"}]"""));
        var io = new FakeIO();
        await new TurnRunner(llm, new FakePrompts(), _store) { Library = ctx, Log = _log.Add }.RunAsync(Turn("chat", "كيف بعمل قهوة عربية؟"), Hello, io, default);
        Assert.Empty(_store.Archive());
        Assert.Empty(_log);
        Assert.Equal(MemoryLines.OutsideText, io.Final.Text);
    }

    [Fact]
    public void Forget_OnlineOwnTurn_Term()
    {
        // MindHost's online path calls this with (true, turn.Link, turn.Outside, lib.Any)
        Assert.True(TurnRunner.OwnTurn(true, false, false, false));
        Assert.False(TurnRunner.OwnTurn(true, true, false, false));
        Assert.False(TurnRunner.OwnTurn(true, false, true, false));
        Assert.False(TurnRunner.OwnTurn(true, false, false, true));
        Assert.False(TurnRunner.OwnTurn(false, false, false, false));
        Planted();
        NothingStruck(Run("memory.forget", "text", "القهوة", online: true, ownTurn: false));   // online library turn
    }

    [Theory]
    [InlineData(true, false)]   // online library turn
    [InlineData(false, true)]   // online outside turn
    public void OnlineTurn_LibraryOrOutside_NeverFeedsMemory(bool library, bool outside)
    {
        // exactly the two expressions MindHost passes to the online Caller
        bool learn = TurnRunner.LearnTurn(true, false, outside, library), own = TurnRunner.OwnTurn(true, false, outside, library);
        Assert.False(learn);
        Planted();
        var reg = MindParts.ToolRegistry([.. ToolCatalog.Core.Where(t => t.Name is "memory.forget" or "memory.remember")]);
        var caller = new TurnRunner(new FakeLlm(), new FakePrompts(), _store) { Log = _log.Add }.Caller(new FakeIO(), "t1", reg, false, learn, default, true, own, true);
        var forget = caller.Start(Call("memory.forget", "text", "القهوة"))!.Result;
        var remember = caller.Start(new ToolCall("memory.remember", JsonDocument.Parse("""{"text":"بيحب الشاي","kind":"preference"}""").RootElement.Clone()))!.Result;
        Assert.False(forget.Ok);
        Assert.False(remember.Ok);
        Assert.Empty(_store.Archive());
        Assert.Empty(_log);
        Assert.DoesNotContain(_store.Profile(), i => i.Text.Contains("الشاي", StringComparison.Ordinal));
    }

    private sealed class NoModel : IEmbedder
    {
        public Task<EmbedResult> EmbedAsync(IReadOnlyList<string> texts, bool query, CancellationToken ct) => Task.FromResult(new EmbedResult("missing", []));
    }

    [Fact]
    public void Forget_AfterUntrustedRead_StrikesNothing() { Planted(); NothingStruck(Run("memory.forget", "text", "القهوة", readFirst: true)); }

    [Fact]
    public void Forget_MatchesProposedToo()
    {
        var p = _store.Propose("بيحب الكاكاو", ProfileCategory.Likes, new ItemSource(LearnSource.Chats, _now), Sensitivity.None)!;
        Assert.Equal(MemoryLines.Forgot, Run("memory.forget", "text", "الكاكاو").Summary);
        Assert.Equal(p.Id, Assert.Single(_store.Archive()).Id);
    }

    [Fact]
    public void About_UnrelatedTopic_SaysNone()
    {
        Confirmed("بيشتغل بالتسويق");
        Assert.Equal(MemoryLines.AboutNone, Run("memory.about", "topic", "السفر").Summary);
    }

    [Fact]
    public void Texts_AllPassDialect()
    {
        var f = Call("memory.forget", "text", "الشاي"); var a = Call("memory.about", "topic", "الشغل");
        foreach (var t in new[] { ToolTemplates.Done(f), ToolTemplates.Done(a), ToolTemplates.Question(f), ToolTemplates.Question(a), MemoryLines.OutsideText })
            Assert.True(DialectScore.Pass(t), t);
        Assert.Equal("هالحكي إجا من برّا، مش منك. إذا بدك انساها، قلّي ياها إنت.", MemoryLines.OutsideText);   // «من برّا»: a page, the screen, the clipboard or a library
    }

    [Fact]
    public void About_HasDateAndSource()
    {
        Confirmed("بيشتغل بالتسويق");
        _store.AddMemory("بيحب الجبل", MemoryKind.Preference, source: ItemSourceKind.ByHand);
        _store.AddMemory("عنده قطة", MemoryKind.Fact);
        var o = Run("memory.about", "topic", "التسويق والجبل والقطة");
        Assert.True(o.Ok);
        Assert.Contains("بيشتغل بالتسويق (انحفظت 12/3، من محادثة)", o.Summary);
        Assert.Contains("بيحب الجبل (انحفظت 12/3، من إيدك)", o.Summary);
        Assert.Contains("عنده قطة (انحفظت 12/3، من ما معروف)", o.Summary);
        Assert.EndsWith(MemoryLines.AboutTail, o.Summary);
    }

    [Fact]
    public void About_Online_HidesSensitive()
    {
        _store.AddMemory("بيحب الجبل", MemoryKind.Preference);
        _store.AddMemory("عنده سكري", MemoryKind.Fact, Sensitivity.Health);
        var text = MemoryAbout.Answer(_store, "الجبل والسكري", online: true);
        Assert.Contains("الجبل", text);
        Assert.DoesNotContain("سكري", text);
        Assert.DoesNotContain("سكري", Run("memory.about", "topic", "الجبل والسكري", online: true).Summary);
    }

    [Fact]
    public void About_Local_ShowsSensitive()
    {
        _store.AddMemory("عنده سكري", MemoryKind.Fact, Sensitivity.Health);
        Assert.Contains("سكري", MemoryAbout.Answer(_store, "السكري", online: false));
    }

    [Fact]
    public void About_None_SaysSo()
    {
        Assert.Equal(MemoryLines.AboutNone, Run("memory.about", "topic", "الشغل").Summary);
        Confirmed("بيحب القهوة");
        _store.Strike(_store.Profile()[0].Id, StruckBy.Him);
        Assert.Equal(MemoryLines.AboutNone, MemoryAbout.Answer(_store, "القهوة", false));
    }

    [Fact]
    public void About_AtMostEight()
    {
        for (int i = 0; i < 12; i++) _store.AddMemory("شغلة رقم " + "abcdefghijkl"[i], MemoryKind.Fact);
        Assert.Equal(8 + 1, MemoryAbout.Answer(_store, "شغلة", false).Split('\n').Length);
    }

    [Fact]
    public void Lines_AllPassDialect()
    {
        string[] lines =
        [
            MemoryLines.Dup("بيحب القهوة", "بيحب القهوة."), MemoryLines.Contra("بيحب القهوة", "بطّل القهوة"), MemoryLines.Stale("ساكن بحلب"),
            MemoryLines.SensitiveDup, MemoryLines.SensitiveContra, MemoryLines.SensitiveStale, MemoryLines.Forgot, MemoryLines.ForgetNone,
            MemoryLines.ForgetMany, MemoryLines.AboutNone, MemoryLines.AboutTail, MemoryLines.ExamStarted, MemoryLines.ExamDone(7),
            MemoryLines.WeekNone, MemoryLines.WeekAsked(3),
        ];
        foreach (var l in lines) Assert.True(DialectScore.Pass(l), l);
        Assert.Equal(61, MemoryLines.Stale(new string('أ', 100)).Count(c => c == 'أ') + 1);   // cut to 60
    }

    [Fact]
    public void Catalog_MemoryTools_AsSpec()
    {
        var f = ToolCatalog.Core.Single(t => t.Name == "memory.forget");
        Assert.Equal(("انسي شغلة عنو (بتنشطب وبتروح عالأرشيف)", ActionClass.A, false), (f.DescriptionAr, f.Class, f.ReadOnly));
        Assert.Equal("text", Assert.Single(f.Args).Name);
        var a = ToolCatalog.Core.Single(t => t.Name == "memory.about");
        Assert.Equal(("شو بتعرف عنو بموضوع، مع إيمت ومن وين", ActionClass.Read, true), (a.DescriptionAr, a.Class, a.ReadOnly));
        Assert.Equal("topic", Assert.Single(a.Args).Name);
        Assert.Contains("memory.forget", ToolCatalog.MindLocal);
        Assert.Contains("memory.about", ToolCatalog.MindLocal);
    }

    // ---- by meaning (her search model; words when it is not there) ----

    private static readonly float[] Q = [1, 0, 0];

    private static MemoryMeaning Meaning(out MemoryMeaningTests.Vectors f, Dictionary<string, float[]> map, string code = "ok") =>
        new(f = new MemoryMeaningTests.Vectors(map, code));

    [Fact]
    public void About_ByMeaning_NoSharedWord()
    {
        Confirmed("بيشتغل بالتسويق");
        var o = Run("memory.about", "topic", "الشغل", meaning: Meaning(out _, new() { ["الشغل"] = Q, ["بيشتغل بالتسويق"] = [0.8f, 0.6f, 0] }));
        Assert.True(o.Ok);
        Assert.Contains("بيشتغل بالتسويق", o.Summary);
        Assert.Contains("12/3", o.Summary);
        Assert.EndsWith(MemoryLines.AboutTail, o.Summary);
        Assert.Equal(["memory: about meaning=1 n=1"], _log);
    }

    [Theory]
    [InlineData("missing")]
    [InlineData("failed")]
    public void About_NoModel_FallsBackToWords(string code)
    {
        Confirmed("بيشتغل بالتسويق");
        var m = Meaning(out _, [], code);
        Assert.Contains("بيشتغل بالتسويق", Run("memory.about", "topic", "التسويق", meaning: m).Summary);
        Assert.Equal(MemoryLines.AboutNone, Run("memory.about", "topic", "الشغل", meaning: m).Summary);
        Assert.Equal(["memory: about meaning=0 n=1", "memory: about meaning=0 n=0"], _log);
    }

    [Fact]
    public void About_StruckItem_NotShownByMeaning()
    {
        var id = Confirmed("بيشتغل بالتسويق");
        Assert.True(_store.Strike(id, StruckBy.Him));
        var o = Run("memory.about", "topic", "الشغل", meaning: Meaning(out var f, new() { ["الشغل"] = Q, ["بيشتغل بالتسويق"] = Q }));
        Assert.Equal(MemoryLines.AboutNone, o.Summary);
        Assert.DoesNotContain("بيشتغل بالتسويق", f.Items);
    }

    [Fact]
    public void About_Online_OnlyWhatMayLeave()
    {
        Confirmed("بيشتغل بالتسويق");
        _store.AddMemory("عنده سكري", MemoryKind.Fact, Sensitivity.Health);
        var o = Run("memory.about", "topic", "صحتي", online: true,
            meaning: Meaning(out var f, new() { ["صحتي"] = Q, ["بيشتغل بالتسويق"] = Q, ["عنده سكري"] = Q }));
        Assert.Contains("بيشتغل بالتسويق", o.Summary);
        Assert.DoesNotContain("سكري", o.Summary);
        Assert.DoesNotContain("عنده سكري", f.Items);
    }

    [Fact]
    public void Forget_ByMeaning_ClearTop_Strikes()
    {
        var work = Confirmed("بيشتغل بالتسويق");
        Confirmed("بيحب القهوة");
        var o = Run("memory.forget", "text", "شغلي",
            meaning: Meaning(out _, new() { ["شغلي"] = Q, ["بيشتغل بالتسويق"] = [0.8f, 0.6f, 0], ["بيحب القهوة"] = [0, 1, 0] }));
        Assert.Equal(MemoryLines.Forgot, o.Summary);
        var a = Assert.Single(_store.Archive());
        Assert.Equal((work, StruckBy.Him), (a.Id, a.By));
        Assert.Equal(["memory: forget meaning=1", "memory: struck by=him"], _log);
    }

    [Fact]
    public void Forget_ByMeaning_TooClose_StrikesNothing()
    {
        Confirmed("بيشتغل بالتسويق");
        Confirmed("بيدرس إدارة أعمال");
        var o = Run("memory.forget", "text", "شغلي", meaning: Meaning(out _, new()
        {
            ["شغلي"] = Q, ["بيشتغل بالتسويق"] = MemoryMeaningTests.V(0.80, 0.6), ["بيدرس إدارة أعمال"] = MemoryMeaningTests.V(0.78, -0.6),
        }));
        Assert.Equal(MemoryLines.ForgetMany, o.Summary);
        Assert.Empty(_store.Archive());
    }

    [Fact]
    public void Forget_ByMeaning_NothingNear_SaysNone()
    {
        Confirmed("بيحب القهوة");
        var o = Run("memory.forget", "text", "شغلي", meaning: Meaning(out _, new() { ["شغلي"] = Q, ["بيحب القهوة"] = MemoryMeaningTests.V(0.3, 0.9) }));
        Assert.Equal(MemoryLines.ForgetNone, o.Summary);
        Assert.Empty(_store.Archive());
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    public void Forget_Tainted_EmbedsNothing(bool readFirst, bool ownTurn)
    {
        Confirmed("بيحب القهوة");
        var o = Run("memory.forget", "text", "القهوة", readFirst: readFirst, ownTurn: ownTurn,
            meaning: Meaning(out var f, new() { ["القهوة"] = Q, ["بيحب القهوة"] = Q }));
        NothingStruck(o);
        Assert.Equal(0, f.Total);
    }

    [Fact]
    public void Forget_Missing_SameAsToday()
    {
        var id = Confirmed("بيحب الشاي الأخضر");
        _store.AddMemory("بيشرب الشاي الأخضر بالصبح", MemoryKind.Preference);
        var m = Meaning(out _, [], "missing");
        Assert.Equal(MemoryLines.ForgetMany, Run("memory.forget", "text", "الشاي الأخضر", meaning: m).Summary);
        Assert.Empty(_store.Archive());
        Assert.Equal(MemoryLines.Forgot, Run("memory.forget", "text", "الشاي الأخضر بالصبح", meaning: m).Summary);
        Assert.NotEqual(id, Assert.Single(_store.Archive()).Id);
    }

    [Fact]
    public void MemoryLog_NeverCarriesText()
    {
        Confirmed("بيشتغل بالتسويق");
        Confirmed("بيحب القهوة");
        var m = Meaning(out _, new() { ["الشغل"] = Q, ["شغلي"] = Q, ["بيشتغل بالتسويق"] = [0.8f, 0.6f, 0], ["بيحب القهوة"] = [0, 1, 0] });
        Run("memory.about", "topic", "الشغل", meaning: m);
        Run("memory.about", "topic", "القهوة", meaning: Meaning(out _, [], "missing"));
        Run("memory.forget", "text", "شغلي", meaning: m);
        Assert.NotEmpty(_log);
        Assert.All(_log, l => Assert.Matches("^memory: [a-z]+( [a-z]+=[0-9a-z]+)*$", l));
        Assert.All(_log, l => Assert.DoesNotMatch("شغل|قهوة|تسويق", l));
    }

    [Fact]
    public void Forget_ByMeaning_RunnerUpJustUnderMin_StrikesNothing()   // final review I1: 0.47 vs 0.44 is not «one clearer than the rest»
    {
        Confirmed("بيشتغل بالتسويق");
        Confirmed("بيدرس إدارة أعمال");
        var o = Run("memory.forget", "text", "شغلي", meaning: Meaning(out _, new()
        {
            ["شغلي"] = Q, ["بيشتغل بالتسويق"] = MemoryMeaningTests.V(0.47, 0.8), ["بيدرس إدارة أعمال"] = MemoryMeaningTests.V(0.44, -0.8),
        }));
        Assert.Equal(MemoryLines.ForgetMany, o.Summary);
        Assert.Empty(_store.Archive());
    }
}
