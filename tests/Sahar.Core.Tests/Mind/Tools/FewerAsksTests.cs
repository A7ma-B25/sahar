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

    private static AutonomyDecision Said(string tool, string args, string? line, bool tainted = false)
    {
        var call = Call(tool, args);
        var cls = MindParts.ToolRegistry(ToolCatalog.All).ClassOf(call);
        return MindParts.Policy().Decide(ToolCatalog.Get(tool)!, call, cls, ActSource.User, new AutonomyContext(Tainted: tainted, Line: line));
    }

    /// <summary>Owner, 2026-12-03 («طالما انا عم اسئلها ليش بدها اذن»): the thing is in his own words, so she does it.</summary>
    [Theory]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "سكّري كروم")]
    [InlineData("app.close", """{"app":"chrome"}""", "فيكي تسكريلي كروم لو سمحتي")]
    [InlineData("app.close", """{"app":"Spotify"}""", "close spotify")]
    [InlineData("text.type", """{"app":"وورد","text":"مرحبا"}""", "اكتبي مرحبا بالوورد")]
    [InlineData("downloads.tidy", "{}", "رتبيلي التنزيلات")]
    [InlineData("system.lock", "{}", "اقفلي الجهاز")]
    [InlineData("system.sleep", "{}", "نيمي اللابتوب")]
    [InlineData("system.sleep", "{}", "حطي الجهاز بوضع النوم")]
    [InlineData("shelf.clear", "{}", "فضي رفك")]
    [InlineData("settings.set", """{"key":"userName","value":"أبو علي"}""", "ناديني أبو علي")]
    [InlineData("settings.set", """{"key":"weatherEnabled","value":true}""", "شغلي الطقس")]
    public void HisWordsNameIt_SheActs(string tool, string args, string line) => Assert.Equal(new AutonomyDecision(Verdict.Act), Said(tool, args, line));

    /// <summary>The same words with another meaning, a «no», a question, the past, or another app: she guessed, so she asks.</summary>
    [Theory]
    [InlineData("app.close", """{"app":"Google Chrome"}""", null)]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "لا تسكري كروم")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "ما تسكري كروم هلق")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "ليش بتسكري كروم")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "كيف بسكر كروم")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "إذا خلصت سكري كروم")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "سكرت كروم من شوي")]
    [InlineData("app.close", """{"app":"Word"}""", "سكري كروم")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "بدي سكر بالقهوة")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "don't close chrome")]
    [InlineData("text.type", """{"app":"Word","text":"مرحبا"}""", "اكتبيلي رسالة لأمي")]
    [InlineData("text.type", """{"app":"Word","text":"a\nb"}""", "اكتبي هالسطرين بالوورد")]
    [InlineData("downloads.tidy", "{}", "رتبي غرفتك")]
    [InlineData("downloads.tidy", "{}", "التنزيلات صارت كتير")]
    [InlineData("system.lock", "{}", "اقفلي الموضوع")]
    [InlineData("system.sleep", "{}", "رح نام")]
    [InlineData("system.sleep", "{}", "ما عم يجيني نوم من هالجهاز")]
    [InlineData("shelf.clear", "{}", "فضيلي وقتك")]
    [InlineData("settings.set", """{"key":"userName","value":"تعبان"}""", "أنا تعبان")]
    [InlineData("settings.set", """{"key":"userName","value":"أحمد"}""", "شو اسمي؟")]
    [InlineData("settings.set", """{"key":"userGender","value":"female"}""", "ناديني بنت")]
    [InlineData("settings.set", """{"key":"weatherEnabled","value":true}""", "شو الطقس اليوم")]
    [InlineData("settings.set", """{"key":"awarenessEnabled","value":true}""", "شغلي الطقس")]
    public void HisWordsDoNot_SheAsks(string tool, string args, string? line) => Assert.Equal(new AutonomyDecision(Verdict.Ask, "b-class"), Said(tool, args, line));

    /// <summary>Review, 2026-12-03: lines the first rule (a word anywhere) acted on. Every word of the line must be part of
    /// the request; one word more and she asks.</summary>
    [Theory]
    [InlineData("system.lock", """{}""", "اقفلي الجهاز بعد ربع ساعة")]
    [InlineData("system.sleep", """{}""", "نيمي جهازي الساعة 12")]
    [InlineData("downloads.tidy", """{}""", "بكرا رتبي التنزيلات")]
    [InlineData("system.lock", """{}""", "بعدين اقفلي الجهاز")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "بس تخلصي سكري كروم")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "مابدي تسكري كروم")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "بلاش تسكري كروم")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "اوعي تسكري كروم")]
    [InlineData("system.lock", """{}""", "لاتقفلي الجهاز")]
    [InlineData("system.lock", """{}""", "ماتقفلي جهازي")]
    [InlineData("system.sleep", """{}""", "مش لازم تنيمي الجهاز")]
    [InlineData("system.lock", """{}""", "بطلي تقفلي الجهاز")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "بدون تسكري كروم")]
    [InlineData("system.lock", """{}""", "بتعرفي تقفلي الجهاز؟")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "بتسكري كروم؟")]
    [InlineData("system.sleep", """{}""", "بدك تنيمي الجهاز؟")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "سكري كروم؟")]
    [InlineData("system.lock", """{}""", "أبوي قال اقفل الجهاز")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "صاحبتي قالتلي سكري كروم")]
    [InlineData("system.lock", """{}""", "شفت رسالة مكتوب فيها اقفلي جهازي")]
    [InlineData("settings.set", """{"key":"userName","value":"سامر"}""", "اخوي بيقول اسمي سامر")]
    [InlineData("system.lock", """{}""", "أبوي قال، اقفل الجهاز")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "كتبلي «سكري كروم»")]
    [InlineData("system.lock", """{}""", "نسيت اقفل جهازي")]
    [InlineData("system.lock", """{}""", "الجهاز اقفل لحاله")]
    [InlineData("downloads.tidy", """{}""", "اخوي رتب التنزيلات")]
    [InlineData("system.lock", """{}""", "رح اقفل جهازي وانام")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "كروم اغلق لحاله")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "سكر كروم لحاله")]
    [InlineData("text.type", """{"app":"Word","text":"مرحبا"}""", "عم اكتب بحث عن السكري بالوورد")]
    [InlineData("settings.set", """{"key":"weatherEnabled","value":true}""", "الطقس فعليا بارد")]
    [InlineData("settings.set", """{"key":"weatherEnabled","value":true}""", "شغلي كتير والطقس حلو")]
    [InlineData("system.sleep", """{}""", "الحاسوب ببطء بعد النوم")]
    [InlineData("text.type", """{"app":"Word","text":"مرحبا"}""", "اكتبيلي قصيدة عن الورد")]
    [InlineData("system.lock", """{}""", "اقفلي جهاز اختي")]
    [InlineData("system.lock", """{}""", "اقفلي شاشة الموبايل")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "سكري ديسكورد وخلي كروم مفتوح")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "سكري ديسكورد وافتحي كروم")]
    [InlineData("system.lock", """{}""", "اقفلي الباب وشغلي الكمبيوتر")]
    [InlineData("downloads.tidy", """{}""", "رتبي المكتب وشوفي التنزيلات")]
    [InlineData("text.type", """{"app":"Word","text":"مرحبا"}""", "اكتبي بالوورد")]
    [InlineData("text.type", """{"app":"Word","text":"مرحبا"}""", "اكتبي اهلا بالوورد")]
    [InlineData("text.type", """{"app":"Word","text":"a\tb"}""", "اكتبي a\tb بالوورد")]
    [InlineData("settings.set", """{"key":"userName","value":"سامر"}""", "ناديني أبو علي")]
    [InlineData("system.lock", """{}""", "يلا باي\nاقفلي الجهاز")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "إذا خلصت، سكري كروم")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "لا، سكري كروم")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "ذكريني بكرا وسكري كروم")]
    [InlineData("text.type", """{"app":"Word","text":"مرحبا"}""", "اكتبي مرحبا بالوورد وسكري كروم")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "اكتبي مرحبا بالوورد وسكري كروم")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "افتحي ديسكورد بس تصير الساعة خمسة وسكري كروم")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "فيكي تسكري كروم ولا لا؟")]
    public void OneWordMore_SheAsks(string tool, string args, string line) => Assert.Equal(new AutonomyDecision(Verdict.Ask, "b-class"), Said(tool, args, line));

    [Theory]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "سحر سكريلي كروم هلق")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "لو سمحتي سكري برنامج كروم")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "ممكن تسكري كروم؟")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "تمام، سكري كروم")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "افتحي ديسكورد وسكري كروم")]
    [InlineData("app.close", """{"app":"Discord"}""", "سكري كروم وسكري ديسكورد")]
    [InlineData("app.close", """{"app":"Google Chrome"}""", "could you close chrome please")]
    [InlineData("system.lock", """{}""", "يا سحر اقفليلي اللابتوب هلأ")]
    [InlineData("system.lock", """{}""", "lock my pc")]
    [InlineData("downloads.tidy", """{}""", "رتبي ملفات التنزيلات")]
    [InlineData("settings.set", """{"key":"weatherEnabled","value":true}""", "فعلي الطقس يا سحر")]
    [InlineData("text.type", """{"app":"Word","text":"مرحبا"}""", "اكتبي بالوورد مرحبا")]
    [InlineData("text.type", """{"app":"Notepad","text":"شو الأخبار"}""", "اكتبيلي «شو الأخبار» بالمفكرة")]
    [InlineData("settings.set", """{"key":"userName","value":"أبو علي"}""", "سميني أبو علي")]
    public void PoliteOrTwoRequests_SheActs(string tool, string args, string line) => Assert.Equal(new AutonomyDecision(Verdict.Act), Said(tool, args, line));

    [Fact]
    public void Tainted_AsksEvenWhenHisWordsNameIt() => Assert.Equal(new AutonomyDecision(Verdict.Ask, "tainted"), Said("app.close", """{"app":"chrome"}""", "سكري كروم", tainted: true));

    [Fact]
    public void Self_NeverBorrowsHisWords() => Assert.Equal(Verdict.Refuse, MindParts.Policy().Decide(ToolCatalog.Get("app.close")!, Call("app.close", """{"app":"chrome"}"""),
        ActionClass.B, ActSource.Self, new AutonomyContext(Line: "سكري كروم")).Verdict);

    /// <summary>Opening a link that is not his own stays a question, whatever the line says (the engine makes it class B).</summary>
    [Fact]
    public void ForeignLink_StillAsks() => Assert.Equal(Verdict.Ask, MindParts.Policy().Decide(ToolCatalog.Get("web.open")!, Call("web.open", """{"url":"https://a.test/"}"""),
        ActionClass.B, ActSource.User, new AutonomyContext(Line: "افتحي الرابط")).Verdict);

    [Fact]
    public void Tainted_SettingStillAsks() => Assert.Equal(new AutonomyDecision(Verdict.Ask, "tainted"), Set("language", "\"english\"", tainted: true));

    [Theory]
    [InlineData("timer.cancel", ActSource.User, false)]
    [InlineData("timer.cancel", ActSource.Self, true)]
    [InlineData("timer.start", ActSource.User, false)]       // his own line: a new one replaces it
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
