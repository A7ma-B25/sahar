using Sahar.Lab.ChromeRead;

namespace Sahar.Core.Tests.Lab;

public class PageRulesTests
{
    [Theory]
    [InlineData(null, "")]
    [InlineData("  a \u00A0  b\t c  ", "a b c")]
    [InlineData("a\r\nb\r\n\r\n\r\n\r\nc\n", "a\nb\n\nc")]
    [InlineData("x\uFFFCy", "x y")]                                  // the object mark of an embedded element
    [InlineData("\u200Fمرحبا\u202E \u2066hi\u2069\uFEFF", "مرحبا hi")] // direction marks
    [InlineData("so\u00ADft\u200B", "soft")]
    [InlineData("\u0643\u0644\u0645\u0629\u200B\u062A\u0627\u0646\u064A\u0629", "\u0643\u0644\u0645\u0629 \u062A\u0627\u0646\u064A\u0629")]                  // a zero-width space parts two words
    [InlineData("\U000E0041\U000E0042ok", "ok")]                     // invisible «tag» letters: hidden orders
    [InlineData("a\u0007b", "ab")]
    [InlineData("👨\u200D👩", "👨\u200D👩")]                            // a joined emoji stays whole
    public void Cleans_the_text(string? raw, string want) => Assert.Equal(want, PageRules.Clean(raw));

    [Fact]
    public void Cuts_at_the_limit_and_never_inside_a_pair()
    {
        Assert.Equal(PageRules.MaxChars, PageRules.Clean(new string('a', PageRules.MaxChars + 50)).Length);
        Assert.Equal("ab", PageRules.Clean("ab😀", 3));
    }

    [Theory]
    [InlineData("https://Example.COM/a?x=1#top", "https://example.com/a?x=1#top")]
    [InlineData("example.com/a", "https://example.com/a")]           // the address bar hides the scheme
    [InlineData("127.0.0.1:8080/p", "https://127.0.0.1:8080/p")]
    [InlineData("localhost:8080/p", "https://localhost:8080/p")]
    [InlineData("\u200Ehttp://a.com/\u200E ", "http://a.com/")]
    [InlineData("https://user:pw@a.com/x", "https://a.com/x")]       // never a name or password
    [InlineData("chrome://settings", null)]
    [InlineData("file:///C:/x.html", null)]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("data:text/html,x", null)]
    [InlineData("مطاعم دمشق", null)]                                // half-typed search words are no address
    [InlineData("hello", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void Normalises_the_address(string? raw, string? want) => Assert.Equal(want, PageRules.Address(raw));

    [Theory]
    [InlineData("http://127.0.0.1:8080/p", "127.0.0.1:8080/p", true)]
    [InlineData("https://a.com", "a.com/", true)]
    [InlineData("https://a.com/x#y", "https://a.com/x", true)]
    [InlineData("https://a.com/x", "https://a.com/y", false)]
    [InlineData("https://a.com/x?q=1", "https://a.com/x?q=2", false)]
    [InlineData("https://a.com", null, false)]
    [InlineData(null, null, false)]
    public void Same_page(string? a, string? b, bool want) => Assert.Equal(want, PageRules.Same(a, b));

    [Fact]
    public void Links_keep_web_ones_once_and_stop_at_the_limit()
    {
        var l = PageRules.Links([(" الأول ", "https://a.com/1"), ("الأول", "https://a.com/1"), ("js", "javascript:x()"), ("none", null),
            ("", "https://a.com/2"), ("relative", "/x"), ("typed", "a.com")]);
        Assert.Equal([new PageLink("الأول", "https://a.com/1"), new PageLink("", "https://a.com/2")], l);
        Assert.Equal(PageRules.MaxLinks, PageRules.Links(Enumerable.Range(0, 900).Select(i => ((string?)"n", (string?)$"https://a.com/{i}"))).Count);
    }

    private static string R(string title = "مقال - Google Chrome", string? name = "مقال", string? address = "https://a.com/x", bool? pw = false,
        string exe = @"C:\p\chrome.exe", params string[] blocked) =>
        PageRules.Refuse(exe, "Chrome_WidgetWin_1", title, name, address, pw, blocked);

    [Fact]
    public void Reads_a_plain_page() => Assert.Equal("ok", R());

    [Fact]
    public void Refuses_by_the_eyes_rules()
    {
        Assert.Equal("password-field", R(pw: true));
        Assert.Equal("unsure", R(pw: null));
        Assert.Equal("bank", R(title: "بنك الشام - Google Chrome"));
        Assert.Equal("login", R(title: "Sign in - Google Chrome"));
        Assert.Equal("private", R(title: "x - Google Chrome (Incognito)"));
        Assert.Equal("blocked", R(blocked: "chrome"));
        Assert.Equal("unsure", R(title: ""));
        Assert.Equal("not-browser", R(exe: @"C:\w\notepad.exe"));
        Assert.Equal("not-browser", R(exe: ""));
    }

    [Fact]
    public void Refuses_by_the_accessible_name_and_by_the_address()
    {
        Assert.Equal("private", R(name: "x - Google Chrome (Incognito)"));   // the window text may not say it
        Assert.Equal("bank", R(address: "https://online.alrajhibank.com.sa/x"));
        Assert.Equal("bank", R(address: "https://www.paypal.com/home"));
        Assert.Equal("login", R(address: "https://accounts.google.com/v3/signin/identifier"));
        Assert.Equal("ok", R(address: "https://a.com/x?q=bank"));            // the words he searched for are not the site
        Assert.Equal("not-web", R(address: null));
        Assert.Equal("not-web", R(address: "chrome://settings/passwords"));
    }

    [Fact]
    public void Takes_the_fuller_reading()
    {
        Assert.Equal("a b c d", PageRules.Choose("a b c d", "a b c d"));
        Assert.Equal("a b c d e f", PageRules.Choose("", "a b c d e f"));
        Assert.Equal("a b c d e f", PageRules.Choose("a", "a b c d e f"));   // the iframe's words are in the walk only
        Assert.Equal("a b c d e", PageRules.Choose("a b c d e", ""));
        // run 47266147142: TextPattern glues Arabic to numbers after its first use (one word lost per glue); the walk had them all
        Assert.Equal("بن 240000 ليرة و 185000", PageRules.Choose("بن240000 ليرة و185000 x", "بن 240000 ليرة و 185000"));
        Assert.Equal("a b c d e f g h i j k l m n o p q r s", PageRules.Choose("a b c d e f g h i j k l m n o p q r s t", "a b c d e f g h i j k l m n o p q r s"));
    }

    [Fact]
    public void Scores()
    {
        Assert.Equal(["السعر", "12.50", "usd"], PageRules.Words("السعر: 12.50 USD!"));
        Assert.Equal(1, PageRules.Found("a b a", "x a a b"));
        Assert.Equal(2 / 3.0, PageRules.Found("a b a", "a b"), 6);          // a word twice counts twice
        Assert.Equal(1, PageRules.Found("", "x"));
        Assert.Equal(1, PageRules.Order("a b c", "a x b c"));
        Assert.Equal(1 / 3.0, PageRules.Order("a b c", "c b a"), 6);
        Assert.Equal(0, PageRules.Order("a b", ""));
    }
}
