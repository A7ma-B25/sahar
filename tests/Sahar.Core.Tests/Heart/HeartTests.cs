using System.Text.Json;
using Sahar.Core.Brain;
using Sahar.Core.Expressions;
using Sahar.Core.Heart;
using Sahar.Core.Life;

namespace Sahar.Core.Tests.Heart;

/// <summary>0.22 Heart H1 (spec 2026-11-30 heart §4–§7, §11): the pure engine on a fake clock.</summary>
public sealed class HeartTests : IDisposable
{
    // A Monday 10:00 (+03:00): daytime, no night sleepiness.
    private static readonly DateTimeOffset T0 = new(2026, 11, 30, 10, 0, 0, TimeSpan.FromHours(3));
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sahar-heart-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private static HeartEngine New(DateTimeOffset? at = null) => new(Appraisal.Default, at ?? T0);

    private static Appraisal Table(string rows) => Appraisal.Parse("{\"events\":{" + rows + "}}");

    [Fact]
    public void TwentyOneFeelings_FourNeeds_SixFamilies_LoveIncluded()
    {
        Assert.Equal(21, Feelings.All.Count);
        Assert.Equal(21, Enum.GetValues<Feeling>().Length);
        Assert.Contains(Feelings.All, i => i.Feeling == Feeling.Love && i.HalfLife >= TimeSpan.FromDays(1));
        Assert.Equal(4, Enum.GetValues<Need>().Length);
        Assert.Equal(6, Enum.GetValues<FeelingFamily>().Length);
        for (int i = 0; i < Feelings.Count; i++) Assert.Equal((Feeling)i, Feelings.All[i].Feeling);
    }

    [Fact]
    public void Appraisal_CoversEveryExistingEvent_AndTheNewOnes()
    {
        foreach (var k in Enum.GetValues<EventKind>()) Assert.True(Appraisal.Default.Knows(EventNames.ToWire(k)), EventNames.ToWire(k));
        foreach (var e in new[] { "poked", "dragged", "thrown", "shaken", "dismissed", "back.long", "talked", "played", "task.done", "task.failed", "his.distress", "other.assistant", "link.chat", "quran", "adhan" })
            Assert.True(Appraisal.Default.Knows(e), e);
        Assert.Equal(25, Enum.GetValues<EventKind>().Length);   // the 23 events + their 2 end events
    }

    [Fact]
    public void Appraisal_SkipsBadKeysAndValues()
    {
        var a = Table("\"x\":{\"joy\":0.5,\"nope\":0.4,\"anger\":7,\"need.rest\":-0.5,\"bond\":0.1,\"pride\":\"1\"}");
        var d = a.For("x");
        Assert.Equal(3, d.Count);
        Assert.Empty(a.For("unknown"));
    }

    [Fact]
    public void Accumulation_ApproachesOne_RepeatsCountLess_NeverPast()
    {
        Assert.Equal(0.5f, HeartEngine.Accumulate(0, 0.5f), 4);
        Assert.Equal(0.75f, HeartEngine.Accumulate(0.5f, 0.5f), 4);   // old + d(1-old)
        Assert.Equal(0.25f, HeartEngine.Accumulate(0.5f, -0.5f), 4);  // a negative delta shrinks proportionally
        var h = new HeartEngine(Table("\"e\":{\"joy\":0.4}"), T0);
        var steps = new List<float>();
        for (int i = 0; i < 10; i++) { h.Post("e", T0); steps.Add(h.State[Feeling.Joy]); }
        Assert.Equal(0.4f, steps[0], 3);
        for (int i = 2; i < steps.Count; i++) Assert.True(steps[i] - steps[i - 1] < steps[i - 1] - steps[i - 2], $"step {i}");
        Assert.True(steps[^1] < 1f && steps[^1] > 0.99f);
    }

    [Fact]
    public void Decay_HalvesByEachFeelingsHalfLife()
    {
        var h = new HeartEngine(Table("\"e\":{\"joy\":0.8,\"anger\":0.4,\"pride\":0.8}"), T0);
        h.Post("e", T0);
        float joy = h.State[Feeling.Joy], pride = h.State[Feeling.Pride];
        h.Tick(T0.AddMinutes(20));   // joy's half-life
        Assert.Equal(joy / 2, h.State[Feeling.Joy], 2);
        Assert.Equal(pride * MathF.Pow(0.5f, 20f / 60f), h.State[Feeling.Pride], 2);
        // Many small ticks land where one big tick does (every two seconds in the engine).
        var a = new HeartEngine(Table("\"e\":{\"joy\":0.8}"), T0);
        var b = new HeartEngine(Table("\"e\":{\"joy\":0.8}"), T0);
        a.Post("e", T0); b.Post("e", T0);
        for (int i = 1; i <= 600; i++) a.Tick(T0.AddSeconds(2 * i));
        b.Tick(T0.AddSeconds(1200));
        Assert.Equal(b.State[Feeling.Joy], a.State[Feeling.Joy], 3);
    }

    [Fact]
    public void Negative_CutOff_AfterTenMinutesAboveHalf()
    {
        var h = new HeartEngine(Table("\"bad\":{\"sadness\":0.95}"), T0);
        h.Post("bad", T0);
        for (int s = 0; s <= 120; s += 2) { h.Post("bad", T0.AddSeconds(s)); }   // it keeps coming for two minutes
        for (int s = 2; s <= 11 * 60; s += 2) h.Tick(T0.AddSeconds(120 + s));
        Assert.True(h.State[Feeling.Sadness] <= HeartEngine.CutOffTo + 0.01f, h.State[Feeling.Sadness].ToString());
    }

    [Fact]
    public void Rules_AngerCap_JealousyPlayfulOncePerReturn()
    {
        var h = New();
        for (int i = 0; i < 50; i++) h.Post("shaken", T0.AddSeconds(i));
        Assert.True(h.State[Feeling.Anger] <= HeartRules.AngerCap + 1e-6f);
        h.Post("other.assistant", T0.AddMinutes(1));
        float first = h.State[Feeling.Jealousy];
        Assert.InRange(first, 0.01f, HeartRules.JealousyCap);
        h.Post("other.assistant", T0.AddMinutes(1.5));
        Assert.True(h.State[Feeling.Jealousy] <= first + 1e-6f);   // not again in this return
        h.Post("user.away", T0.AddMinutes(2));
        h.Post("user.back", T0.AddMinutes(3));
        h.Post("other.assistant", T0.AddMinutes(3.5));
        Assert.True(h.State[Feeling.Jealousy] > 0.05f);            // a new return: once more
    }

    [Fact]
    public void Missing_GrowsWhileAway_WelcomeOncePerReturn_NoGuiltWords()
    {
        var h = New();
        h.Post("user.away", T0);
        for (int m = 1; m <= 150; m++) h.Tick(T0.AddMinutes(m));
        Assert.True(h.State[Feeling.Missing] >= 0.7f, h.State[Feeling.Missing].ToString());
        h.Post("user.back", T0.AddMinutes(150));
        Assert.Contains(h.Reasons, r => r.Event == "back.long");
        Assert.True(h.State[Feeling.Joy] > 0.4f);
        h.State[Feeling.Worry] = 0; h.State[Feeling.Pride] = 0;
        Assert.Equal(HeartView.TopicWelcome, h.TakeTopic());
        Assert.NotEqual(HeartView.TopicWelcome, h.View().Topic);      // spent for this return
        var words = HeartView.TopicWords(HeartView.TopicWelcome, her: false);
        Assert.Contains("بلا عتب", words);
        foreach (var guilt in new[] { "تركتني", "لحالي", "لا تروح", "إلي" }) Assert.DoesNotContain(guilt, words);
    }

    [Fact]
    public void HisDistress_HerNegativesDrop_TendernessRises_AndStaySoft()
    {
        var h = New();
        h.Post("error", T0);
        h.Post("task.failed", T0);
        float tension = h.State[Feeling.Tension], dis = h.State[Feeling.Disappointment];
        h.Post("his.distress", T0.AddSeconds(5));
        Assert.True(h.State[Feeling.Tension] < tension * 0.5f);
        Assert.True(h.State[Feeling.Disappointment] < dis * 0.5f);
        Assert.True(h.State[Feeling.Tenderness] >= 0.6f);
        float before = h.State[Feeling.Tension];
        h.Post("error", T0.AddMinutes(1));
        var fresh = New(); fresh.Post("error", T0);
        Assert.True(h.State[Feeling.Tension] - before < fresh.State[Feeling.Tension] * 0.5f);
    }

    [Fact]
    public void Sensitivity_ZeroFeelsNothing_TwoFeelsMore_RulesStillCap()
    {
        var h0 = New(); h0.SetSensitivity(FeelingFamily.Warm, 0);
        var h1 = New();
        var h2 = New(); h2.SetSensitivity(FeelingFamily.Warm, 2);
        foreach (var h in new[] { h0, h1, h2 }) h.Post("celebrate", T0);
        Assert.Equal(0f, h0.State[Feeling.Joy]);
        Assert.True(h2.State[Feeling.Joy] > h1.State[Feeling.Joy]);
        var hot = New(); hot.SetSensitivity(FeelingFamily.Heat, 2);
        for (int i = 0; i < 30; i++) hot.Post("shaken", T0.AddSeconds(i));
        Assert.True(hot.State[Feeling.Anger] <= HeartRules.AngerCap + 1e-6f);
        hot.SetSensitivity(FeelingFamily.Heat, 9);
        Assert.Equal(2, hot.Sensitivity(FeelingFamily.Heat));
        Assert.All(New().Sensitivities, s => Assert.Equal(1, s));   // the owner chose 1 for every feeling
    }

    [Fact]
    public void MoodBias_LowMoodWeighsNegativesMore()
    {
        var low = New(); low.State.Valence = -1;
        var high = New(); high.State.Valence = 1;
        low.Post("net.offline", T0); high.Post("net.offline", T0);
        Assert.True(low.State[Feeling.Worry] > high.State[Feeling.Worry]);
    }

    [Fact]
    public void Blends_TwoFeelingsAtOnce_StrongestLeads()
    {
        var h = New();
        h.Post("user.away", T0);
        for (int m = 1; m <= 130; m++) h.Tick(T0.AddMinutes(m));
        h.Post("user.back", T0.AddMinutes(130));
        var top = h.View().Ranked.Take(2).Select(x => x.Feeling).ToList();
        Assert.Contains(Feeling.Joy, top);
        Assert.Contains(Feeling.Missing, top);   // فرح + اشتياق = «اشتقتلك! 😊»
        Assert.Contains("فرح", h.View().Feelings);
        Assert.Contains("اشتياق", h.View().Feelings);
    }

    [Fact]
    public void Storm_StaysBounded()
    {
        var h = New();
        for (int i = 0; i < 1000; i++) h.Post(i % 2 == 0 ? "poked" : "thrown", T0.AddMilliseconds(i));
        Assert.All(h.State.Feel, f => Assert.InRange(f, 0f, 1f));
        Assert.True(h.State[Feeling.Anger] <= HeartRules.AngerCap);
        Assert.Equal(HeartEngine.ReasonsKept, h.Reasons.Count);
    }

    [Fact]
    public void Tick_HugeGap_IsFinite_AndClockBackIsHarmless()
    {
        var h = New();
        h.Post("error", T0);
        h.Tick(T0.AddDays(400));
        Assert.All(h.State.Feel, f => Assert.True(float.IsFinite(f) && f >= 0 && f <= 1));
        Assert.True(float.IsFinite(h.State.Valence) && float.IsFinite(h.State.Energy));
        Assert.True(h.State[Feeling.Tension] < 0.01f);
        h.Tick(T0);   // the clock set back
        Assert.All(h.State.Feel, f => Assert.True(float.IsFinite(f)));
    }

    [Fact]
    public void UnknownEvents_LeaveNoReason_ReasonsAreFixedNames()
    {
        var h = New();
        h.Post("C:\\Users\\samer\\secret.txt", T0);
        h.Post("رسالة من حدا", T0);
        Assert.Empty(h.Reasons);
        h.Post("poked", T0);
        Assert.Equal("poked", Assert.Single(h.Reasons).Event);
    }

    [Fact]
    public void Calm_Button_BringsHerBack()
    {
        var h = New();
        for (int i = 0; i < 5; i++) { h.Post("shaken", T0); h.Post("task.failed", T0); }
        h.Calm(T0.AddSeconds(1));
        Assert.Null(h.View().Face);
        Assert.Equal(0f, h.State.Valence);
        Assert.Equal("calm", h.Reasons[^1].Event);
        Assert.All(Feelings.All.Where(i => i.Negative), i => Assert.Equal(0f, h.State[i.Feeling]));
    }

    [Fact]
    public void DayScenario_MorningWorkLateNightAwayBack_AlwaysReturnsToCalm()
    {
        var day = new DateTimeOffset(2026, 11, 30, 8, 0, 0, TimeSpan.FromHours(3));
        var h = New(day);
        var t = day;
        void Run(TimeSpan span) { var end = t + span; while (t < end) { t = t.AddSeconds(30); h.Tick(t); } }
        h.Post("user.back", t);                                     // morning
        Run(TimeSpan.FromMinutes(20));
        for (int i = 0; i < 6; i++) { h.Post("claude.working", t); Run(TimeSpan.FromMinutes(30)); h.Post("task.done", t); h.Post("talked", t); }
        Assert.True(h.State.Valence > 0, $"work day: {h}");
        Assert.True(h.State[Need.Achievement] < 0.5f);
        Run(TimeSpan.FromHours(23.5 - (t - day).TotalHours - 8));   // until 23:30
        h.Post("late-night", t);
        Assert.True(h.State[Feeling.Sleepy] >= 0.35f);
        Assert.Equal("sleep", HeartView.FaceFor(Feeling.Sleepy));
        h.Post("error", t); h.Post("error", t);
        h.Post("user.away", t);                                     // he goes to sleep
        Run(TimeSpan.FromHours(8));
        Assert.True(h.State[Feeling.Missing] > 0.5f);
        h.Post("user.back", t);                                     // next morning
        Assert.Equal(Feeling.Joy, h.View().Ranked.First(x => x.Feeling != Feeling.Missing).Feeling);
        Run(TimeSpan.FromHours(3));
        Assert.All(Feelings.All.Where(i => i.Negative), i => Assert.True(h.State[i.Feeling] < 0.2f, i.Wire));
        Assert.InRange(h.State.Valence, -0.3f, 0.8f);
    }

    // ---- the view ----

    [Fact]
    public void View_Face_OnlyAboveThreshold_FromTheExisting30()
    {
        var keys = ExpressionCatalog.All.Select(e => e.Key).ToHashSet();
        Assert.Equal(53, keys.Count);
        foreach (var f in Enum.GetValues<Feeling>()) Assert.Contains(HeartView.FaceFor(f), keys);
        foreach (var f in Enum.GetValues<Feeling>()) Assert.False(Sahar.Core.Life.AttentionPacer.NeedsYou(HeartView.FaceFor(f)), f.ToString());
        var h = New();
        Assert.Null(h.View().Face);                                // calm: her own idle face
        h.State[Feeling.Curiosity] = 0.34f;
        Assert.Null(h.View().Face);
        h.State[Feeling.Curiosity] = 0.36f;
        Assert.Equal("thinking", h.View().Face);
        h.State[Feeling.Curiosity] = 0; h.State[Feeling.Love] = 0.6f;
        Assert.Null(h.View().Face);                                // love never leads alone below 0.7
    }

    /// <summary>0.22 H2: the coordinator's mapping, from heart.json's faces table.</summary>
    [Theory]
    [InlineData(Feeling.Love, "loves-you")] [InlineData(Feeling.Tenderness, "loves-you")]
    [InlineData(Feeling.Sadness, "sad")] [InlineData(Feeling.Disappointment, "sad")]
    [InlineData(Feeling.Boredom, "bored")] [InlineData(Feeling.Surprise, "surprised")]
    [InlineData(Feeling.Tension, "scared")] [InlineData(Feeling.Pride, "proud")] [InlineData(Feeling.Shyness, "shy")]
    [InlineData(Feeling.Jealousy, "wink")] [InlineData(Feeling.Curiosity, "thinking")] [InlineData(Feeling.Gratitude, "singing")]
    [InlineData(Feeling.Missing, "missed-you")] [InlineData(Feeling.Worry, "worried")]
    [InlineData(Feeling.Anger, "angry")] [InlineData(Feeling.Sleepy, "sleep")] [InlineData(Feeling.Frustration, "hot")]
    public void H2_FeelingFaces(Feeling f, string face) => Assert.Equal(face, HeartView.FaceFor(f));

    [Fact]
    public void H2_Joy_HighLaughs_SoftSings()
    {
        Assert.Equal("laughing", HeartView.FaceFor(Feeling.Joy, 0.7f));
        Assert.Equal("singing", HeartView.FaceFor(Feeling.Joy, 0.45f));
        var h = New();
        h.State[Feeling.Joy] = 0.8f;
        Assert.Equal("laughing", h.View().Face);
        h.State[Feeling.Joy] = 0.4f;
        Assert.Equal("singing", h.View().Face);
    }

    [Fact]
    public void H2_ATableNamingNoExpression_IsHerIdleFace()
    {
        var t = Appraisal.Parse("{\"faces\":{\"joy\":\"no-such-face\",\"pride\":\"proud\"},\"events\":{}}");
        Assert.Equal("idle", HeartView.FaceFor(Feeling.Joy, 0.5f, t));
        Assert.Equal("proud", HeartView.FaceFor(Feeling.Pride, 0.5f, t));
        Assert.Equal("idle", HeartView.FaceFor(Feeling.Worry, 0.5f, t));   // none named
        foreach (var (feeling, key) in Appraisal.Default.Faces)
        {
            Assert.True(feeling == "joy.high" || Feelings.Parse(feeling) is not null, feeling);
            Assert.Contains(key, ExpressionCatalog.All.Select(e => e.Key));
        }
        Assert.All(Feelings.All, i => Assert.NotNull(Appraisal.Default.Face(i.Wire)));
    }

    [Fact]
    public void View_Tint_Tempo_Bias_FollowEnergyAndBoredom()
    {
        var h = New();
        Assert.Equal(0f, h.View().Tint.Amount);
        h.State.Valence = 0.6f; h.State.Energy = 0.6f;
        Assert.Equal(Sahar.Core.Art.Mood.Excited, h.View().Tint.Mood);
        Assert.InRange(h.View().Tint.Amount, 0.05f, 0.35f);
        Assert.True(h.View().Tempo < 1f);
        Assert.True(h.View().Bias(LifeAction.Dance) > 1f);
        h.State.Energy = -0.8f;
        Assert.True(h.View().Tempo > 1f);
        Assert.True(h.View().Bias(LifeAction.Yawn) > 1.5f);
        Assert.True(h.View().Bias(LifeAction.Dance) < 1f);
        h.State.Energy = 0; h.State[Feeling.Boredom] = 0.5f;
        Assert.True(h.View().Bias(LifeAction.ChaseButterfly) > 1.5f);
        Assert.Equal(1f, h.View().Bias(LifeAction.Wander));
    }

    [Fact]
    public void View_FeelingsLine_ShortArabic_TopTwoMoodNeed()
    {
        var h = New();
        Assert.StartsWith("هادية · مزاج:", h.View().Feelings);
        h.Post("celebrate", T0); h.Post("talked", T0);
        var line = h.View().Feelings;
        Assert.Contains("فرح 0.", line);
        Assert.Contains("· مزاج: ", line);
        Assert.Contains("· بدها: ", line);
        Assert.True(line.Length <= 90, line);
    }

    [Fact]
    public void View_Topics_FromFeelings()
    {
        var h = New();
        Assert.Null(h.View().Topic);
        h.State[Feeling.Curiosity] = 0.5f;
        Assert.Equal(HeartView.TopicAsk, h.View().Topic);
        h.State[Feeling.Pride] = 0.5f;
        Assert.Equal(HeartView.TopicShare, h.View().Topic);
        h.State[Feeling.Worry] = 0.5f;
        Assert.Equal(HeartView.TopicCheckIn, h.View().Topic);
    }

    // ---- the store ----

    [Fact]
    public void Store_RoundTrip_DecaysAcrossTheDowntime()
    {
        var path = Path.Combine(_dir, "heart.json");
        var h = New();
        h.Post("celebrate", T0); h.Post("talked", T0);
        h.SetSensitivity(FeelingFamily.Hurt, 2);
        h.State.Bond = 0.4f;
        float joy = h.State[Feeling.Joy];
        Assert.True(HeartStore.Save(path, h, T0));
        var back = HeartStore.Load(path, T0);
        Assert.Equal(joy, back.State[Feeling.Joy], 3);
        Assert.Equal(2, back.Sensitivity(FeelingFamily.Hurt));
        Assert.Equal(0.4f, back.State.Bond, 3);
        Assert.Equal(["celebrate", "talked"], back.Reasons.Select(r => r.Event));
        var later = HeartStore.Load(path, T0.AddMinutes(40));     // two of joy's half-lives off
        Assert.Equal(joy / 4, later.State[Feeling.Joy], 2);
        Assert.True(later.State.Bond > 0.39f);                     // the bond lasts
        Assert.True(later.State[Feeling.Boredom] < 0.01f);          // being off is not boredom
        var json = File.ReadAllText(path);
        Assert.DoesNotContain("\\\\", json);
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    [InlineData("{\"feelings\":{\"joy\":\"high\",\"anger\":99},\"valence\":-7,\"needs\":5,\"reasons\":[{\"event\":\"C:\\\\x\"},3]}")]
    [InlineData("{\"savedAt\":\"2999-01-01T00:00:00Z\",\"feelings\":{\"joy\":0.5}}")]
    public void Store_BadFiles_StartCalm(string text)
    {
        Directory.CreateDirectory(_dir);
        var path = Path.Combine(_dir, "heart.json");
        File.WriteAllText(path, text);
        var h = HeartStore.Load(path, T0);
        Assert.All(h.State.Feel, f => Assert.InRange(f, 0f, 1f));
        Assert.InRange(h.State.Valence, -1f, 1f);
        Assert.True(h.State[Feeling.Anger] <= HeartRules.AngerCap);
        Assert.DoesNotContain(h.Reasons, r => r.Event.Contains('\\'));
        Assert.NotNull(HeartStore.Load(Path.Combine(_dir, "none.json"), T0));
    }

    [Fact]
    public void Report_PageJson_AndLinkText_HoldOnlyNumbersAndNames()
    {
        var h = New();
        h.Post("poked", T0); h.Post("task.done", T0);
        using var doc = JsonDocument.Parse(HeartReport.Json(h));
        var r = doc.RootElement;
        Assert.Equal(21, r.GetProperty("feelings").GetArrayLength());
        Assert.Equal(4, r.GetProperty("needs").GetArrayLength());
        Assert.Equal("task.done", r.GetProperty("reasons")[0].GetProperty("event").GetString());   // newest first
        Assert.Equal(1, r.GetProperty("sensitivity").GetProperty("warm").GetInt32());
        var text = HeartReport.Link(h, T0.AddSeconds(5));
        Assert.Contains("dominant=", text);
        Assert.Contains("why (newest first) task.done@5s poked@5s", text);
        Assert.Contains("sensitivity warm=1", text);
    }
}
