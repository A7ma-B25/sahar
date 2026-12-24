using Sahar.Core.Find;
using Sahar.Core.Mind.Eyes;

namespace Sahar.Core.Tests.Find;

public class ChromeRulesTests
{
    private static WindowFacts Facts(string title = "مقالة - Google Chrome", bool? focused = false) => new()
    {
        Exe = @"C:\Program Files\Google\Chrome\Application\chrome.exe", Class = "Chrome_WidgetWin_1", Title = title, PasswordFocused = focused,
    };

    private static string Check(string? url = "https://news.example/sy/today", string title = "مقالة", bool? password = false, bool? incognito = false,
        WindowFacts? w = null, string[]? blocked = null) =>
        ChromeRules.Check(w ?? Facts(), password, url, title, blocked ?? [], incognito);

    [Fact] public void PlainPage_IsOk() => Assert.Equal(ChromeRules.Ok, Check());

    [Fact] public void AnyPasswordField_Refuses()
    {
        Assert.Equal("password-field", Check(password: true));   // anywhere in the page, the focus is not in it
        Assert.Equal("password-field", Check(w: Facts(focused: true)));
    }

    [Fact] public void Bank_Refuses()
    {
        Assert.Equal("bank", Check(url: "https://www.alrajhibank.com.sa/personal"));
        Assert.Equal("bank", Check(url: "https://shop.example/checkout/payment"));
        Assert.Equal("bank", Check(title: "PayPal: Summary"));
        Assert.Equal("bank", Check(w: Facts("بنك الشام - Google Chrome")));
    }

    [Fact] public void Incognito_Refuses()
    {
        Assert.Equal("private", Check(incognito: true));   // from the browser's own controls: Chrome 158's title says nothing
        Assert.Equal("private", Check(w: Facts("مقالة - Google Chrome (Incognito)")));
    }

    [Fact] public void BlockedList_Refuses() => Assert.Equal("blocked", Check(blocked: ["chrome.exe"]));

    [Fact] public void ChromeInternal_Refuses()
    {
        foreach (var url in new[] { "chrome://settings/passwords", "file:///C:/Users/x/a.pdf", "view-source:https://news.example/", "about:blank", "chrome-extension://abc/x.html", "news.example/a" })
            Assert.Equal(ChromeRules.NotWeb, Check(url: url));
    }

    [Fact] public void LoginPath_Refuses()
    {
        Assert.Equal("login", Check(url: "https://accounts.example.com/signin/v2"));
        Assert.Equal("login", Check(url: "https://forum.example/login?next=/"));
        Assert.Equal(ChromeRules.Ok, Check(url: "https://www.google.com/search?q=login+help"));   // his query is not the page
    }

    /// <summary>24/12 «شو عالشاشة؟ أونلاين»: a bank or a sign-in page with a plain title went out as a picture: only her local brain's looks
    /// asked for the address. Online the same check runs, and what it could not make sure of is a «no»: the picture leaves the laptop.</summary>
    [Fact] public void ThePicture_FollowsTheAddress_AndOnlineADoubtIsANo()
    {
        foreach (var online in new[] { false, true })
        {
            Assert.Null(ChromeRules.Picture(Check(), online));
            Assert.Equal("bank", ChromeRules.Picture(Check(url: "https://www.alrajhibank.com.sa/personal"), online));
            Assert.Equal("login", ChromeRules.Picture(Check(url: "https://accounts.example.com/signin/v2"), online));
        }
        Assert.Equal("unsure", ChromeRules.Picture(Check(url: null), online: true));
        Assert.Equal("unsure", ChromeRules.Picture(Check(password: null), online: true));
        Assert.Equal("unsure", ChromeRules.Picture(Check(url: "about:blank"), online: true));   // a code she has words for
        Assert.Equal("password-field", ChromeRules.Picture(Check(password: true), online: true));
        // her local brain: as it was, the words alone stay out and the window's own rules decide
        Assert.Null(ChromeRules.Picture(Check(url: null), online: false));
        Assert.Null(ChromeRules.Picture(Check(password: true), online: false));
        Assert.Null(ChromeRules.Picture(Check(url: "about:blank"), online: false));
    }

    /// <summary>24/12: the password box was told before the address, and for her local brain a box alone keeps only the words out: a bank or
    /// a sign-in page with a box in it and a plain title was looked at. The address speaks first, whatever is in the page.</summary>
    [Fact] public void ABankOrASignInAddress_IsRefused_WhateverIsInThePage()
    {
        foreach (var online in new[] { false, true })
            foreach (var password in new bool?[] { true, false, null })
            {
                Assert.Equal("bank", ChromeRules.Picture(Check(url: "https://www.alrajhibank.com.sa/personal", password: password), online));
                Assert.Equal("bank", ChromeRules.Picture(Check(url: "https://shop.example/checkout/payment", password: password), online));
                Assert.Equal("login", ChromeRules.Picture(Check(url: "https://accounts.example.com/signin/v2", password: password), online));
            }
        Assert.Equal("password-field", Check(url: null, password: true));   // no address: as it was
    }

    [Fact] public void ChangedWhileReading_Refuses()
    {
        Assert.False(ChromeRules.Same("https://news.example/a", "https://news.example/b"));   // another page or tab
        Assert.False(ChromeRules.Same("https://news.example/a", null));
        Assert.False(ChromeRules.Same(null, null));
        Assert.True(ChromeRules.Same("https://news.example/a#top", "http://news.example/a"));
        Assert.Equal("changed", ChromeRules.Changed);
    }

    [Fact] public void CannotTell_Refuses()
    {
        Assert.Equal("unsure", Check(password: null));
        Assert.Equal("unsure", Check(incognito: null));
        Assert.Equal("unsure", Check(url: null));
        Assert.Equal("unsure", Check(w: Facts(focused: null)));
        Assert.Equal("unsure", Check(w: Facts() with { Exe = "" }));
    }

    /// <summary>UI find round 5 (CI 47325599081): «شو مكتوب بهالصفحة؟» ended «nothing» after 8 s of reads and nothing said
    /// why. A read that is not ok logs what it saw: the Chrome windows, the reads and failed calls, and of the documents in the
    /// last read how many were off screen and how many had a web address. Counts and a code only.</summary>
    [Fact]
    public void MissLine_CountsOnly()
    {
        Assert.Equal("chrome: read nothing windows=1 tries=8 failed=2 docs=3 offscreen=1 web=0 addr=chrome ms=8204",
            ChromeRules.MissLine(FindCode.Nothing, windows: 1, tries: 8, failed: 2, docs: 3, offscreen: 1, web: 0, addr: "chrome", ms: 8204));
        Assert.StartsWith("chrome: read other ", ChromeRules.MissLine("https://x.example/", 0, 0, 0, 0, 0, 0, "none", 0));
        Assert.Contains(" addr=other ", ChromeRules.MissLine(FindCode.Nothing, 0, 0, 0, 0, 0, 0, "https://x.example/", 0));
    }

    /// <summary>UI find round 6 (CI 47335753644: docs=1 web=0): the kind of address the biggest document had, never the address.</summary>
    [Theory]
    [InlineData(null, "none")]
    [InlineData("", "none")]
    [InlineData("https://nasmeh-shop.example/ac", "web")]
    [InlineData("http://127.0.0.1:8765/", "web")]
    [InlineData("chrome-error://chromewebdata/", "chrome")]
    [InlineData("chrome://welcome/", "chrome")]
    [InlineData("about:blank", "about")]
    [InlineData("file:///C:/x.html", "other")]
    public void AddrKind_NamesTheSchemeOnly(string? address, string kind) => Assert.Equal(kind, ChromeRules.AddrKind(address));

    /// <summary>UI find (CI 47302576213): his page ended «time» a few seconds into its 12. A cold Chrome failed one UI
    /// Automation call, and only an empty read was tried again. A failed read is tried again too, while one more fits.</summary>
    [Fact]
    public void ReadAgain_AfterAFailedOrEmptyRead_WhileOneMoreFits()
    {
        var limit = TimeSpan.FromSeconds(12);
        Assert.True(ChromeRules.ReadAgain(null, TimeSpan.FromSeconds(2), limit));                    // a call failed (cold, busy)
        Assert.True(ChromeRules.ReadAgain(FindCode.Nothing, TimeSpan.FromSeconds(0.3), limit));      // no page yet
        Assert.True(ChromeRules.ReadAgain(null, TimeSpan.FromSeconds(8), limit));                    // 8 + 1 + 3 = 12
        Assert.False(ChromeRules.ReadAgain(null, TimeSpan.FromSeconds(8.5), limit));                 // no time for one more
        Assert.False(ChromeRules.ReadAgain(FindCode.Ok, TimeSpan.Zero, limit));
        Assert.False(ChromeRules.ReadAgain(FindCode.Private, TimeSpan.Zero, limit));                 // a refusal is never read again
        Assert.False(ChromeRules.ReadAgain(FindCode.NoChrome, TimeSpan.Zero, limit));
        Assert.True(ChromeRules.ReadAgain(FindCode.Nothing, TimeSpan.FromSeconds(0.5), TimeSpan.FromSeconds(5)));
        Assert.False(ChromeRules.ReadAgain(null, TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(5)));
    }
}
