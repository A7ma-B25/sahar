using System.Text.Json;
using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Tests.Mind.Tools;

/// <summary>0.20: fixes from his first real test of 0.19 (her look, honest checks, plain reasons, her past-tense lines,
/// the ask card's direction, what the online brain knows about her tools).</summary>
public sealed class Fixes020Tests
{
    private static JsonElement J(string s) => JsonDocument.Parse(s).RootElement.Clone();
    private static string Plain(string s) => new(s.Where(c => c is < '⁦' or > '⁩').ToArray());

    // ---- 2. media checked by themselves; a hidden one says why ----

    [Theory]
    [InlineData("ارسميلي قطة", "image")]
    [InlineData("بدي ترسمي بحر", "image")]
    [InlineData("draw me a fox", "image")]
    [InlineData("اعمليلي ملف صوتي بيقول أهلين", "voice")]
    [InlineData("قوليلي بصوتك صباح الخير", "voice")]
    [InlineData("make a voice clip saying hi", "voice")]
    [InlineData("احكيلي عن القمر", null)]
    [InlineData("شفت صورة حلوة اليوم", null)]
    public void MediaKind_TellsPictureFromVoice(string line, string? kind) => Assert.Equal(kind, Intents.MediaKind(line));

    [Theory]
    [InlineData("image", "network", false, true, false, "النت مقطوع")]
    [InlineData("image", null, false, true, false, "عم جرّب")]
    [InlineData("image", "http-503", false, true, false, "Pollinations")]
    [InlineData("image", "ok", true, true, false, "محلي فقط")]
    [InlineData("voice", null, false, false, false, "مفتاح Groq")]
    [InlineData("voice", "terms", false, true, false, "شروط نموذج الصوت")]
    [InlineData("voice", "ok", false, true, true, "خلصت طلبات الصوت")]
    [InlineData("voice", "network", false, true, false, "النت مقطوع")]
    [InlineData("voice", "key-bad", false, true, false, "مفتاح Groq")]
    public void Unavailable_SaysThePlainReason(string kind, string? test, bool localOnly, bool groqKey, bool voiceOut, string words) =>
        Assert.Contains(words, MediaTools.Unavailable(kind, new MediaReadiness(test, localOnly, groqKey, voiceOut)));

    [Fact]
    public void MediaCheckPlan_BacksOffAndStopsWhenOnlyHeCanFixIt()
    {
        Assert.Null(MediaTools.NextCheck("ok", 0));
        Assert.Null(MediaTools.NextCheck("local-only", 3));
        Assert.Null(MediaTools.NextCheck("no-key", 0));
        Assert.Null(MediaTools.NextCheck("key-bad", 0));
        Assert.Equal(TimeSpan.FromSeconds(30), MediaTools.NextCheck("network", 0));
        Assert.Equal(TimeSpan.FromSeconds(120), MediaTools.NextCheck("http-503", 2));
        Assert.Null(MediaTools.NextCheck("terms", 12));   // 0.21 review I9: only «جرّب» or a real request learns it again
        Assert.Equal(TimeSpan.FromMinutes(15), MediaTools.NextCheck("network", 40));
    }

    // ---- 3. the voice check's real outcome ----

    [Theory]
    [InlineData(400, """{"error":{"message":"The model `canopylabs/orpheus-arabic-saudi` requires terms acceptance.","code":"model_terms_required"}}""", "terms")]
    [InlineData(400, """{"error":{"message":"bad input"}}""", "http-400")]
    [InlineData(500, null, "http-500")]
    [InlineData(401, null, "key-bad")]
    [InlineData(403, null, "key-bad")]
    [InlineData(429, null, "quota")]
    public void VoiceCode_NamesWhatGroqSaid(int status, string? body, string code) => Assert.Equal(code, MediaTools.VoiceCode(status, body));

    [Fact]
    public void VoiceTerms_LinkIsGroqsPlayground() =>
        Assert.Equal("https://console.groq.com/playground?model=canopylabs/orpheus-arabic-saudi", MediaTools.VoiceTermsUrl);

    [Fact]
    public void Status_CarriesTheTermsLinkOnlyWhileGroqAsks()
    {
        var f = McpCatalog.Empty;
        Assert.Equal(MediaTools.VoiceTermsUrl, McpCatalog.Info(f, true, new Dictionary<string, string>(), "ok", "terms").Media.TermsUrl);
        Assert.Null(McpCatalog.Info(f, true, new Dictionary<string, string>(), "ok", "ok").Media.TermsUrl);
        var json = System.Text.Json.JsonSerializer.Serialize(McpCatalog.Info(f, true, new Dictionary<string, string>(), "ok", "terms"), Sahar.Core.Mind.Protocol.MindJson.Default.ToolsInfo);
        Assert.Contains("\"termsUrl\":\"https://console.groq.com/playground?model=canopylabs/orpheus-arabic-saudi\"", json);
    }

    // ---- 5. no line joins "." and "،" ----

    [Fact]
    public void Join_NeverPutsACommaAfterAFullStop()
    {
        var j = ToolTemplates.Join(["رسمتلك ياها 🎨", "Pollinations بدها نستنى ٤٠ ثانية قبل الصورة الجاية."]);
        Assert.DoesNotContain(".،", j);
        Assert.DoesNotContain("،،", ToolTemplates.Join(["شغّلت مؤقت،", "وقّفت الموسيقى"]));
        Assert.Equal("شغّلت مؤقت، وقّفت الموسيقى", ToolTemplates.Join(["شغّلت مؤقت", "وقّفت الموسيقى"]));
        Assert.Equal("ما زبطت معي هلق. الأداة ما ردّت بالوقت.", ToolTemplates.Join([ToolTemplates.Failed, ToolTemplates.ToolTimeout]));
    }

    // ---- 6. her real look ----

    [Theory]
    [InlineData("ارسميلي شكلك")]
    [InlineData("ارسمي حالك")]
    [InlineData("بدي ترسمي نفسك")]
    [InlineData("draw yourself")]
    [InlineData("draw a picture of you")]
    public void SelfPortrait_IsSeen(string line) => Assert.True(MediaTools.IsSelfPortrait(line));

    [Theory]
    [InlineData("ارسميلي قطة")]
    [InlineData("can you draw a cat")]
    [InlineData("شو شكلك اليوم؟")]
    public void SelfPortrait_NotForOtherLines(string line) => Assert.False(MediaTools.IsSelfPortrait(line));

    [Fact]
    public void SaharLook_FitsThePromptAndHasNoHuman()
    {
        Assert.True(MediaTools.SaharLook.Length <= MediaTools.PromptMax);
        Assert.Contains("ghost-like", MediaTools.SaharLook);
        Assert.Contains("no human", MediaTools.SaharLook);
        var c = MediaTools.WithHerLook(new ToolCall("image.make", J("""{"prompt_en":"a girl hugging a creature"}"""), "طلب"));
        Assert.Equal(MediaTools.SaharLook, c.Args.GetProperty("prompt_en").GetString());
        Assert.Equal("طلب", c.Why);
    }

    // ---- 8. what the online brain knows ----

    [Fact]
    public void ToolEvents_NoteIsTemplatesOnly()
    {
        var e = new ToolEvents();
        Assert.Equal("", e.Note());
        e.Add("image.make", true, null);
        e.Add("voice.make", true, null);
        e.Add("mcp.wiki.read_wiki_contents", false, "tool-error");
        e.Add("mcp.wiki.search", true, null);
        e.Add("image.make", false, "network");
        var note = e.Note();
        Assert.Contains("رسمت صورة قبل شوي", note);
        Assert.Contains("عملت ملف صوتي", note);
        Assert.Contains("استعملت أداة read_wiki_contents من wiki ورجّعت غلط", note);
        Assert.Contains("استعملت أداة search من wiki", note);
        Assert.Contains("حاولت ارسم صورة وما زبطت", note);
        Assert.DoesNotContain('⁨', note);
    }

    [Fact]
    public void ToolEvents_KeepsTheLastFive()
    {
        var e = new ToolEvents();
        for (int i = 0; i < 9; i++) e.Add("mcp.s.t" + i, true, null);
        var lines = e.Note().Split('\n');
        Assert.Equal(ToolEvents.Keep, lines.Length);
        Assert.Contains("t8", lines[^1]);
        e.Clear();
        Assert.Equal("", e.Note());
    }

    [Fact]
    public void OnlinePrompt_CarriesToolNote()
    {
        var msgs = OnlinePrompt.Build("", [], "", null, "شو رسمتيلي؟", toolNote: "- رسمت صورة قبل شوي");
        Assert.Contains("رسمت صورة قبل شوي", msgs[^1].Content);
        Assert.Contains("<<بيانات", msgs[^1].Content);
        Assert.DoesNotContain("رسمت صورة", msgs[0].Content);
        Assert.DoesNotContain("شو صار بالأدوات", OnlinePrompt.Build("", [], "", null, "أهلين")[^1].Content);
    }

    // ---- 9. a tool's error names it ----

    [Fact]
    public void ToolErrored_NamesTheToolAndTheCard()
    {
        var l = ToolTemplates.ToolErrored("mcp.wiki.read_wiki_contents");
        Assert.Equal("read_wiki_contents رجّعت غلط، شوف الكرت فوق", Plain(l));
    }

    // ---- 10. past tense ----

    [Fact]
    public void MindDone_MediaIsPastTenseWithItsSign()
    {
        Assert.Equal("رسمتلك ياها 🎨", ToolTemplates.MindDone(MediaTools.Image));
        Assert.Equal("عملتلك الملف الصوتي 🎙️", ToolTemplates.MindDone(MediaTools.Voice));
    }

    // ---- 11. the ask card reads «key: value» ----

    [Fact]
    public void Ask_LineIsolatesKeyAndValue()
    {
        var q = ToolTemplates.Ask(MediaTools.Voice, new ToolCall("voice.make", J("""{"text":"اهلين يا صديقي"}""")));
        var line = q.Split('\n')[1];
        Assert.Equal("⁦text: ⁨اهلين يا صديقي⁩⁩", line);
        var latin = ToolTemplates.Ask(MediaTools.Image, new ToolCall("image.make", J("""{"prompt_en":"a moon"}"""))).Split('\n')[1];
        Assert.Equal("⁦prompt_en: ⁨a moon⁩⁩", latin);
    }
}
