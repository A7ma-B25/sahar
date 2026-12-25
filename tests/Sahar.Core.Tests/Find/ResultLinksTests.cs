using Sahar.Core.Find;

namespace Sahar.Core.Tests.Find;

/// <summary>0.32.1 C4: links from the engine's result page (the normal DuckDuckGo page, as probe 1 read it). Made-up sites.</summary>
public class ResultLinksTests
{
    private static string Result(string href, string title) =>
        $"""<article><h2><a data-testid="result-title-a" rel="noopener" href="{href}"><span>{title}</span></a></h2><div>excerpt</div></article>""";

    private static string Page(params string[] results) => "<html><head><title>q at DuckDuckGo</title></head><body><a href=\"/settings\">Settings</a>"
        + string.Concat(results) + "</body></html>";

    [Fact]
    public void TenLinks_InOrder()
    {
        var r = ResultLinks.Read(Page([.. Enumerable.Range(1, 12).Select(i => Result($"https://site{i}.example/p", $"Page {i}"))]));
        Assert.Equal(FindCode.Ok, r.Code);
        Assert.Equal(Enumerable.Range(1, 10).Select(i => $"https://site{i}.example/p"), r.Hits.Select(h => h.Url));
        Assert.Equal("Page 1", r.Hits[0].Title);
    }

    [Fact]
    public void AdsAreOut()
    {
        var r = ResultLinks.Read(Page(
            Result("https://duckduckgo.com/y.js?ad_domain=shop.example&u3=https%3A%2F%2Fshop.example%2F", "Ad"),
            Result("https://duckduckgo.com/settings", "Settings"),
            Result("http://plain.example/", "Plain http"),
            Result("https://192.168.1.1/", "Router"),
            Result("https://real.example/a", "Real")));
        Assert.Equal(["https://real.example/a"], r.Hits.Select(h => h.Url));
    }

    [Fact]
    public void RedirectLinks_AreUnwrapped()
    {
        var r = ResultLinks.Read(Page(
            Result("//duckduckgo.com/l/?uddg=https%3A%2F%2Fnews.example%2F%25D8%25B0%25D9%2587%25D8%25A8&amp;rut=abc", "Gold &amp; silver"),
            Result("https://real.example/a", "Real"),
            Result("https://real.example/a", "Twice")));
        Assert.Equal(["https://news.example/%D8%B0%D9%87%D8%A8", "https://real.example/a"], r.Hits.Select(h => h.Url));
        Assert.Equal("Gold & silver", r.Hits[0].Title);
    }

    [Fact]
    public void RobotPage_IsBlocked()
    {
        var page = "<html><body><div class=\"anomaly-modal__modal\"><form id=\"challenge-form\">Select all squares</form></div></body></html>";
        Assert.True(ResultLinks.Robot(page));
        var r = ResultLinks.Read(page);
        Assert.Equal(FindCode.Blocked, r.Code);
        Assert.Empty(r.Hits);
        // A result that only talks about a captcha is a result.
        Assert.Equal(FindCode.Ok, ResultLinks.Read(Page(Result("https://help.example/captcha", "What is anomaly-modal and cf-challenge?"))).Code);
    }

    [Fact]
    public void EmptyPage_IsNone_NotBlocked()
    {
        var r = ResultLinks.Read(Page("<div data-testid=\"no-results\">No results found</div>"));
        Assert.Equal(FindCode.None, r.Code);
        Assert.Empty(r.Hits);
        Assert.Equal(FindCode.None, ResultLinks.Read("").Code);
    }

    [Fact]
    public void ChangedLayout_IsNone()
    {
        var r = ResultLinks.Read(Page("<a class=\"some-new-name\" href=\"https://site.example/\">A result in a new dress</a>"));
        Assert.Equal(FindCode.None, r.Code);
    }

    /// <summary>25/12: his line is slow and the normal page is heavy (scripts and fonts first, results last): the engine's own light page
    /// is asked first.</summary>
    [Theory]
    [InlineData(null, "https://html.duckduckgo.com/html/?q=%D8%B3%D8%B9%D8%B1%20%26%20x")]
    [InlineData("https://search.example/", "https://search.example/html/?q=%D8%B3%D8%B9%D8%B1%20%26%20x")]
    [InlineData("https://127.0.0.1/", "https://html.duckduckgo.com/html/?q=%D8%B3%D8%B9%D8%B1%20%26%20x")]   // a public name only
    public void LightUrl_IsTheEnginesOwnLightPage(string? engine, string url) => Assert.Equal(url, ResultLinks.LightUrl("سعر & x", engine));

    [Fact]
    public void SearchUrl_IsTheNormalPage()
    {
        Assert.Equal("https://duckduckgo.com/?ia=web&q=%D8%B3%D8%B9%D8%B1%20%26%20x", ResultLinks.SearchUrl("سعر & x"));
    }

    [Theory]
    [InlineData("https://search.example/", "https://search.example/?ia=web&q=x")]
    [InlineData(null, "https://duckduckgo.com/?ia=web&q=x")]
    [InlineData("", "https://duckduckgo.com/?ia=web&q=x")]
    [InlineData("http://search.example/", "https://duckduckgo.com/?ia=web&q=x")]    // https only
    [InlineData("https://127.0.0.1/", "https://duckduckgo.com/?ia=web&q=x")]        // a public name only
    [InlineData("https://localhost/", "https://duckduckgo.com/?ia=web&q=x")]
    public void SearchUrl_TestEngine_OnlyAPublicHttpsAddress(string? engine, string url) =>
        Assert.Equal(url, ResultLinks.SearchUrl("x", engine));
}
