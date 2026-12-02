using System.Text.Json;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Tests.Mind.Tools;

/// <summary>0.27 (owner: «ليش كل ما بدها تعمل تشغلة بتسألني»): his own line is the permission for what he can undo in a second;
/// what sends words out asks once; the question says what will happen.</summary>
public sealed class FewerAsksTests
{
    private static ToolCall Call(string tool, string args = "{}") => new(tool, JsonDocument.Parse(args).RootElement.Clone());
    private static AutonomyDecision Set(string key, string value, bool tainted = false) =>
        MindParts.Policy().Decide(ToolCatalog.Get("settings.set")!, Call("settings.set", $$"""{"key":"{{key}}","value":{{value}}}"""), ActionClass.B, ActSource.User,
            new AutonomyContext(Tainted: tainted));

    [Theory]
    [InlineData("language", "\"english\"", Verdict.Act)]
    [InlineData("menuShortcut", "\"x\"", Verdict.Act)]
    [InlineData("prayerReminderOn", "false", Verdict.Act)]
    [InlineData("quranReciter", "\"x\"", Verdict.Act)]
    [InlineData("userName", "\"تعبان\"", Verdict.Ask)]    // «أنا تعبان» is not a new name
    [InlineData("userGender", "\"female\"", Verdict.Ask)]
    [InlineData("weatherEnabled", "true", Verdict.Ask)]      // sends his city's place out
    [InlineData("awarenessEnabled", "true", Verdict.Ask)]    // she reads his window titles
    [InlineData("weatherEnabled", "\"true\"", Verdict.Ask)]
    [InlineData("awarenessEnabled", "1", Verdict.Ask)]
    [InlineData("weatherEnabled", "false", Verdict.Act)]
    [InlineData("awarenessEnabled", "\"false\"", Verdict.Act)]
    public void HisSetting_AsksOnlyToOpenUp(string key, string value, Verdict want) => Assert.Equal(want, Set(key, value).Verdict);

    [Fact]
    public void Tainted_SettingStillAsks() => Assert.Equal(new AutonomyDecision(Verdict.Ask, "tainted"), Set("language", "\"english\"", tainted: true));

    [Theory]
    [InlineData("timer.cancel", ActSource.User, false)]
    [InlineData("timer.cancel", ActSource.Self, true)]
    [InlineData("timer.start", ActSource.User, true)]        // it would lose the one running
    [InlineData("timer.start", ActSource.Self, true)]
    [InlineData("note.save", ActSource.Self, false)]
    public void HisRunningTimer(string tool, ActSource source, bool asks) => Assert.Equal(asks, AutonomyPolicy.AsksOverHisTimer(tool, source));

    [Fact]
    public void MediaYes_IsRemembered_OnlyFromHisOwnCleanLine()
    {
        Assert.True(ToolGrants.Remember(MediaTools.Image, link: false, tainted: false));
        Assert.True(ToolGrants.Remember(MediaTools.Voice, link: false, tainted: false));
        Assert.False(ToolGrants.Remember(MediaTools.Image, link: true, tainted: false));
        Assert.False(ToolGrants.Remember(MediaTools.Image, link: false, tainted: true));
        Assert.False(ToolGrants.Remember(new ToolSpec("mcp.a.b", "", [], ActionClass.B, Source: ToolSource.Mcp), link: false, tainted: false));
        Assert.Contains("«الأدوات»", ToolTemplates.AskOnce);
    }

    [Fact]
    public void ResearchAsk_SaysWhatLeaves_InArabic()
    {
        var q = ToolTemplates.Ask(ResearchTool.Spec, Call("research.start", """{"question":"أحسن مايك","minutes":10}"""));
        Assert.Contains("هيرمز", q);
        Assert.Contains("أحسن مايك", q);
        Assert.Contains("12", q);
        Assert.Contains("محادثتك", q);
        Assert.DoesNotContain("research", q);
        Assert.DoesNotContain("question", q);
        Assert.DoesNotContain("؟ …", q);
    }

    [Fact]
    public void ResearchAsk_CleansAndCutsHisWords()
    {
        var q = ToolTemplates.Ask(ResearchTool.Spec, Call("research.start", JsonSerializer.Serialize(new { question = "a\n‮b" + new string('x', 400) })));
        Assert.Equal(2, q.Split('\n').Length);
        Assert.DoesNotContain('‮', q);
        Assert.True(q.Length < 300);
    }

    [Theory]
    [InlineData("prayer.next")]
    [InlineData("music.now")]
    [InlineData("weather.now")]
    [InlineData("claude.status")]
    [InlineData("app.list")]
    [InlineData("file.find")]
    [InlineData("clipboard.read")]
    [InlineData("system.battery")]
    [InlineData("system.network")]
    [InlineData("web.search")]
    [InlineData("app.open")]
    public void Question_NamesTheThing(string tool)
    {
        var q = ToolTemplates.Question(Call(tool, """{"name":"Chrome","query":"قهوة"}"""));
        Assert.EndsWith("؟", q.Split('\n')[0]);
        Assert.DoesNotContain("شفت", q);
        Assert.DoesNotContain("بعمل هيك", q);
    }

    [Fact]
    public void Question_EveryToolSheHas_IsPlain()
    {
        foreach (var t in ToolCatalog.All) Assert.DoesNotContain("(شفت)", ToolTemplates.Question(Call(t.Name)));
    }
}
