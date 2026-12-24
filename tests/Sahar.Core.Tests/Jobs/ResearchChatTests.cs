using System.Text.Json;
using Sahar.Core.Expressions;
using Sahar.Core.Heart;
using Sahar.Core.Jobs;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Surfaces;

namespace Sahar.Core.Tests.Jobs;

/// <summary>0.27 Task 18 (spec §1, §5.5, §7, §7.1, §10–§12): her side of research — the <c>research.start</c> tool, her fixed
/// lines, her heart's job events, the saved report, the result card and what the engine does as a job moves.</summary>
public sealed class ResearchChatTests
{
    private static ToolCall Call(string json) => new(ResearchTool.Name, JsonDocument.Parse(json).RootElement.Clone());

    [Fact]
    public void ResearchTool_IsRead_GrantRead()
    {
        var s = ResearchTool.Spec;
        Assert.Equal("research.start", s.Name);
        Assert.Equal("سلّمي سؤال بحث لهيرمز وارجعيلي بخيارات موثّقة", s.DescriptionAr);
        Assert.Equal((ActionClass.Read, true, ToolSource.Hermes, ToolGrant.Read), (s.Class, s.ReadOnly, s.Source, s.Grant));
        Assert.True(s.MindSide);   // run in the Mind, after the engine's yes
        var q = Assert.Single(s.Args, a => a.Name == "question");
        Assert.Equal((ArgType.String, true, 300), (q.Type, q.Required, q.MaxLength));
        var m = Assert.Single(s.Args, a => a.Name == "minutes");
        Assert.Equal((ArgType.Int, false, 5, 20), (m.Type, m.Required, m.Min, m.Max));

        // «بتعمل وبتخبّر» (spec §5.1): his line starts it without a question; her own turns never do; a tainted turn asks.
        var policy = MindParts.Policy();
        var call = Call("""{"question":"أحسن مايك USB"}""");
        Assert.Equal(Verdict.Act, policy.Decide(s, call, s.Class, ActSource.User, new AutonomyContext()).Verdict);
        Assert.Equal(Verdict.Refuse, policy.Decide(s, call, s.Class, ActSource.Self, new AutonomyContext()).Verdict);
        Assert.Equal(Verdict.Ask, policy.Decide(s, call, s.Class, ActSource.User, new AutonomyContext(Tainted: true)).Verdict);

        var registry = MindParts.ToolRegistry([s]);
        Assert.True(registry.Validate(call).Ok);
        Assert.True(registry.Validate(Call("""{"question":"x","minutes":20}""")).Ok);
        Assert.False(registry.Validate(Call("""{"question":"x","minutes":30}""")).Ok);
        Assert.False(registry.Validate(Call($$"""{"question":"{{new string('a', 301)}}"}""")).Ok);
        Assert.False(registry.Validate(Call("""{"minutes":10}""")).Ok);
    }

    [Fact]
    public void Templates_VerbatimLines()
    {
        Assert.Equal("بعتتها لهيرمز 🔎، بتاخد لحد 10 دقايق وحوالي 12 طلب من حصة اليوم. بخبرك لما تخلص", ToolTemplates.ResearchStarted(10));
        Assert.Equal("خلصت حصة اليوم، عم كمّل البحث بعقلي الكبير. رح يطوّل أكتر 🐢", ToolTemplates.ResearchLocal);
        Assert.Equal("خلصت وتأكدت", ToolTemplates.ResearchConfirmed);
        Assert.Equal("خلصت بس ما قدرت اتأكد", ToolTemplates.ResearchUnverified);
        Assert.StartsWith("فشلت لأنو ", ToolTemplates.ResearchFailed("loop"));
        Assert.Contains("علقت بحلقة", ToolTemplates.ResearchFailed("loop"));   // spec §7
        Assert.Equal(ToolTemplates.ResearchFailed("velocity"), ToolTemplates.ResearchFailed("loop"));
        Assert.StartsWith("فشلت لأنو ", ToolTemplates.ResearchFailed(null));
        Assert.Equal("فشلت لأنو ما في مكان لعقلي الكبير بالرام.", ToolTemplates.ResearchFailed("local-busy"));
        Assert.Equal("فشلت لأنو ما عندي عقل ابحث فيه.", ToolTemplates.ResearchFailed("no-brain"));   // he may well have a key
        Assert.StartsWith("فشلت لأنو ", ToolTemplates.ResearchFailed("something-new"));
        Assert.Equal("خلصت حصة اليوم المجانية، بكمّل بكرا إذا بدك", ToolTemplates.ResearchPaused);   // spec §7
        Assert.Equal("خلصت البحث", ToolTemplates.ResearchDone);
        // spec §10: never «تم» without a check
        foreach (var line in AllResearchLines()) Assert.DoesNotContain("تم", line.Split(' '));
    }

    [Fact]
    public void Templates_NoIndicDigits()
    {
        foreach (var line in AllResearchLines())
            Assert.False(line.Any(c => c is >= '٠' and <= '٩' or >= '۰' and <= '۹'), line);
        Assert.Contains("15", ToolTemplates.ResearchStarted(15));
        // the card and the report too
        var md = ReportMarkdown.From(Report(), "أحسن 3 مايكات تحت ١٠٠ دولار");
        Assert.DoesNotContain(md, c => c is >= '٠' and <= '٩');
        Assert.Contains("100", md);
        var card = ResearchCardView.Write(new JModel(), Card(), "m3").ToString();
        Assert.DoesNotContain(card, c => c is >= '٠' and <= '٩');
    }

    private static IEnumerable<string> AllResearchLines()
    {
        yield return ToolTemplates.ResearchStarted(5);
        yield return ToolTemplates.ResearchStarted(20);
        yield return ToolTemplates.ResearchStartedLocal;
        yield return ToolTemplates.ResearchLocalOnly;
        yield return ToolTemplates.ResearchLocal;
        yield return ToolTemplates.ResearchLocalPlain;
        yield return ToolTemplates.ResearchLocalBusy;
        yield return ToolTemplates.ResearchNoBrain;
        yield return ToolTemplates.ResearchConfirmed;
        yield return ToolTemplates.ResearchUnverified;
        yield return ToolTemplates.ResearchPaused;
        yield return ToolTemplates.ResearchLocalFailed;
        yield return ToolTemplates.ResearchDone;
        yield return ToolTemplates.ResearchOff;
        yield return ToolTemplates.ResearchDown;
        yield return ToolTemplates.ResearchNoHermes;
        yield return ToolTemplates.ResearchNotStarted;
        yield return ToolTemplates.ResearchSlowNet;
        yield return ToolTemplates.ResearchRechecked(1);
        yield return ToolTemplates.ResearchRechecked(3);
        yield return ToolTemplates.ResearchStopped;
        yield return ToolTemplates.ResearchSaved;
        yield return ToolTemplates.ResearchDecided("a1b2", "B");
        foreach (var code in new string?[] { null, "down", "quota", "key-bad", "missing-profile", "killed", "interrupted", "bad-report", "bad-output",
                     "approval", "velocity", "loop", "no-runs", "local-failed", "tools-extra", "tools-empty", "timeout", "http-500", "no-brain", "local-busy" })
            yield return ToolTemplates.ResearchFailed(code);
        foreach (var l in ResearchCardView.Labels) yield return l;
    }

    [Fact]
    public void Appraisal_JobEvents()
    {
        var a = Appraisal.Default;
        float F(string ev, Feeling f) => a.For(ev).Where(d => d.Feeling == f).Sum(d => d.Value);
        Assert.True(F("job-start", Feeling.Curiosity) > 0);
        Assert.True(F("job-confirmed", Feeling.Pride) > 0);
        Assert.True(F("job-failed", Feeling.Disappointment) > 0);
        Assert.True(F("job-failed", Feeling.Disappointment) < F("task.failed", Feeling.Disappointment));   // a small one
        Assert.True(F("job-decided", Feeling.Relief) > 0);
        foreach (var ev in new[] { "job-start", "job-confirmed", "job-failed", "job-decided" })
            Assert.All(a.For(ev), d => Assert.True(d.Feeling is null || d.Value > 0, ev));   // nothing else moves the wrong way
    }

    private static VerifiedReport Report() => new(
    [
        new(new ReportOption("A", "Blue Yeti Nano", "مايك ممتاز بـ ٩٩ دولار",
            ["صوت واضح", "سهل"], ["تقيل شوي"],
            [new("https://a.example/yeti", "the Yeti Nano sounds clear and costs 99 dollars"),
             new("https://b.example/nano", "a second quote that we could not reach at all")]),
            [SourceCheck.Verified, SourceCheck.Unreachable], true),
        new(new ReportOption("B", "Fifine K669", "رخيص", ["سعره"], [],
            [new("https://c.example/k669", "this quote is not on the page we fetched")]),
            [SourceCheck.NotFound], false),
    ], "A", "أوضح صوت بالسعر", ["ما لقيت تجارب عربية"]);

    private static ResearchCardData Card(string? choice = null, bool saved = false) => new("j1", Report(), null, choice, saved);

    [Fact]
    public void ReportMarkdown_HasBadgesAndSources()
    {
        var md = ReportMarkdown.From(Report(), "أحسن 3 مايكات USB تحت 100 دولار");
        Assert.Contains("أحسن 3 مايكات USB تحت 100 دولار", md);
        Assert.Contains("Blue Yeti Nano", md);
        Assert.Contains("Fifine K669", md);
        Assert.Contains("صوت واضح", md);
        Assert.Contains("تقيل شوي", md);
        Assert.Contains("✔ تأكدت", md);
        Assert.Contains("⚠ ما قدرت اتأكد", md);
        Assert.Contains("✖", md);
        Assert.Contains("[a.example](https://a.example/yeti)", md);
        Assert.Contains("[c.example](https://c.example/k669)", md);
        Assert.Contains("the Yeti Nano sounds clear and costs 99 dollars", md);   // quotes verbatim
        Assert.Contains("أوضح صوت بالسعر", md);
        Assert.Contains("ما لقيت تجارب عربية", md);
        // each badge sits on its own source line
        var lines = md.Split('\n');
        Assert.Contains(lines, l => l.Contains("✔ تأكدت") && l.Contains("a.example/yeti"));
        Assert.Contains(lines, l => l.Contains("⚠ ما قدرت اتأكد") && l.Contains("b.example/nano"));
        Assert.Contains(lines, l => l.Contains("✖") && l.Contains("c.example/k669"));
    }

    [Fact]
    public void ReportMarkdown_OneLineFields_AndNoTitleInFileName()
    {
        var r = Report() with { RecommendWhy = "سطر\nتاني" };
        var withBreak = r with { Options = [r.Options[0] with { Option = r.Options[0].Option with { Title = "# عنوان\nمكسور" } }] };
        var md = ReportMarkdown.From(withBreak, "سؤال\nبسطرين");
        Assert.DoesNotContain("\n# عنوان", md);           // a title cannot open a heading of its own
        Assert.Contains("سؤال بسطرين", md);
        Assert.Equal("2026-12-01 1430.md", ReportMarkdown.FileName(new DateTime(2026, 12, 1, 14, 30, 59)));
    }

    [Fact]
    public void Card_OptionsBadgesRecommendationButtons()
    {
        var json = JsonDocument.Parse(ResearchCardView.Write(JModel.Of("x"), Card(), "m3").ToString()).RootElement;
        var r = json.GetProperty("research");
        Assert.Equal("j1", r.GetProperty("job").GetString());
        var opts = r.GetProperty("options");
        Assert.Equal(2, opts.GetArrayLength());
        var a = opts[0];
        Assert.Equal("A", a.GetProperty("id").GetString());
        Assert.Equal("Blue Yeti Nano", a.GetProperty("title").GetString());
        Assert.Equal("مايك ممتاز بـ 99 دولار", a.GetProperty("summary").GetString());   // Western digits
        Assert.True(a.GetProperty("recommended").GetBoolean());
        Assert.True(a.GetProperty("confirmed").GetBoolean());
        var src = a.GetProperty("sources");
        Assert.Equal("ok", src[0].GetProperty("badge").GetString());
        Assert.Equal("✔ تأكدت", src[0].GetProperty("badgeText").GetString());
        Assert.Equal("a.example", src[0].GetProperty("host").GetString());
        Assert.Equal("0:0", src[0].GetProperty("ref").GetString());
        Assert.Equal("warn", src[1].GetProperty("badge").GetString());
        Assert.Equal("⚠ ما قدرت اتأكد", src[1].GetProperty("badgeText").GetString());
        Assert.Equal("bad", opts[1].GetProperty("sources")[0].GetProperty("badge").GetString());
        Assert.False(src[0].TryGetProperty("url", out _));   // the card never hands a URL to the page: «افتح المصدر» goes by ref
        Assert.Equal("أوضح صوت بالسعر", r.GetProperty("why").GetString());
        var labels = r.GetProperty("labels");
        Assert.Equal("اختار هاد", labels.GetProperty("pick").GetString());
        Assert.Equal("ابحثي أعمق بهاد", labels.GetProperty("deeper").GetString());
        Assert.Equal("احفظ التقرير", labels.GetProperty("save").GetString());
        Assert.Equal("افتح المصدر", labels.GetProperty("open").GetString());
        Assert.Equal("خلصت وتأكدت", r.GetProperty("head").GetString());

        // decided: the chosen option is marked, nothing more to pick; saved: the button says so
        var done = JsonDocument.Parse(ResearchCardView.Write(JModel.Of("x"), Card(choice: "B", saved: true), "m3").ToString()).RootElement.GetProperty("research");
        Assert.Equal("B", done.GetProperty("choice").GetString());
        Assert.True(done.GetProperty("saved").GetBoolean());
    }

    [Fact]
    public void Card_Unverified_AndRaw()
    {
        var none = Report() with { Options = [.. Report().Options.Select(o => o with { Confirmed = false })] };
        var r = JsonDocument.Parse(ResearchCardView.Write(JModel.Of("x"), new ResearchCardData("j2", none, null, null, false), "m1").ToString()).RootElement.GetProperty("research");
        Assert.Equal("خلصت بس ما قدرت اتأكد", r.GetProperty("head").GetString());

        var raw = JsonDocument.Parse(ResearchCardView.Write(JModel.Of("x"), new ResearchCardData("j3", null, "some text from Hermes", null, false), "m1").ToString()).RootElement.GetProperty("research");
        Assert.Equal("some text from Hermes", raw.GetProperty("raw").GetString());
        Assert.Equal("⚠ ما قدرت اتأكد", raw.GetProperty("rawBadge").GetString());
        Assert.Equal(0, raw.GetProperty("options").GetArrayLength());
    }

    [Fact]
    public void CardData_RoundTrips_AndFindsSourceByRef()
    {
        var d = Card(choice: "A");
        var back = JobWire.CardFrom(JobWire.Card(d))!;
        Assert.Equal("j1", back.JobId);
        Assert.Equal("A", back.Choice);
        Assert.Equal("https://b.example/nano", back.SourceUrl("0:1"));
        Assert.Null(back.SourceUrl("9:0"));
        Assert.Null(back.SourceUrl("x"));
        Assert.Null(JobWire.CardFrom("{bad"));
    }

    // ---- the engine's reactions as a job moves (JobWatch) ----

    private static JobInfo Info(string state, string? brain = "online", string? error = null, int confirmed = 0, int options = 0, string id = "j1", int steps = 0, bool quotaOut = false) =>
        new(id, state, brain, steps, 0, 12, 10, confirmed, options, error, quotaOut ? 1 : 0);

    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Watch_SearchingThenLong()
    {
        var w = new JobWatch();
        Assert.Equal(WorkState.Searching, w.Seen(Info("running"), T0).Face);
        Assert.Equal(WorkState.Searching, w.Face(T0.AddMinutes(2)));
        Assert.Equal(WorkState.Long, w.Face(T0.AddMinutes(3).AddSeconds(1)));
        Assert.Equal(WorkState.Long, w.Seen(Info("verifying"), T0.AddMinutes(4)).Face);
        Assert.True(w.Active);
        var end = w.Ended(Info("ready", confirmed: 1, options: 2), report: true, raw: false);
        Assert.False(w.Active);
        Assert.Null(w.Face(T0.AddMinutes(5)));
        Assert.Equal(WorkState.Done, end.Face);
    }

    [Fact]
    public void Watch_LocalLine_OnceAndNeverSilently()
    {
        var w = new JobWatch();
        Assert.Null(w.Seen(Info("running"), T0).Line);
        Assert.Equal(ToolTemplates.ResearchLocal, w.Seen(Info("running", brain: "local", quotaOut: true), T0).Line);
        Assert.Null(w.Seen(Info("running", brain: "local", steps: 3, quotaOut: true), T0).Line);   // once per job
        Assert.Equal(ToolTemplates.ResearchLocal, w.Seen(Info("running", brain: "local", id: "j2", quotaOut: true), T0).Line);
    }

    /// <summary>Review (a): with only her big brain's key no quota was spent, so she never says one was.</summary>
    [Fact]
    public void Watch_LocalLine_NoQuotaSpent_NamesNone()
    {
        var w = new JobWatch();
        Assert.Equal(ToolTemplates.ResearchLocalPlain, w.Seen(Info("running", brain: "local"), T0).Line);
        Assert.Null(w.Seen(Info("verifying", brain: "local"), T0).Line);
        Assert.DoesNotContain("حصة", ToolTemplates.ResearchLocalPlain);
    }

    /// <summary>Review M2: told once; while it waits for room she never says her big brain is on it (its last attempt was local).</summary>
    [Fact]
    public void Watch_LocalBusy_SaidOnce_ThenTheLocalLineWhenItRuns()
    {
        var w = new JobWatch();
        Assert.Equal("عقلي الكبير مو فاضي هلق، بكمّل لما يفضى مكان بالرام.", w.Seen(Info("queued", brain: "local", error: "local-busy"), T0).Line);
        Assert.Null(w.Seen(Info("queued", brain: "local", error: "local-busy"), T0).Line);
        Assert.Equal(ToolTemplates.ResearchLocalPlain, w.Seen(Info("running", brain: "local"), T0).Line);
    }

    [Fact]
    public void Watch_DownToldOnce()
    {
        var w = new JobWatch();
        Assert.Equal(ToolTemplates.ResearchDown, w.Seen(Info("queued", brain: null, error: "down"), T0).Line);
        Assert.Null(w.Seen(Info("queued", brain: null, error: "down"), T0).Line);
        Assert.Null(w.Seen(Info("queued", brain: null), T0).Face);   // queued is not searching
    }

    [Fact]
    public void Watch_LocalOnlyAndNoBrain_SaidOnce()
    {
        var w = new JobWatch();
        Assert.True(JobRunner.Waits("local-only"));
        var first = w.Seen(Info("queued", brain: null, error: "local-only"), T0);
        Assert.Equal(ToolTemplates.ResearchLocalOnly, first.Line);
        Assert.Null(first.Face);
        Assert.Null(w.Seen(Info("queued", brain: null, error: "local-only"), T0).Line);
        Assert.Equal(ToolTemplates.ResearchNoBrain, w.Seen(Info("queued", brain: null, error: "no-brain"), T0).Line);
        Assert.Null(w.Seen(Info("queued", brain: null, error: "no-brain"), T0).Line);
    }

    [Fact]
    public void Watch_EachWaitingReasonToldOnce()
    {
        var w = new JobWatch();
        JobReaction See(string error) => w.Seen(Info("queued", brain: null, error: error), T0);
        Assert.Equal(ToolTemplates.ResearchNoHermes, See("no-hermes").Line);
        Assert.Null(See("no-hermes").Line);
        Assert.Equal(ToolTemplates.ResearchNotStarted, See("not-started").Line);
        Assert.Equal(ToolTemplates.ResearchSlowNet, See("slow-net").Line);
        Assert.Null(See("slow-net").Line);
        Assert.Contains("«هيرمز»", ToolTemplates.ResearchNotStarted);      // where he fixes it
        Assert.All(new[] { "no-hermes", "not-started", "slow-net", "down" }, c => Assert.True(JobRunner.Waits(c)));
        Assert.False(JobRunner.Waits("killed"));
    }

    [Fact]
    public void Recheck_NewConfirmations_CountedAgainstTheOldCard()
    {
        static VerifiedReport R(params bool[] ok) => new([.. ok.Select((c, i) => new VerifiedOption(
            new ReportOption("" + (char)('A' + i), "t", "s", [], [], []), [], c))], null, null, []);
        Assert.Equal(2, ResearchCardView.NewlyConfirmed(R(false, true, false), R(true, true, true)));
        Assert.Equal(0, ResearchCardView.NewlyConfirmed(R(true), R(true)));
    }

    [Fact]
    public void Watch_Endings()
    {
        var w = new JobWatch();
        var ok = w.Ended(Info("ready", confirmed: 2, options: 3), report: true, raw: false);
        Assert.Equal(("job-confirmed", WorkState.Done, true, true), (ok.Heart, ok.Face, ok.Card, ok.Speak));
        Assert.Null(ok.Line);   // the card's head says «خلصت وتأكدت»

        var lost = w.Ended(Info("ready", confirmed: 1, options: 2), report: false, raw: false);
        Assert.Equal((ToolTemplates.ResearchUnverified, false, false), (lost.Line, lost.Card, lost.Speak));   // never silently

        var unverified = w.Ended(Info("ready", confirmed: 0, options: 2), report: true, raw: false);
        Assert.Null(unverified.Heart);
        Assert.True(unverified.Card && unverified.Speak);

        var failed = w.Ended(Info("failed", error: "loop"), report: false, raw: false);
        Assert.Equal(("job-failed", WorkState.Stopped, false), (failed.Heart, failed.Face, failed.Card));
        Assert.Equal(ToolTemplates.ResearchFailed("loop"), failed.Line);

        var rawFailed = w.Ended(Info("failed", error: "bad-report"), report: false, raw: true);
        Assert.True(rawFailed.Card);   // spec §5.3: the raw text, marked «ما قدرت اتأكد»
        Assert.Equal(ToolTemplates.ResearchFailed("bad-report"), rawFailed.Line);

        var paused = w.Ended(Info("paused-quota", error: "quota"), report: false, raw: false);   // ruling 3a: asked as a card
        Assert.Equal((ToolTemplates.ResearchPaused, (string?)null, true), (paused.Ask, paused.Heart, paused.Card));
        Assert.Equal(ToolTemplates.ResearchLocalFailed, w.Ended(Info("paused-quota", error: "local-failed"), false, false).Ask);

        var stopped = w.Ended(Info("stopped"), report: false, raw: false);
        Assert.Equal((ToolTemplates.ResearchStopped, WorkState.Stopped, (string?)null), (stopped.Line, stopped.Face, stopped.Heart));
    }

    [Fact]
    public void Watch_RemembersQuestionForTheReport()
    {
        var w = new JobWatch();
        w.Seen(Info("queued"), T0, question: "سؤاله");
        w.Seen(Info("running"), T0);
        Assert.Equal("سؤاله", w.Question("j1"));
        Assert.Null(w.Question("other"));
    }

    // ---- «ابحثيلي…» goes to her local decision brain (online replies never run tools) ----

    [Theory]
    [InlineData("ابحثيلي عن أحسن 3 مايكات USB تحت 100 دولار")]
    [InlineData("دوريلي على أحسن لابتوب للبرمجة")]
    [InlineData("research the best USB microphones under 100 dollars")]
    public void Router_ResearchLine_GoesOnline(string line)
    {
        var r = BrainRouter.Decide(new RouteInput("chat", Window: true, Toggle: null, LocalOnly: false, Consent: true, line, AnyOnline: true));
        Assert.Equal((BrainChoice.Online, "chat"), r);   // 2ج: the online brain decides (spec §5.5)
    }

    [Fact]
    public void Router_PlainQuestion_StillOnline()
    {
        var r = BrainRouter.Decide(new RouteInput("chat", Window: true, Toggle: null, LocalOnly: false, Consent: true, "شو رأيك بالمايكات؟", AnyOnline: true));
        Assert.Equal(BrainChoice.Online, r.Brain);
    }
}
