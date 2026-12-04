using Sahar.Core.Mind;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Learn;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Reach;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Settings;
using static Sahar.Core.Tests.Mind.Turn.TurnRunnerTests;

namespace Sahar.Core.Tests.Mind.Reach;

/// <summary>0.30 Task 3: a line of his from outside is a turn with almost no hands.</summary>
public class OutsideTurnTests
{
    private static readonly ToolSpec Mcp = new("mcp.files.read", "x", [], ActionClass.B, Source: ToolSource.Mcp, ServerId: "s1", Grant: ToolGrant.Always);
    private sealed class Extra(params ToolSpec[] tools) : IMindTools
    {
        public IReadOnlyList<ToolSpec> Announced => tools;
        public Task<MindToolResult> RunAsync(ToolCall call, Action<string> progress, CancellationToken ct) => throw new InvalidOperationException();
    }

    private static MindMsg Line(string text = "مرحبا", bool? outside = true) => new() { T = "turn", Id = "o1", Source = "chat", Outside = outside, Text = text };
    private static MindMsg Hello => new() { T = "hello", Lang = "ar", Tools = ToolCatalog.Core, Caps = new MindCaps(true, true, MindVoice.Complementary) };

    [Fact]
    public async Task OnlyTheFewTools_AreInFrontOfHer()
    {
        var llm = new FakeLlm();
        llm.Reply(Decision(say: "أهلين"));
        await new TurnRunner(llm, new FakePrompts(), new FakeStore()) { MindTools = new Extra(Mcp, MediaTools.Image) }.RunAsync(Line(), Hello, new FakeIO(), default);
        var seen = llm.Requests[0].Messages[0].Content;
        Assert.Contains("reminder.set", seen);
        foreach (var t in new[] { "mcp.files.read", "image.make", "music.control", "sleep.hide", "shelf.add" }) Assert.DoesNotContain(t, seen);
    }

    [Fact]
    public async Task HisOwnLineOnTheLaptop_HasThemAll()
    {
        var llm = new FakeLlm();
        llm.Reply(Decision(say: "أهلين"));
        await new TurnRunner(llm, new FakePrompts(), new FakeStore()) { MindTools = new Extra(Mcp) }.RunAsync(Line(outside: null), Hello, new FakeIO(), default);
        Assert.Contains("music.control", llm.Requests[0].Messages[0].Content);
        Assert.Contains("mcp.files.read", llm.Requests[0].Messages[0].Content);
    }

    [Fact]
    public async Task ACallItHasNot_NeverLeaves()
    {
        var llm = new FakeLlm();
        llm.Reply(Decision("""[{"tool":"music.control","args":{"op":"pause"},"why":"x"}]""", say: "وقفت الموسيقى"));
        var io = new FakeIO();
        await new TurnRunner(llm, new FakePrompts(), new FakeStore()).RunAsync(Line("وقفي الموسيقى شوي لو سمحتي"), Hello, io, default);
        Assert.Empty(io.Of("call"));
        Assert.DoesNotContain("وقفت الموسيقى", io.Final.Text);
    }

    [Fact]
    public async Task TheSkillsAndTheLibrary_StayHome()
    {
        var llm = new FakeLlm();
        llm.Reply(Decision(say: "أهلين"));
        var skill = Skill.Start("تصدير", "", SkillOrigin.Taught, ["خطوة سرية"], [], true);
        await new TurnRunner(llm, new FakePrompts(), new FakeStore()) { Skill = skill, KnownSkill = skill }.RunAsync(Line(), Hello, new FakeIO(), default);
        Assert.DoesNotContain("خطوة سرية", string.Join('\n', llm.Requests[0].Messages.Select(m => m.Content)));
    }

    [Theory]   // review M6, M7: nothing from outside becomes a skill of hers or a memory
    [InlineData(true)]
    [InlineData(null)]
    public async Task NothingIsLearnedFromOutside(bool? outside)
    {
        var llm = new FakeLlm();
        llm.Reply("""{"actions":[{"tool":"note.save","args":{"text":"خبز"},"why":"x"}],"next":"done","say":"حفظتها","mood":null,"remember":[{"kind":"Fact","text":"بحب الخبز","sensitivity":"Normal"}]}""");
        var io = new FakeIO();
        int tried = 0;
        await new TurnRunner(llm, new FakePrompts(), new FakeStore()) { Tried = (_, _) => { tried++; return null; } }.RunAsync(Line("سجلي إني بدي خبز", outside), Hello, io, default);
        Assert.Equal(outside is null ? 1 : 0, tried);
        Assert.Equal(outside is null ? 1 : 0, io.Of("propose").Count());
    }

    [Fact]
    public void TheWire_CarriesTheOutsideLines()
    {
        Assert.True(MindWire.Decode(MindWire.Encode(new MindMsg { T = "turn", Id = "a", Outside = true }))!.Outside);
        Assert.Contains("outside", MindTypes.ToEngine);
        Assert.Contains("outside-said", MindTypes.ToMind);
        Assert.Contains("reach", MindTypes.ToMind);
        Assert.Contains("reach-status", MindTypes.ToEngine);
    }

    [Theory]
    [InlineData("reminder.set", Verdict.Act, Verdict.Act)]
    [InlineData("reminder.set", Verdict.Ask, Verdict.Refuse)]   // nothing asks him from outside
    [InlineData("web.open", Verdict.Act, Verdict.Refuse)]
    [InlineData("shelf.clear", Verdict.Ask, Verdict.Refuse)]
    [InlineData("note.save", Verdict.Refuse, Verdict.Refuse)]
    public void TheEngineGuards_WhateverTheMindSent(string tool, Verdict v, Verdict want) => Assert.Equal(want, OutsideDoor.Guard(tool, v));

    [Fact]
    public void ReachIsOff_UntilHeTurnsItOn_AndTurnsWithHermes()
    {
        Assert.False(new SaharSettings().ReachEnabled);
        Assert.False(new SaharSettings { ReachEnabled = true, HermesEnabled = false }.ReachOn());
        Assert.False(new SaharSettings { ReachEnabled = true }.ReachOn());   // review I4: her brain off closes the door too
        Assert.True(new SaharSettings { ReachEnabled = true, MindEnabled = true }.ReachOn());
        // 0.32: «محلي فقط» closes it, with her own web pages allowed or not
        Assert.False(new SaharSettings { ReachEnabled = true, MindEnabled = true, MindLocalOnly = true }.ReachOn());
        Assert.False(new SaharSettings { ReachEnabled = true, MindEnabled = true, MindLocalOnly = true, MindWebUnderLocalOnly = true }.ReachOn());
        Assert.Contains("hermes", SettingsChanges.Between(new SaharSettings(), new SaharSettings { ReachEnabled = true }));
    }
}
