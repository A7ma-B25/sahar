using System.Text.Json;
using Sahar.Core.Link;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Settings;
using static Sahar.Core.Tests.Mind.Turn.TurnRunnerTests;

namespace Sahar.Core.Tests.Link;

/// <summary>0.21 fresh review (opus): the fixes, each pinned here.</summary>
public sealed class LinkReviewTests
{
    private static JsonElement J(string s) => JsonDocument.Parse(s).RootElement.Clone();
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.FromHours(3));

    // ---- C1: the menu ----

    [Theory]
    [InlineData("ask-yes")] [InlineData("ask-no")] [InlineData("send")] [InlineData("chat")] [InlineData("fact")]
    [InlineData("note")] [InlineData("clipboard")] [InlineData("mic")] [InlineData("timer-custom")] [InlineData("dnd-off")]
    public void Menu_NeverAnswersOrSendsForHim(string id)
    {
        Assert.False(LinkMenu.IsAllowed(id));
        Assert.NotNull(LinkArgs.Check("sahar_menu", J($$"""{"item":"{{id}}"}""")));
    }

    [Fact]
    public void Menu_HerOwnItemsPass() => Assert.Null(LinkArgs.Check("sahar_menu", J("""{"item":"timer-15"}""")));

    // ---- I1, M2: link turns and his tools ----

    private static readonly ToolSpec Mcp = new("mcp.files.read", "x", [], ActionClass.B, Source: ToolSource.Mcp, ServerId: "s1", Grant: ToolGrant.Always);

    // Final review I4 (2ج spec §2: his page, screen, files, clipboard and day never reach an online model, even with his
    // yes): Claude is online, so a link turn never gets a tool that brings back his content.
    [Fact]
    public void LinkTurn_NoHisContentTools()
    {
        var his = ToolCatalog.All.Where(t => t.HisContent).ToList();
        Assert.Contains(his, t => t.Name == "page.read");
        Assert.Contains(his, t => t.Name == "clipboard.read");
        Assert.DoesNotContain(LinkTurns.Tools(ToolCatalog.All, link: true), t => t.HisContent);
        Assert.Equal(ToolCatalog.All.Count, LinkTurns.Tools(ToolCatalog.All, link: false).Count);
    }

    /// <summary>2د spec §2 (non-goal «طلب شغل من باب Claude»): Claude never sees a department run or the exam; research.start stays as it was.</summary>
    [Fact]
    public void LinkTurn_NoDepartmentTools()
    {
        IReadOnlyList<ToolSpec> all = [ResearchTool.Spec, DeptTools.For([Sahar.Core.Teams.StaffRegistry.Research])!, DeptTools.Exam, CoreTool.Spec];
        var tools = LinkTurns.Tools(all, link: true);
        Assert.DoesNotContain(tools, t => t.Name is DeptTools.Name or DeptTools.ExamName or CoreTool.Name);   // 26/12 «القلب»: the seven work for him only
        Assert.Contains(tools, t => t.Name == ResearchTool.Name);
        Assert.Equal(4, LinkTurns.Tools(all, link: false).Count);
    }

    [Fact]
    public void LinkTurn_NoMcp_MediaAlwaysAsks()
    {
        var tools = LinkTurns.Tools([Mcp, MediaTools.Image with { Grant = ToolGrant.Always }, MediaTools.Voice], link: true);
        Assert.DoesNotContain(tools, t => t.Source == ToolSource.Mcp);
        Assert.All(tools, t => Assert.Equal(ToolGrant.Ask, t.Grant));
        Assert.Equal(3, LinkTurns.Tools([Mcp, MediaTools.Image, MediaTools.Voice], link: false).Count);
    }

    [Fact]
    public void LinkTurn_HerActsBecomeAsks_McpRefused()
    {
        Assert.Equal(Verdict.Ask, LinkTurns.Decide(Verdict.Act, link: true, ToolSource.Builtin));
        Assert.Equal(Verdict.Ask, LinkTurns.Decide(Verdict.Act, link: true, ToolSource.Media));
        Assert.Equal(Verdict.Refuse, LinkTurns.Decide(Verdict.Act, link: true, ToolSource.Mcp));
        Assert.Equal(Verdict.Refuse, LinkTurns.Decide(Verdict.Ask, link: true, ToolSource.Mcp));
        Assert.Equal(Verdict.Act, LinkTurns.Decide(Verdict.Act, link: false, ToolSource.Mcp));
        // 24/12: under «محلي فقط» his own words are the leave for a research, never Claude's
        Assert.Equal(Verdict.Refuse, LinkTurns.Decide(Verdict.Act, link: true, ToolSource.Hermes, localOnly: true));
        Assert.Equal(Verdict.Ask, LinkTurns.Decide(Verdict.Act, link: true, ToolSource.Hermes, localOnly: false));
        Assert.Equal(Verdict.Act, LinkTurns.Decide(Verdict.Act, link: false, ToolSource.Hermes, localOnly: true));
    }

    [Fact]
    public async Task LinkTurn_PromptHasNoMcpTool_AddressesClaude()
    {
        var llm = new FakeLlm();
        llm.Reply(Decision(say: "أهلين"));
        var prompts = new AddressPrompts();
        var mind = new Tools(Mcp, MediaTools.Image);
        var hello = new MindMsg { T = "hello", Lang = "ar", Address = new MindAddress(Gender.Male, "سامر"), Tools = ToolCatalog.Core, Caps = new MindCaps(true, true, MindVoice.Complementary) };
        await new TurnRunner(llm, prompts, new FakeStore()) { MindTools = mind }.RunAsync(
            new MindMsg { T = "turn", Id = "t1", Source = "chat", Window = true, Link = true, Text = "أهلين" }, hello, new FakeIO(), default);
        Assert.DoesNotContain("mcp.files.read", llm.Requests[0].Messages[0].Content);
        Assert.Contains("image.make", llm.Requests[0].Messages[0].Content);
        Assert.Equal("Claude", prompts.Seen!.Name);
        Assert.Equal(Gender.Unknown, prompts.Seen.Gender);
    }

    [Fact]
    public async Task LinkTurn_NoMcpTool_EvenWhenTheEngineAnnouncedIt()
    {
        var llm = new FakeLlm();
        llm.Reply(Decision(say: "أهلين"));
        var hello = new MindMsg { T = "hello", Lang = "ar", Tools = [.. ToolCatalog.Core, Mcp], Caps = new MindCaps(true, true, MindVoice.Complementary) };
        await new TurnRunner(llm, new FakePrompts(), new FakeStore()) { MindTools = new Tools(Mcp) }.RunAsync(
            new MindMsg { T = "turn", Id = "t1", Source = "chat", Window = true, Link = true, Text = "أهلين" }, hello, new FakeIO(), default);
        Assert.DoesNotContain("mcp.files.read", llm.Requests[0].Messages[0].Content);
        var his = new FakeLlm();
        his.Reply(Decision(say: "أهلين"));
        await new TurnRunner(his, new FakePrompts(), new FakeStore()) { MindTools = new Tools(Mcp) }.RunAsync(
            new MindMsg { T = "turn", Id = "t2", Source = "chat", Window = true, Text = "أهلين" }, hello, new FakeIO(), default);
        Assert.Contains("mcp.files.read", his.Requests[0].Messages[0].Content);
    }

    [Fact]
    public async Task LinkTurn_ToolEventsNotHis()
    {
        var llm = new FakeLlm();
        llm.Reply(Decision("""[{"tool":"image.make","args":{"prompt_en":"a cat"},"why":"x"}]""", say: ""));
        var events = new ToolEvents();
        var io = new FakeIO { Engine = c => new MindMsg { T = "answer", Id = c.Id, Call = c.Call, Yes = true } };
        var hello = new MindMsg { T = "hello", Lang = "ar", Tools = ToolCatalog.Core, Caps = new MindCaps(true, true, MindVoice.Complementary) };
        await new TurnRunner(llm, new FakePrompts(), new FakeStore()) { MindTools = new Tools(MediaTools.Image), ToolEvents = events }.RunAsync(
            new MindMsg { T = "turn", Id = "t1", Source = "chat", Window = true, Link = true, Text = "ارسميلي قطة" }, hello, io, default);
        Assert.Equal("", events.Note());
    }

    [Fact]
    public void LinkTurn_NeverADraft()
    {
        Assert.False(LinkTurns.MayDraft(link: true, draftAsk: true));
        Assert.True(LinkTurns.MayDraft(link: false, draftAsk: true));
    }

    // ---- I4 ----

    [Fact]
    public void LinkChat_NeverOverHisConversationOrTurn()
    {
        Assert.True(LinkTurns.MayChat(windowOpen: false, windowOnLink: false, turnRunning: false));
        Assert.True(LinkTurns.MayChat(windowOpen: true, windowOnLink: true, turnRunning: false));
        Assert.False(LinkTurns.MayChat(windowOpen: true, windowOnLink: false, turnRunning: false));
        Assert.False(LinkTurns.MayChat(windowOpen: false, windowOnLink: false, turnRunning: true));
        Assert.DoesNotContain("أحمد", LinkWords.Busy);
    }

    /// <summary>UI find round 4: the door said «مشغولة» while her turn state read idle, and nothing said which check held it.
    /// The log names it (a code only); each check alone holds Claude's line.</summary>
    [Fact]
    public void LinkChat_Busy_NamesWhatHoldsIt()
    {
        Assert.Null(LinkTurns.Busy(windowOpen: false, windowOnLink: false, turnRunning: false, typing: false, chatAsk: false, cardAsk: false));
        Assert.Null(LinkTurns.Busy(windowOpen: true, windowOnLink: true, turnRunning: false, typing: false, chatAsk: false, cardAsk: false));
        Assert.Equal("window", LinkTurns.Busy(windowOpen: true, windowOnLink: false, turnRunning: false, typing: false, chatAsk: false, cardAsk: false));
        Assert.Equal("turn", LinkTurns.Busy(windowOpen: false, windowOnLink: false, turnRunning: true, typing: false, chatAsk: false, cardAsk: false));
        Assert.Equal("typing", LinkTurns.Busy(windowOpen: false, windowOnLink: false, turnRunning: false, typing: true, chatAsk: false, cardAsk: false));
        Assert.Equal("ask", LinkTurns.Busy(windowOpen: false, windowOnLink: false, turnRunning: false, typing: false, chatAsk: true, cardAsk: false));
        Assert.Equal("card", LinkTurns.Busy(windowOpen: false, windowOnLink: false, turnRunning: false, typing: false, chatAsk: false, cardAsk: true));
    }

    [Fact]
    public void ChatStore_HisOpenSkipsTheLinkConversation()
    {
        var store = new Sahar.Core.Chat.ChatStore(new Sahar.Core.Tests.Mind.Online.MemBox(), () => Now);
        var mine = store.Append(null, new(Now.AddMinutes(-5), Sahar.Core.Chat.ChatWho.Me, Sahar.Core.Chat.ChatLine.Text, "كيفك"));
        store.Append(Sahar.Core.Chat.ChatStore.LinkId, new(Now, Sahar.Core.Chat.ChatWho.Me, Sahar.Core.Chat.ChatLine.Text, "أهلين من Claude"));
        Assert.Equal(mine, store.LastOwn()?.Id);
    }

    // ---- I5, I6, M5: what may be photographed ----

    [Theory]
    [InlineData("tools")] [InlineData("sahar")] [InlineData("prayer")] [InlineData("you")] [InlineData("today")] [InlineData("journal")] [InlineData("jobs")] [InlineData("skills")]   // 0.26: her diary is hers; 0.27: «شغلي» shows his questions
    public void PrivatePages_NeitherOpenedNorPhotographed(string page)
    {
        Assert.False(LinkPages.IsAllowed(page));
        Assert.NotNull(LinkArgs.Check("sahar_open", J($$"""{"page":"{{page}}"}""")));
        Assert.Equal(LinkWords.Private, LinkScreens.Why("settings", true, false, false, false, false, page));
    }

    [Fact]
    public void Screens_UnknownPageIsNotOpen_NoCaptureRespected_ListNeverShot()
    {
        Assert.Equal(LinkWords.NotOpen, LinkScreens.Why("settings", true, false, false, false, false, null));
        Assert.Equal(LinkWords.Private, LinkScreens.Why("settings", true, false, false, false, false, "-"));   // drawing, or no answer
        Assert.Null(LinkScreens.Why("settings", true, false, false, false, false, "claude"));
        foreach (var s in new[] { "body", "menu", "chat", "settings" })
            Assert.Equal(LinkWords.NoCapture, LinkScreens.Why(s, capturable: false, false, true, true, true, "claude"));
        Assert.Equal(LinkWords.NotLinkChat, LinkScreens.Why("chat", true, false, false, chatOnLinkThread: false, chatOpen: true, null));
        Assert.Null(LinkScreens.Why("chat", true, false, false, chatOnLinkThread: true, chatOpen: true, null));
    }

    // ---- I8, M11: the level ----

    [Fact]
    public void Level_StrictestWins_FarDeadlineNotBelieved()
    {
        Assert.Equal(LinkLevel.Off, LinkLevels.Strictest(LinkLevel.Try, LinkLevel.Off));
        Assert.Equal(LinkLevel.See, LinkLevels.Strictest(LinkLevel.Try, LinkLevel.See));
        var far = new SaharSettings { LinkLevel = LinkLevel.Try, LinkTryUntil = Now.AddDays(30) };
        Assert.Equal(LinkLevel.See, LinkLevels.Effective(far, Now));
        Assert.NotNull(LinkLevels.FallBack(far, Now));
    }

    [Fact]
    public void Level_DiskReadWithoutSideEffects_ClosedWhenUnreadable()
    {
        var dir = Directory.CreateTempSubdirectory("sahar-peek-").FullName;
        try
        {
            var path = Path.Combine(dir, "settings.json");
            Assert.Equal(LinkLevel.Off, SettingsStore.Peek(path)!.LinkLevel);   // missing: defaults (closed)
            File.WriteAllText(path, """{"linkLevel":"See"}""");
            Assert.Equal(LinkLevel.See, SettingsStore.Peek(path)!.LinkLevel);
            File.WriteAllText(path, "{not json");
            Assert.Null(SettingsStore.Peek(path));
            Assert.Empty(Directory.GetFiles(dir, "*.bad*"));   // no copy kept, nothing remembered
        }
        finally { Directory.Delete(dir, true); }
    }

    // ---- I9 (0.20): voice checks ----

    [Fact]
    public void VoiceAutoCheck_StopsAfterTermsQuotaOrABadKey()
    {
        Assert.Null(MediaTools.NextCheck("terms", 0));
        Assert.Null(MediaTools.NextCheck("quota", 0));
        Assert.False(MediaTools.AutoCheckAllowed("voice", "terms", envChanged: true));
        Assert.False(MediaTools.AutoCheckAllowed("voice", "quota", envChanged: true));
        Assert.False(MediaTools.AutoCheckAllowed("voice", "key-bad", envChanged: false));
        Assert.True(MediaTools.AutoCheckAllowed("voice", "key-bad", envChanged: true));
        Assert.True(MediaTools.AutoCheckAllowed("voice", "network", envChanged: false));
        Assert.True(MediaTools.AutoCheckAllowed("image", "terms", envChanged: false));
    }

    [Fact]
    public void NetworkRecheck_AtMostEveryTenMinutes()
    {
        Assert.True(MediaTools.NetRecheckDue(null, Now));
        Assert.False(MediaTools.NetRecheckDue(Now.AddMinutes(-9), Now));
        Assert.True(MediaTools.NetRecheckDue(Now.AddMinutes(-10), Now));
    }

    [Fact]
    public void VoiceTerms_NeedsAnErrorThatSaysSo()
    {
        Assert.Equal("terms", MediaTools.VoiceCode(400, """{"error":{"message":"x","type":"invalid_request_error","code":"model_terms_required"}}"""));
        Assert.Equal("terms", MediaTools.VoiceCode(400, """{"error":{"message":"The model `m` requires terms acceptance","type":"invalid_request_error"}}"""));
        Assert.Equal("http-400", MediaTools.VoiceCode(400, """{"error":{"message":"input too long: see our terms","type":"invalid_request_error"}}"""));
        Assert.Equal("http-400", MediaTools.VoiceCode(400, "terms terms terms"));
    }

    // ---- I10 ----

    [Fact]
    public async Task Wire_SkipsAStaleReply()
    {
        var lines = LinkWire.Encode(new LinkReply(4, true, "late")) + "\n" + LinkWire.Encode(new LinkReply(5, true, "mine")) + "\n";
        var r = await LinkWire.ReadReplyAsync(new StringReader(lines), 5, default);
        Assert.Equal("mine", r!.Text);
        Assert.Null(await LinkWire.ReadReplyAsync(new StringReader(LinkWire.Encode(new LinkReply(4, true, "late")) + "\n"), 5, default));
    }

    [Fact]
    public void Presence_OneLinePerVisit()
    {
        var p = new LinkPresence();
        Assert.True(p.Connected());
        p.Left(Now.AddSeconds(1));
        Assert.False(p.Gone(Now.AddSeconds(20)));
        Assert.False(p.Connected());   // a reconnect within 30 s: no line
        p.Left(Now.AddSeconds(26));
        Assert.True(p.Gone(Now.AddSeconds(57)));          // gone 30 s: «طلع» once
        Assert.False(p.Gone(Now.AddSeconds(90)));
        Assert.True(p.Connected());
    }

    // ---- M6 ----

    [Theory]
    [InlineData("Goodbye")] [InlineData("StartupEntry")] [InlineData("21")] [InlineData("Drag")] [InlineData("dance")]
    public void Motion_OnlyHerPlayMoves(string name) => Assert.NotNull(LinkArgs.Check("sahar_motion", J($$"""{"name":"{{name}}"}""")));

    [Fact]
    public void Motion_AndExpression_FromTheShowcase()
    {
        Assert.Null(LinkArgs.Check("sahar_motion", J("""{"name":"Dance"}""")));
        Assert.Null(LinkArgs.Check("sahar_expression", J("""{"name":"celebrate"}""")));
        Assert.NotNull(LinkArgs.Check("sahar_expression", J("""{"name":"idle2"}""")));
    }

    // ---- M1 ----

    [Fact]
    public void Link_TrustsOnlyTheEngineBesideIt()
    {
        var dir = Path.Combine(Path.GetTempPath(), "SaharApp");
        Assert.True(LinkTrust.Server(Path.Combine(dir, "Sahar.Engine.exe"), dir, null));
        Assert.True(LinkTrust.Server(Path.Combine(dir, "sahar.engine.EXE"), dir + Path.DirectorySeparatorChar, null));
        Assert.False(LinkTrust.Server(Path.Combine(dir, "Other.exe"), dir, null));
        Assert.False(LinkTrust.Server(Path.Combine(Path.GetTempPath(), "Elsewhere", "Sahar.Engine.exe"), dir, null));
        Assert.False(LinkTrust.Server(null, dir, null));
    }

    private sealed class AddressPrompts : IPromptParts
    {
        private readonly FakePrompts _p = new();
        public MindAddress? Seen;
        public string Persona(MindVoice voice, MindAddress address) { Seen = address; return "PERSONA"; }
        public string PersonalBlock(string line, int maxTokens) => _p.PersonalBlock(line, maxTokens);
        public DistressReply? Distress(string line) => _p.Distress(line);
        public Sensitivity Sensitive(string text, Sensitivity tagged) => _p.Sensitive(text, tagged);
    }

    private sealed class Tools(params ToolSpec[] specs) : IMindTools
    {
        public IReadOnlyList<ToolSpec> Announced => specs;
        public Task<MindToolResult> RunAsync(ToolCall call, Action<string> progress, CancellationToken ct) =>
            Task.FromResult(new MindToolResult(true, "image", ToolTemplates.MindDone(MediaTools.Image), File: "sahar-image-20261129-120000.jpg"));
    }
}
