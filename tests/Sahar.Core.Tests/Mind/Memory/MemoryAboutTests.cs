using System.Text.Json;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Bench;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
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

    private CallOutcome Run(string tool, string arg, string v, bool online = false, bool chatLearn = true, bool readFirst = false)
    {
        var runner = new TurnRunner(new FakeLlm(), new FakePrompts(), _store) { Log = _log.Add };
        var reg = MindParts.ToolRegistry([.. ToolCatalog.All.Where(t => t.Name is "memory.forget" or "memory.about" or "page.read")]);
        var io = new FakeIO();
        var caller = runner.Caller(io, "t1", reg, link: false, chatLearn, default, online);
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
        Assert.Equal(["memory: struck by=him"], _log);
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
        Assert.Empty(_log);
    }

    [Fact]
    public void Forget_Tie_StrikesNothing()
    {
        Confirmed("بيحب الشاي الأخضر");
        _store.AddMemory("بيشرب الشاي الأخضر بالصبح", MemoryKind.Preference);
        var o = Run("memory.forget", "text", "الشاي الأخضر");
        Assert.Equal(MemoryLines.ForgetMany, o.Summary);
        Assert.Empty(_store.Archive());
        Assert.Empty(_log);
    }

    private void Planted() => Confirmed("بيحب القهوة");

    [Fact]
    public void Forget_LibraryTurn_StrikesNothing() { Planted(); NothingStruck(Run("memory.forget", "text", "القهوة", chatLearn: false)); }

    [Fact]
    public void Forget_OutsideTextTurn_StrikesNothing() { Planted(); NothingStruck(Run("memory.forget", "text", "القهوة", chatLearn: false, online: true)); }

    [Fact]
    public void Forget_ReflectionTurn_StrikesNothing() { Planted(); NothingStruck(Run("memory.forget", "text", "القهوة", chatLearn: false)); }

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
        Assert.Equal("هالطلب إجا من نص برّا، إذا بدك انساها هلق قلّي ياها إنت بكلامك.", MemoryLines.OutsideText);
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
        var text = MemoryAbout.Answer(_store, "الجبل والسكري", online: true, () => _now);
        Assert.Contains("الجبل", text);
        Assert.DoesNotContain("سكري", text);
        Assert.DoesNotContain("سكري", Run("memory.about", "topic", "الجبل والسكري", online: true).Summary);
    }

    [Fact]
    public void About_Local_ShowsSensitive()
    {
        _store.AddMemory("عنده سكري", MemoryKind.Fact, Sensitivity.Health);
        Assert.Contains("سكري", MemoryAbout.Answer(_store, "السكري", online: false, () => _now));
    }

    [Fact]
    public void About_None_SaysSo()
    {
        Assert.Equal(MemoryLines.AboutNone, Run("memory.about", "topic", "الشغل").Summary);
        Confirmed("بيحب القهوة");
        _store.Strike(_store.Profile()[0].Id, StruckBy.Him);
        Assert.Equal(MemoryLines.AboutNone, MemoryAbout.Answer(_store, "القهوة", false, () => _now));
    }

    [Fact]
    public void About_AtMostEight()
    {
        for (int i = 0; i < 12; i++) _store.AddMemory("شغلة رقم " + "abcdefghijkl"[i], MemoryKind.Fact);
        Assert.Equal(8 + 1, MemoryAbout.Answer(_store, "شغلة", false, () => _now).Split('\n').Length);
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
}
