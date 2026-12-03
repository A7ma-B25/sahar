using System.Text.Json;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Learn;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Settings;
using static Sahar.Core.Tests.Mind.Turn.TurnRunnerTests;

namespace Sahar.Core.Tests.Mind.Learn;

/// <summary>0.28 Task 8: he teaches her, and she learns from her tries.</summary>
public sealed class TeachTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-teach-").FullName;
    private DateTimeOffset _now = new(2026, 12, 10, 11, 0, 0, TimeSpan.FromHours(3));
    private readonly List<string> _log = [];
    private readonly FakeLlm _llm = new();
    private readonly FakeIO _io = new();
    private Teach? _teach;

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private SkillStore Skills() => SkillStore.Open(Path.Combine(_dir, "learn"), new TestKeyWrap(), () => _now, null);
    private Teach T => _teach ??= new Teach(Skills(), () => _now, _log.Add);
    private Task<TeachReply?> Say(string line) => T.HandleAsync(line, _llm, false, default);

    private static string Composed(string explain, params string[] steps) => JsonSerializer.Serialize(new { steps, explain });

    private async Task<Skill> Taught()
    {
        await Say("سحر بدي علمك كيف تجهزي جو الدراسة");
        await Say("اول شي وطي الصوت");
        await Say("وبعدين حطي مؤقت نص ساعة");
        _llm.Reply(Composed("لما بدك تدرس بوطي الصوت وبحط مؤقت", "وطي الصوت", "حطي مؤقت 30 دقيقة"));
        await Say("خلصنا");
        await Say("إي صح");
        return Skills().All().Single();
    }

    [Theory]
    [InlineData("سحر بدي علمك كيف تعملي قهوة", "تعملي قهوه")]
    [InlineData("تعلّمي كيف ترتبي يومي", "ترتبي يومي")]
    [InlineData("بدي علّمك", "")]
    [InlineData("let me teach you how to make tea", "make tea")]
    [InlineData("بدي علمك إنو انا تعبان", null)]
    [InlineData("علمتك مبارح", null)]
    [InlineData("كيفك اليوم", null)]
    public void Intent_Teach(string line, string? name) => Assert.Equal(name, LearnIntents.Parse(line)?.Name);

    [Theory]
    [InlineData("تعلمي من هالرابط https://example.com/coffee", "https://example.com/coffee")]
    [InlineData("ادرسي (https://youtu.be/abc)", "https://youtu.be/abc")]
    [InlineData("ادرسي http://example.com", null)]
    [InlineData("افتحي https://example.com", null)]
    public void Intent_Link(string line, string? link) => Assert.Equal(link, LearnIntents.Parse(line)?.Link);

    [Fact]
    public async Task Teach_StepsToSkill()
    {
        Assert.Contains("تجهزي جو الدراسه", (await Say("سحر بدي علمك كيف تجهزي جو الدراسة"))!.Say);
        Assert.Contains("الخطوة 1", (await Say("اول شي وطي الصوت"))!.Say);
        Assert.Contains("الخطوة 2", (await Say("وبعدين حطي مؤقت نص ساعة"))!.Say);
        _llm.Reply(Composed("لما بدك تدرس بوطي الصوت وبحط مؤقت", "وطي الصوت", "حطي مؤقت 30 دقيقة"));
        var back = (await Say("خلصنا"))!.Say;
        Assert.Contains("لما بدك تدرس", back);                       // in her words
        Assert.Contains("2. حطي مؤقت 30 دقيقة", back);
        Assert.Contains("فهمتها صح؟", back);
        var s = Skills().All().Single();
        Assert.Equal(SkillStage.Studying, s.Stage);                   // not before his yes
        Assert.Equal(["وطي الصوت", "حطي مؤقت 30 دقيقة"], s.Steps);
        Assert.Equal(SkillOrigin.Taught, s.Origin);
    }

    [Fact]
    public async Task Teach_YesPromotes()
    {
        Assert.Equal(SkillStage.Understood, (await Taught()).Stage);
        Assert.Null(await Say("شو اخبارك"));                         // the session is over
    }

    [Fact]
    public async Task Teach_NoGoesBack_AndHisFixCounts()
    {
        await Say("بدي علمك كيف تعملي قهوة");
        await Say("غلي المي");
        _llm.Reply(Composed("بغلي المي", "غلي المي"));
        await Say("خلصنا");
        Assert.Contains("شو الغلط", (await Say("لا مو هيك"))!.Say);
        await Say("غلي المي مع البن");
        _llm.Reply(Composed("بغلي المي مع البن", "غلي المي مع البن"));
        await Say("خلص");
        Assert.Equal(SkillStage.Studying, Skills().All().Single().Stage);
        await Say("تمام");
        Assert.Equal(["غلي المي مع البن"], Skills().All().Single().Steps);
        Assert.Equal(SkillStage.Understood, Skills().All().Single().Stage);
    }

    [Fact]
    public async Task Teach_BrainDown_HisWordsAreTheSteps()
    {
        await Say("بدي علمك كيف تعملي قهوة");
        await Say("غلي المي");
        _llm.Throw("model-missing");
        Assert.Contains("1. غلي المي", (await Say("خلصنا"))!.Say);
    }

    [Fact]
    public async Task Teach_Cancel_KeepsNothing_And_QuietForgets()
    {
        await Say("بدي علمك كيف تعملي قهوة");
        await Say("غلي المي");
        Assert.Contains("وقّفنا", (await Say("انسي التعليم"))!.Say);
        Assert.Empty(Skills().All());
        await Say("بدي علمك كيف تعملي قهوة");
        _now += TimeSpan.FromMinutes(31);
        Assert.Null(await Say("مرحبا"));
    }

    [Fact]
    public async Task Try_ThenHisWord_Practiced()
    {
        var s = await Taught();
        var r = await Say("جرّبيها");
        Assert.Equal(s.Slug, r!.Try!.Slug);
        Assert.Contains("ونجحت", (await Say("زبطت"))!.Say);
        Assert.Equal(SkillStage.Practiced, Skills().Find(s.Slug)!.Stage);
        Assert.Null(await Say("زبطت"));                              // once
    }

    [Fact]
    public async Task Try_NotWorked_IsKept()
    {
        var s = await Taught();
        await Say("جربي تجهزي جو الدراسة");
        await Say("ما زبطت");
        Assert.Equal(SkillStage.Understood, Skills().Find(s.Slug)!.Stage);
        Assert.Equal(1, Skills().Find(s.Slug)!.FailsInARow);
        Assert.Equal([Teach.HeSaidNo], Skills().Find(s.Slug)!.Fails);   // not his own line
    }

    /// <summary>Review I7: a tool's summary names his file; a skill outlives every erase, so it keeps the tool's word only.</summary>
    [Fact]
    public void Try_KeepsNoFileName()
    {
        Tries.Record(Skills(), null, [("file.open", "فتح ملف", false, "ما لقيت كشف حساب.pdf")]);
        Tries.Record(Skills(), null, [("file.open", "فتح ملف", true, "فتحتلك كشف حساب.pdf")]);
        var s = Skills().All().Single();
        Assert.DoesNotContain("كشف", string.Join(' ', s.Works.Concat(s.Fails).Append(s.Name).Append(s.Description)));
    }

    /// <summary>Review I8: a skill's name in passing is not a request.</summary>
    [Theory]
    [InlineData("يلا تجهزي جو الدراسة", true)]
    [InlineData("تجهزي جو الدراسة", true)]
    [InlineData("بدي تجهزي جو الدراسة هلق لو سمحتي", true)]
    [InlineData("ممكن تجهزي جو الدراسة؟", true)]
    [InlineData("مبارح قلتلك تجهزي جو الدراسة وكان حلو", false)]
    [InlineData("لا تجهزي جو الدراسة", false)]
    [InlineData("ما تجهزي جو الدراسة هلق", false)]
    [InlineData("كيف تجهزي جو الدراسة؟", false)]
    [InlineData("رفيقي كمان بيحب تجهزي جو الدراسة لإلو", false)]
    public async Task Named_IsNotAsked(string line, bool asked)
    {
        await Taught();
        Assert.Equal(asked, Teach.For(line, Skills()) is not null);
        Assert.NotNull(Teach.Known(line, Skills()));                  // she knows it either way
    }

    [Fact]
    public async Task Teach_SaysHowToStop() => Assert.Contains("بلا التعليم", (await Say("بدي علمك كيف تعملي قهوة"))!.Say);

    [Fact]
    public async Task Forget_AsksFirst()
    {
        var s = await Taught();
        Assert.Contains("متأكد", (await Say("انسي مهارة تجهزي جو الدراسة"))!.Say);
        await Say("لا");
        Assert.NotNull(Skills().Find(s.Slug));
        await Say("انسي مهارة تجهزي جو الدراسة");
        await Say("إي");
        Assert.Null(Skills().Find(s.Slug));
    }

    private static readonly IReadOnlyList<(string, string, bool, string)> Ok = [("timer.start", "مؤقت", true, "شغّلت مؤقت")], Bad = [("timer.start", "مؤقت", false, "ما زبطت معي هلق.")];

    [Fact]
    public async Task Try_OutcomeRecorded()
    {
        var s = await Taught();
        Assert.Null(Tries.Record(Skills(), s, Ok));
        Assert.Equal(["مؤقت"], Skills().Find(s.Slug)!.Works);        // her fixed word for the tool: never what it opened
        Tries.Record(Skills(), s, Bad);
        Assert.Equal(1, Skills().Find(s.Slug)!.FailsInARow);
        Assert.Single(Skills().All());                                // its tool did not become a skill of its own
    }

    [Fact]
    public async Task Try_ThreeFails_OneLine()
    {
        var s = await Taught();
        Assert.Null(Tries.Record(Skills(), s, Bad));
        Assert.Null(Tries.Record(Skills(), Skills().Find(s.Slug), Bad));
        Assert.Contains("هي بدّي مساعدة فيها", Tries.Record(Skills(), Skills().Find(s.Slug), Bad));
        Assert.Null(Tries.Record(Skills(), Skills().Find(s.Slug), Bad));
    }

    [Fact]
    public void Try_NoSkill_OnlyAFailureStartsOne()
    {
        Assert.Null(Tries.Record(Skills(), null, Ok));
        Assert.Empty(Skills().All());
        Tries.Record(Skills(), null, Bad);
        var s = Skills().All().Single();
        Assert.Equal((SkillOrigin.Tried, 1), (s.Origin, s.FailsInARow));
        Tries.Record(Skills(), null, Ok);
        Assert.Equal(0, Skills().All().Single().FailsInARow);
    }

    [Fact]
    public async Task Turn_UsesTheTaughtSteps_AndRecords()
    {
        var s = await Taught();
        Assert.Equal(s.Slug, Teach.For("يلا تجهزي جو الدراسة", Skills())!.Slug);
        Assert.Null(Teach.For("كيفك", Skills()));
        var seen = new List<(string, string, bool, string)>();
        _llm.Reply(Decision("""[{"tool":"timer.start","args":{"minutes":30},"why":"x"}]""", say: "يلا"));
        var r = new TurnRunner(_llm, new FakePrompts(), new FakeStore())
        {
            Skill = s, Tried = (used, acted) => { Assert.Same(s, used); seen.AddRange(acted); return "سطر المساعدة"; },
        };
        await r.RunAsync(new MindMsg { T = "turn", Id = "t", Source = "chat", Text = "تجهزي جو الدراسة", Situation = new Situation("10:12", "fri") },
            new MindMsg { T = "hello", Lang = "ar", Address = new MindAddress(Gender.Male, null), Tools = ToolCatalog.All, Caps = new MindCaps(true, true, MindVoice.Complementary) }, _io, default);
        Assert.Contains("1. وطي الصوت", _llm.Requests[^1].Messages[^1].Content);
        Assert.Equal("timer.start", Assert.Single(seen).Item1);
        Assert.EndsWith("سطر المساعدة", _io.Final.Text);
    }

    [Fact]
    public async Task Turn_HisNoIsNotAFailure_NorARead()
    {
        bool asked = false;
        _io.Engine = c => new MindMsg { T = "answer", Id = c.Id, Call = c.Call, Yes = false };
        _llm.Reply(Decision("""[{"tool":"timer.start","args":{"minutes":30},"why":"x"}]""", say: "يلا"));
        var r = new TurnRunner(_llm, new FakePrompts(), new FakeStore()) { Tried = (_, _) => { asked = true; return null; } };
        await r.RunAsync(new MindMsg { T = "turn", Id = "t", Source = "chat", Text = "حطي مؤقت", Situation = new Situation("10:12", "fri") },
            new MindMsg { T = "hello", Lang = "ar", Address = new MindAddress(Gender.Male, null), Tools = ToolCatalog.All, Caps = new MindCaps(true, true, MindVoice.Complementary) }, _io, default);
        Assert.False(asked);
    }

    [Fact]
    public async Task Teach_LogsNoText()
    {
        await Taught();
        Assert.NotEmpty(_log);
        Assert.All(_log, l => Assert.All(l, c => Assert.True(c < 0x80)));
    }
}
