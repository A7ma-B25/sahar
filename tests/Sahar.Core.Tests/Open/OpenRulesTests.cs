using Sahar.Core.Mind.Hands;
using Sahar.Core.Open;

namespace Sahar.Core.Tests.Open;

/// <summary>0.32.1 A4: only his own line opens anything; a site he named is his link for the model's road too.</summary>
public class OpenRulesTests
{
    [Fact]
    public void LinkLine_OpensNothing()
    {
        Assert.False(OpenRules.Allowed(link: true, outside: false));
        Assert.Equal("«افتحي» بس لصاحبي، ومن عنده.", OpenWords.FromLink);
    }

    [Fact]
    public void OutsideLine_OpensNothing()
    {
        Assert.False(OpenRules.Allowed(link: false, outside: true));
        Assert.False(OpenRules.Allowed(link: true, outside: true));
        Assert.True(OpenRules.Allowed(link: false, outside: false));
    }

    [Theory]
    [InlineData("افتحي يوتيوب", "https://youtube.com/")]
    [InlineData("ممكن تفتحيلي موقع الجزيرة لو سمحتي", "https://aljazeera.net/")]
    [InlineData("open gmail", "https://mail.google.com/")]
    public void SiteLinks_OnlyFromAnOpenLine(string line, string url) => Assert.Equal([url], HandsRules.SiteLinks(line));

    [Theory]
    [InlineData("ليش افتحي يوتيوب؟")]
    [InlineData("افتحي يوتيوب؟")]
    [InlineData("شو رأيك بيوتيوب")]
    [InlineData("لا تفتحي يوتيوب")]
    [InlineData("افتحي يوتيوب واكتبي رسالة")]
    [InlineData("افتحي فوتوشوب")]
    [InlineData("افتحي https://a.com")]
    [InlineData("يوتيوب")]
    [InlineData("")]
    public void SiteLinks_NotFromAQuestion(string line) => Assert.Empty(HandsRules.SiteLinks(line));

    [Fact]
    public void Words_AreThePlans()
    {
        Assert.Equal("فتحت يوتيوب ✅", OpenWords.Opened("يوتيوب"));
        Assert.Equal("ما زبط الفتح. جرّب مرة تانية.", OpenWords.Failed);
        Assert.Equal("ما لقيت متصفح على جهازك.", OpenWords.NoBrowser);
    }

    /// <summary>UI mind stage (spec §3.12): the Start menu list (every packaged app's entry, kept) is made only when he
    /// opens the chat or types, never on a timer at boot, where it landed between the engine's two readings (+7.4 MB).
    /// A source check, like the hands' no-delete one.</summary>
    [Fact]
    public void StartMenuList_IsMadeOnlyWhenHeIsAboutToAsk()
    {
        var src = File.ReadAllText(Path.Combine(Tests.Mind.Hands.HandsTests.Repo(), "src", "Sahar.Engine", "Mind", "MindEngine.Open.cs"));
        Assert.DoesNotContain("CreateTimer", src);
        Assert.Contains("Menu.ChatTyped += () => Safe(HandsOf.Prewarm)", src);
        Assert.Contains("Safe(HandsOf.Prewarm); };", src);   // the chat window opened
    }
}
