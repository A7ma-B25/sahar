using Sahar.Core.Mind.Runtime;
using Sahar.Core.Chat;
using Sahar.Core.Mind.Online;

namespace Sahar.Core.Tests.Mind.Online;

/// <summary>2ج spec §5.5: settings and safety choose the brain; the brain chooses the tool. The word lists no longer route.</summary>
public sealed class SmartRouteTests
{
    private static RouteInput In(string line, string source = "chat", bool window = true, string? toggle = "online", bool localOnly = false,
        bool consent = true, bool any = true, bool distress = false, bool hisFile = false) =>
        new(source, window, toggle, localOnly, consent, line, any, distress) { HisFile = hisFile };

    [Theory]
    [InlineData("شغّلي مؤقت 5 دقايق")]
    [InlineData("قديش الساعة؟")]
    [InlineData("ارسميلي قمر")]
    [InlineData("ابحثيلي عن أسعار الذهب")]
    [InlineData("اسكتي شوي")]
    public void Router_ActionWords_GoOnline(string line) => Assert.Equal((BrainChoice.Online, "chat"), BrainRouter.Decide(In(line)));

    [Fact]
    public void Router_ScreenWords_GoOnline() => Assert.Equal((BrainChoice.Online, "chat"), BrainRouter.Decide(In("شو الشاشة الأحسن للألعاب؟")));

    [Fact]
    public void Router_SettingsRowsUnchanged()
    {
        const string l = "شغّلي مؤقت 5 دقايق";
        Assert.Equal((BrainChoice.Local, "draft"), BrainRouter.Decide(In(l, source: "draft")));
        Assert.Equal((BrainChoice.Local, "background"), BrainRouter.Decide(In(l, source: "initiative")));
        Assert.Equal((BrainChoice.Local, "distress"), BrainRouter.Decide(In(l, distress: true)));
        Assert.Equal((BrainChoice.Local, "local-only"), BrainRouter.Decide(In(l, localOnly: true)));
        Assert.Equal((BrainChoice.Local, "no-consent"), BrainRouter.Decide(In(l, consent: false)));
        Assert.Equal((BrainChoice.Local, "card"), BrainRouter.Decide(In(l, window: false)));
        Assert.Equal((BrainChoice.Local, "toggle"), BrainRouter.Decide(In(l, toggle: "local")));
        Assert.Equal((BrainChoice.Local, "his-file"), BrainRouter.Decide(In(l, hisFile: true)));
        Assert.Equal((BrainChoice.Local, "no-provider"), BrainRouter.Decide(In(l, any: false)));
    }

    [Theory]
    [InlineData(ChatKind.Timer, false, true, false)]      // a brain is there: it decides
    [InlineData(ChatKind.Hush, false, true, false)]
    [InlineData(ChatKind.ScreenLook, false, true, true)]  // his call (09/12): the sure ask «شو عالشاشة؟» always looks
    [InlineData(ChatKind.Open, false, true, false)]
    [InlineData(ChatKind.Timer, false, false, true)]      // no brain at all: the small commands still work
    [InlineData(ChatKind.Hush, false, false, true)]
    [InlineData(ChatKind.Timer, true, false, false)]      // out of range: words, not a command
    [InlineData(ChatKind.Unknown, false, false, false)]
    [InlineData(ChatKind.Greeting, false, false, false)]
    [InlineData(ChatKind.FindStop, false, true, true)]    // stopping a running find is a button, not a choice
    public void FastPath_OnlyWithoutABrain(ChatKind kind, bool outOfRange, bool brain, bool fast) =>
        Assert.Equal(fast, ChatCommands.FastPath(kind, outOfRange, brain));

    // 12/12 laptop trial: Qwen failed the tool rows (19/30, chat-only) and «حطّيلي مؤقت 5 دقايق» went to it anyway: it said
    // «ما بقدر» and her parser never ran. A brain that cannot call tools cannot take a command.
    [Theory]
    [InlineData(true, ModelAbility.Tools, false, true)]
    [InlineData(true, ModelAbility.Unknown, false, true)]     // never judged: tools offered, it decides
    [InlineData(true, ModelAbility.ChatOnly, false, false)]   // chat-only: the parser runs the command
    [InlineData(true, ModelAbility.ChatOnly, true, true)]     // CI's script model always acts
    [InlineData(false, ModelAbility.Tools, false, false)]     // no brain
    [InlineData(true, null, false, true)]
    public void BrainActs_OnlyWithTools(bool ready, ModelAbility? ability, bool script, bool acts) =>
        Assert.Equal(acts, ChatCommands.BrainActs(ready, ability, script));

    [Fact]
    public void ChatOnlyBrain_TimerRunsOnTheFastPath() =>
        Assert.True(ChatCommands.FastPath(ChatKind.Timer, false, ChatCommands.BrainActs(true, ModelAbility.ChatOnly, false)));

    [Fact]
    public void Engine_FastPathAsksWhetherTheBrainActs()
    {
        var src = File.ReadAllText(Path.Combine(Tests.Mind.Hands.HandsTests.Repo(), "src", "Sahar.Engine", "Mind", "MindEngine.Chat.cs"));
        Assert.Contains("ChatCommands.FastPath(c.Kind, c.OutOfRange, ChatCommands.BrainActs(MindReady() || (_fromWindowNext && online), ActiveModel()?.Ability, Script is not null))", src);
    }

    // His call (09/12, «القواعد بتضل اختصار للأكيد بس»): only the sure screen asks are the shortcut; a question that
    // merely names a screen is the brain's.
    [Theory]
    [InlineData("شو عالشاشة؟", true)]
    [InlineData("شو شايفة؟", true)]
    [InlineData("شو الشاشة الأحسن للألعاب؟", false)]
    public void ScreenShortcut_SureAsksOnly(string line, bool look) =>
        Assert.Equal(look, ChatCommands.Parse(line).Kind == ChatKind.ScreenLook && ChatCommands.FastPath(ChatKind.ScreenLook, false, brain: true));
}
