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
}
