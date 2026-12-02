using Sahar.Core.Mind;
using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Settings;
using static Sahar.Core.Tests.Mind.Turn.TurnRunnerTests;

namespace Sahar.Core.Tests.Mind.Turn;

/// <summary>0.27 live bugs 1–3: a plain research request and a plain time/prayer question are answered by code — the small
/// model never picks the browser search (bug 1) or the prayer page's question (bug 3) for them.</summary>
public sealed class DirectCallsTests
{
    private sealed class FakeTools : IMindTools
    {
        public readonly List<ToolCall> Calls = [];
        public IReadOnlyList<ToolSpec> Announced { get; init; } = [ResearchTool.Spec];
        public Task<MindToolResult> RunAsync(ToolCall call, Action<string> progress, CancellationToken ct)
        {
            Calls.Add(call);
            return Task.FromResult(new MindToolResult(true, "none", ToolTemplates.ResearchStarted(10)));
        }
    }

    private readonly FakeLlm _llm = new();
    private readonly FakeTools _tools = new();
    private readonly FakeIO _io = new()
    {
        Engine = c => c.Tool == ResearchTool.Name
            ? new MindMsg { T = "answer", Id = c.Id, Call = c.Call, Yes = true }
            : new MindMsg { T = "tool-result", Id = c.Id, Call = c.Call, Ok = true, Text = "العصر بعد 20 د" },
    };

    private Task Run(string text, string source = "chat", bool link = false, FakeTools? tools = null) =>
        new TurnRunner(_llm, new FakePrompts(), new FakeStore()) { MindTools = tools ?? _tools }.RunAsync(
            new MindMsg { T = "turn", Id = "t1", Source = source, Text = text, Link = link ? true : null, Situation = new Situation("15:10", "fri") },
            new MindMsg
            {
                T = "hello", Version = "1", Lang = "ar", Address = new MindAddress(Gender.Male, null), Tools = ToolCatalog.All,
                Caps = new MindCaps(true, true, Sahar.Core.Mind.Memory.MindVoice.Complementary),
            }, _io, default);

    [Theory]
    [InlineData("ابحثيلي عن أحسن 3 مايكات USB تحت 100 دولار")]
    [InlineData("بدي بحث موثّق بهيرمز عن أحسن مايك")]
    [InlineData("سحر، بدي تبحثيلي عن أحسن لابتوب")]
    [InlineData("ابحثيلي عن مايك")]
    // review: ordinary words that also look like an action, the screen, a picture or a file
    [InlineData("ابحثيلي عن أحسن شاشة تحت 200 دولار")]
    [InlineData("ابحثيلي عن أكل لمريض السكري")]
    [InlineData("ابحثيلي عن كرسي مريح لشغلي")]
    [InlineData("ابحثيلي عن تنزيلات اللابتوبات")]
    [InlineData("ابحثيلي عن وصفة ملفوف")]
    [InlineData("ابحثيلي عن سعر Google Pixel")]
    [InlineData("بدي بحث عن أحسن كاميرا للصور")]
    [InlineData("ابحثيلي عن أحسن برنامج لضغط الملفات")]
    public async Task Research_StartsWithHisWords_NoModel(string line)
    {
        await Run(line);
        Assert.Empty(_llm.Requests);
        var call = Assert.Single(_tools.Calls);
        Assert.Equal(ResearchTool.Name, call.Tool);
        Assert.Equal(line, call.Args.GetProperty("question").GetString());   // spec §5.1: his words verbatim
        Assert.Equal(ToolTemplates.ResearchStarted(10), _io.Final.Text);
    }

    [Fact]
    public async Task Research_LongLine_IsNeverCutSilently()   // review: past the tool's limit the model words the question
    {
        await Run("ابحثيلي عن " + new string('م', 400));
        Assert.Empty(_tools.Calls);
        Assert.Single(_llm.Requests);
    }

    [Theory]
    [InlineData("ابحثيلي 20 دقيقة عن أحسن مايك", 20)]
    [InlineData("ابحثيلي لمدة ١٥ دقيقة عن أحسن مايك", 15)]
    [InlineData("ابحثيلي 40 دقيقة عن أحسن مايك", 20)]     // the tool's limits
    [InlineData("ابحثيلي عن تمارين 7 دقايق", null)]       // the subject, not a limit
    public async Task Research_HisTimeLimit(string line, int? minutes)
    {
        await Run(line);
        var args = _tools.Calls.Single().Args;
        Assert.Equal(minutes, args.TryGetProperty("minutes", out var m) ? m.GetInt32() : null);
    }

    [Fact]
    public async Task Research_Declined_DoesNotStart()   // a link turn: the engine asks him first
    {
        _io.Engine = c => new MindMsg { T = "tool-result", Id = c.Id, Call = c.Call, Ok = false, Error = "asked-no", Text = ToolTemplates.AskedNo };
        await Run("ابحثيلي عن أحسن مايك", link: true);
        Assert.Single(_io.Of("call"), c => c.Tool == ResearchTool.Name);
        Assert.Empty(_tools.Calls);
        Assert.Equal(ToolTemplates.AskedNo, _io.Final.Text);
    }

    [Theory]
    [InlineData("ابحثيلي بالمتصفح عن أحسن مايك")]          // he named the browser
    [InlineData("افتحيلي بحث بالمتصفح عن مايكات")]
    [InlineData("ابحثيلي بغوغل عن مطاعم")]
    [InlineData("دوريلي على ملف الميزانية")]               // his own files: file.find
    [InlineData("شوفيلي شو الطقس بكرا")]                   // a tool of hers covers it
    [InlineData("شوفيلي شو عالشاشة")]
    [InlineData("ابحثيلي عن مايك وذكريني بكرا بالموعد")]    // two things: the model plans them
    [InlineData("شو هو هيرمز؟")]
    [InlineData("ليش هيرمز ما بحث؟")]
    // review: his own things never leave by a guess
    [InlineData("دوريلي على صورة ماما")]
    [InlineData("دوريلي على عقد الإيجار")]
    [InlineData("شوفيلي شو عندي مواعيد بكرا")]
    [InlineData("شوفيلي شو كتبت بملاحظاتي")]
    [InlineData("شوفيلي شو صار معك اليوم")]
    [InlineData("ابحثيلي بالمستندات عن العقد")]
    [InlineData("ابحثيلي بذاكرتك شو حكينا مبارح")]
    [InlineData("ابحثيلي بملفاتي عن العقد")]
    [InlineData("ابحثيلي شو في عالشاشة")]
    // no subject, or one only the conversation knows
    [InlineData("ابحثيلي")]
    [InlineData("ابحثيلي عن")]
    [InlineData("فيكي تبحثيلي؟")]
    [InlineData("بدي بحث")]
    [InlineData("بدي بحث موثّق بهيرمز")]
    [InlineData("ابحثيلي عنه")]
    [InlineData("ابحثيلي عن هاد")]
    // not a new research job
    [InlineData("اسألي هيرمز إذا خلص")]
    [InlineData("اسألي هيرمز وين صار البحث")]
    [InlineData("research is boring")]
    [InlineData("اعمليلي بحث عن الفراعنة للمدرسة")]
    [InlineData("بدي بحث عن الفراعنة واكتبيه بصفحتين")]
    [InlineData("ابحثيلي عن مايك وبعدين ذكريني بالموعد")]
    [InlineData("ابحثيلي عن مايك وشغليلي موسيقى")]
    public async Task NotPlainResearch_StaysWithTheModel(string line)
    {
        await Run(line);
        Assert.Single(_llm.Requests);
        Assert.Empty(_tools.Calls);
    }

    [Fact]
    public async Task ResearchNotOffered_StaysWithTheModel()
    {
        await Run("ابحثيلي عن أحسن مايك", tools: new FakeTools { Announced = [] });
        Assert.Single(_llm.Requests);
    }

    [Theory]
    [InlineData("initiative")]
    [InlineData("draft")]
    [InlineData("reflect")]
    public async Task OnlyHisOwnLines(string source)
    {
        await Run("ابحثيلي عن أحسن مايك", source);
        Assert.Single(_llm.Requests);
        Assert.Empty(_tools.Calls);
    }

    [Fact]
    public async Task Distress_ComesFirst()
    {
        await Run("ابحثيلي عن CUE");
        Assert.Empty(_tools.Calls);
        Assert.StartsWith("الرد الثابت", _io.Final.Text);
    }

    [Theory]
    [InlineData("قديش الساعة وإيمتى الصلاة الجاية؟", "الساعة 15:10، والعصر بعد 20 د")]
    [InlineData("سحر قديش الساعة هلق؟", "الساعة 15:10")]
    [InlineData("إيمتى الصلاة الجاية؟", "العصر بعد 20 د")]
    [InlineData("قديش باقي للأذان؟", "العصر بعد 20 د")]
    [InlineData("إيمتا الصلاة الجاية؟", "العصر بعد 20 د")]
    [InlineData("سحورة قديش الساعة؟", "الساعة 15:10")]
    [InlineData("أديه الساعة؟", "الساعة 15:10")]
    [InlineData("كم الساعة الآن؟", "الساعة 15:10")]
    public async Task Clock_AnsweredByCode_NoPageNoQuestion(string line, string answer)
    {
        await Run(line);
        Assert.Empty(_llm.Requests);
        Assert.DoesNotContain(_io.Of("call"), c => c.Tool == "prayer.open");
        Assert.Equal(answer, _io.Final.Text);
    }

    [Fact]
    public async Task Clock_NoCityOrANo_StillTellsTheTime()
    {
        _io.Engine = c => new MindMsg { T = "tool-result", Id = c.Id, Call = c.Call, Ok = false, Error = "asked-no", Text = ToolTemplates.AskedNo };
        await Run("قديش الساعة وإيمتى الصلاة؟");
        Assert.Equal("الساعة 15:10. ما وافقت، تمام.", _io.Final.Text);
    }

    [Theory]
    [InlineData("افتحي أوقات الصلاة")]
    [InlineData("إيمتى صلاة العيد؟")]
    [InlineData("قديش الساعة بدبي؟")]
    [InlineData("قديش الساعة وذكريني بالدوا")]
    [InlineData("الساعة")]
    [InlineData("هلق")]
    [InlineData("قديش ضل الوقت؟")]
    [InlineData("شو الصلاة؟")]
    [InlineData("كم صلاة باقي؟")]
    public async Task NotAPlainClockQuestion_StaysWithTheModel(string line)
    {
        await Run(line);
        Assert.Single(_llm.Requests);
    }

    /// <summary>Bug 3, the model's own path: his «لا» to one action never erases what a read already found.</summary>
    [Fact]
    public async Task ANo_KeepsWhatWasRead()
    {
        _io.Engine = c => c.Tool == "prayer.open"
            ? new MindMsg { T = "tool-result", Id = c.Id, Call = c.Call, Ok = false, Error = "asked-no", Text = ToolTemplates.AskedNo }
            : new MindMsg { T = "tool-result", Id = c.Id, Call = c.Call, Ok = true, Text = "العصر بعد 20 د" };
        _llm.Reply(Decision("""[{"tool":"prayer.next","args":{},"why":"طلب"},{"tool":"prayer.open","args":{},"why":"طلب"}]""", say: "تفضّل"));
        await Run("خبريني عن صلاة اليوم بالتفصيل");
        Assert.Contains("العصر بعد 20 د", _io.Final.Text);
        Assert.Contains("ما وافقت", _io.Final.Text);
    }

    [Theory]
    [InlineData("بدي بحث موثّق بهيرمز عن أحسن مايك", true, "research")]
    [InlineData("ممكن تبحثيلي عن أحسن مايك", true, "research")]
    [InlineData("اسألي هيرمز عن أحسن مايك", true, "research")]
    [InlineData("قديش الساعة؟", false, "clock")]
    [InlineData("بدي ابحث عن شغل", true, "chat")]
    public void Router_KnowsThem(string line, bool offered, string reason) =>
        Assert.Equal(reason, BrainRouter.Decide(new RouteInput("chat", true, "online", false, true, line, true) { ResearchOffered = offered }).Reason);

    [Fact]
    public void OnlineRules_NeverPromiseWhatTheyCannotDo()
    {
        Assert.Contains("ولا توعديه بشي رح تعمليه بعدين", OnlinePrompt.Rules);
        Assert.Contains("[[do]]", OnlinePrompt.Rules);   // it hands the request over instead of telling him how to write it
    }

    /// <summary>Live bugs 5 and 6: «كتبتي؟» is answered «كتبت», and who «أنا»/«إنت» are, by example in both prompts.</summary>
    [Fact]
    public void BothPrompts_ShowWhoIsSpeaking()
    {
        Assert.Contains("«كتبتي شي اليوم؟» → «كتبت", OnlinePrompt.Rules);
        Assert.Contains("«أنا تعبان» → «إنت تعبان", OnlinePrompt.Rules);
        Assert.Contains("«نمتي منيح؟» → ", PromptBuilder.Prefix("", ToolCatalog.All));
    }
}
