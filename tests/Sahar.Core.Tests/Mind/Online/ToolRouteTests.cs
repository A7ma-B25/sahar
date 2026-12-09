using Sahar.Core.Mind.Online;

namespace Sahar.Core.Tests.Mind.Online;

/// <summary>0.19 review: a line asking for a picture, a voice clip or one of his MCP tools goes to her local decision
/// brain (online replies never run tools), even with the chat on «أونلاين».</summary>
public sealed class ToolRouteTests
{
    private static (BrainChoice, string) D(string line, IReadOnlyList<string>? tools = null) =>
        BrainRouter.Decide(new RouteInput("chat", true, "online", false, true, line, true));   // tools: no longer read

    [Theory]
    [InlineData("ارسميلي قمر فوق البحر")]
    [InlineData("ارسملي قطة صغيرة")]
    [InlineData("بدي صورة لغيمة")]
    [InlineData("اعمليلي ملف صوتي بيقول أهلين")]
    [InlineData("سجليلي مقطع صوتي بيقول صباح الخير")]
    [InlineData("draw me a cat")]
    [InlineData("make a voice clip saying hello")]
    public void Media_GoesOnline(string line) => Assert.Equal((BrainChoice.Online, "chat"), D(line));   // 2ج: the online brain decides (spec §5.5)

    [Fact]
    public void NamingAnAnnouncedToolOrServer_GoesOnline()
    {
        // 2ج: the online brain decides (spec §5.5)
        Assert.Equal((BrainChoice.Online, "chat"), D("دوّري بـ lookup عن القمر", ["lookup", "web"]));
        Assert.Equal((BrainChoice.Online, "chat"), D("شو في جديد بالـ Web؟", ["lookup", "web"]));
        Assert.Equal((BrainChoice.Online, "chat"), D("احكيلي عن القمر", ["lookup", "web"]));
    }

    [Fact]
    public void WritingAboutPictures_StaysOnline() => Assert.Equal((BrainChoice.Online, "chat"), D("اكتبلي قصيدة عن الصور القديمة"));

    // ---- 0.20: «بدي ترسمي» went online in his first test ----

    [Theory]
    [InlineData("بدي ترسمي")]
    [InlineData("بدك ترسميلي قمر؟")]
    [InlineData("ترسميلي بحر")]
    [InlineData("ارسم قطة")]
    [InlineData("ارسمي غيمة")]
    [InlineData("ارسميلي شكلك")]
    [InlineData("بدي رسمة لقمر")]
    [InlineData("اعمليلي صورة لغيمة")]
    [InlineData("ممكن صورة لقطة؟")]
    [InlineData("draw a moon")]
    [InlineData("can you make a picture of a cat")]
    [InlineData("generate an image of a fox")]
    [InlineData("give me a picture of the sea")]
    [InlineData("قوليلي بصوتك صباح الخير")]
    [InlineData("قولي بصوت عالي أهلين")]
    [InlineData("سجليلي بصوتك أهلين")]
    [InlineData("ابعتيلي رسالة صوتية")]
    [InlineData("send me a voice clip")]
    public void Media020_GoesOnline(string line) => Assert.Equal((BrainChoice.Online, "chat"), D(line));   // 2ج: the online brain decides (spec §5.5)

    [Theory]
    [InlineData("شفت صورة حلوة اليوم")]
    [InlineData("عندي صورة قديمة لجدي")]
    [InlineData("I saw a nice picture today")]
    [InlineData("this image is beautiful")]
    [InlineData("رسمت رسمة بالمدرسة")]
    [InlineData("بدي ايميل رسمي للشغل")]
    [InlineData("the drawer is stuck")]
    public void PlainTalkAboutPictures_StaysOnline(string line) => Assert.Equal((BrainChoice.Online, "chat"), D(line));
}
