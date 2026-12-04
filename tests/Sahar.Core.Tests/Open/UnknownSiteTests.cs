using Sahar.Core.Find;
using Sahar.Core.Open;

namespace Sahar.Core.Tests.Open;

/// <summary>0.32.1 A5: a name not in her hidden site list is searched, and only a sure hit is opened.</summary>
public class UnknownSiteTests
{
    private static SearchHit Hit(string url, string title = "x") => new(url, title, "");

    [Fact]
    public void HostHoldsName_Wins() =>
        Assert.Equal("https://www.mysite-academy.org/", UnknownSite.Best("mysite academy",
            [Hit("https://news.example.com/about-mysite"), Hit("https://www.mysite-academy.org/courses/1")]));

    [Fact]
    public void NameOnlyInTitle_LatinIsNull() =>
        Assert.Null(UnknownSite.Best("figmalike", [Hit("https://blog.example.com/", "Figmalike review")]));

    [Fact]
    public void ArabicName_FrontPageOnly()
    {
        Assert.Null(UnknownSite.Best("الأكاديمية الذهبية", [Hit("https://news.example.com/item/5", "الاكاديمية الذهبية تفتح فرعا")]));
        Assert.Equal("https://golden.example.org/", UnknownSite.Best("الأكاديمية الذهبية",
            [Hit("https://news.example.com/item/5", "الاكاديمية الذهبية تفتح فرعا"), Hit("https://golden.example.org/", "الأكاديمية الذهبية | الرئيسية")]));
    }

    [Theory]
    [InlineData("https://192.168.1.1/")]
    [InlineData("https://localhost/")]
    [InlineData("http://mysite.com/")]
    [InlineData("javascript:alert(1)")]
    public void PrivateHost_IsSkipped(string bad) =>
        Assert.Equal("https://mysite.net/", UnknownSite.Best("mysite", [Hit(bad), Hit("https://mysite.net/")]));

    [Fact]
    public void LookAlike_NotPreferred() => Assert.Null(UnknownSite.Best("paypal", [Hit("https://paypa1.com/", "PayPal")]));

    [Fact]
    public void NoHit_IsNull()
    {
        Assert.Null(UnknownSite.Best("mysite", []));
        Assert.Null(UnknownSite.Best("ab", [Hit("https://ab.com/")]));   // too short to be sure
    }
}
