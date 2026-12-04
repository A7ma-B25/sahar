using Sahar.Core.Jobs;
using Sahar.Core.Open;
using Sahar.Core.Text;

namespace Sahar.Core.Tests.Open;

/// <summary>0.32.1 A2: the sites she opens by name, matched exactly after folding.</summary>
public class SitesTests
{
    [Fact]
    public void EveryName_IsUnique()
    {
        var names = Sites.All.SelectMany(s => s.Names).Select(ArabicFold.Fold).ToList();
        Assert.Equal(names.Count, names.Distinct().Count());
        Assert.Equal(42, Sites.All.Count);   // the plan's 41 rows; Wikipedia is two (ar, en)
    }

    [Fact]
    public void EveryUrl_IsHttpsAndPublic() =>
        Assert.All(Sites.All, s => Assert.True(s.Url.StartsWith("https://", StringComparison.Ordinal) && UrlGuard.PublicHost(s.Url), s.Url));

    [Theory]
    [InlineData("يوتيوب", "https://youtube.com")]
    [InlineData("اليوتيوب", "https://youtube.com")]
    [InlineData("YouTube", "https://youtube.com")]
    [InlineData("جوجل", "https://google.com")]
    [InlineData("جي ميل", "https://mail.google.com")]
    [InlineData("ترجمة غوغل", "https://translate.google.com")]
    [InlineData("ترجمه غوغل", "https://translate.google.com")]
    [InlineData("فيس بوك", "https://facebook.com")]
    [InlineData("إنستغرام", "https://instagram.com")]
    [InlineData("ويكيبيديا", "https://ar.wikipedia.org")]
    [InlineData("wikipedia", "https://en.wikipedia.org")]
    [InlineData("الجزيرة", "https://aljazeera.net")]
    [InlineData("مدير الإعلانات", "https://business.facebook.com")]
    [InlineData("Google  Drive", "https://drive.google.com")]
    [InlineData("x", "https://x.com")]
    public void Folding_FindsSpellings(string said, string url) => Assert.Equal(url, Sites.Url(said));

    [Theory]
    [InlineData("يوتيوب كيدز")]
    [InlineData("يوت")]
    [InlineData("you")]
    [InlineData("غوغل كروم")]
    [InlineData("جزيرة")]
    [InlineData("")]
    public void PartOfAName_IsNotAMatch(string said) => Assert.Null(Sites.Url(said));
}
