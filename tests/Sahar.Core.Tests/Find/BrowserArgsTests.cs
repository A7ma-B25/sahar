using Sahar.Core.Find;
using Sahar.Core.Jobs;

namespace Sahar.Core.Tests.Find;

/// <summary>0.32.1 C3: her window's browser flags and page rules (probe 3's Lock).</summary>
public class BrowserArgsTests
{
    [Fact]
    public void Args_KeepTheGate()
    {
        var a = BrowserArgs.For(51234);
        Assert.Contains("--proxy-server=http://127.0.0.1:51234", a);
        Assert.Contains("--proxy-bypass-list=\"<-loopback>\"", a);          // loopback goes through the gate too
        Assert.Contains("--host-resolver-rules=\"MAP * ~NOTFOUND , EXCLUDE 127.0.0.1\"", a);   // no lookups of its own
        Assert.Contains("--disable-quic", a);
        Assert.Contains("--force-webrtc-ip-handling-policy=disable_non_proxied_udp", a);
        Assert.Contains("DnsOverHttps", a);
        Assert.Contains("WebTransport", a);
        // Chromium keeps only the last of several --disable-features: there must be one.
        Assert.Single(a.Split(' '), x => x.StartsWith("--disable-features=", StringComparison.Ordinal));
        Assert.DoesNotContain("remote-debugging", a);
    }

    [Fact]
    public void PagePolicy_ClosesTheHoles()
    {
        Assert.Contains("connect-src https:", BrowserArgs.Csp);
        Assert.Contains("worker-src 'none'", BrowserArgs.Csp);
        Assert.Contains("form-action 'none'", BrowserArgs.Csp);
        Assert.Contains("webrtc 'block'", BrowserArgs.Csp);
        foreach (var n in new[] { "WebSocket", "RTCPeerConnection", "Worker", "SharedWorker", "sendBeacon", "serviceWorker", "fetchLater" })
            Assert.Contains("'" + n + "'", BrowserArgs.Script);
        Assert.Contains("Report-To", BrowserArgs.Drop);
        Assert.Contains("NEL", BrowserArgs.Drop);
    }

    [Fact]
    public void GateCheck_IsANameThePagesAllow_AndTheGateRefuses()
    {
        Assert.True(UrlGuard.PublicHost(BrowserArgs.GateCheck));          // the page rules let it go to the gate
        Assert.True(BrowserGate.HostOk(new Uri(BrowserArgs.GateCheck).Host));
        Assert.EndsWith(".invalid/", BrowserArgs.GateCheck);              // never has an address: the gate's lookup fails
    }

    /// <summary>UI find (CI 47291722115): a hostile page's cross-site «a download» became a plain navigation and took her
    /// window to its own link (2 requests: the page and its icon). Her page view goes only where the search sent it.</summary>
    [Fact]
    public void PageView_GoesOnlyToTheSiteTheSearchChose()
    {
        const string chosen = "friendly-story.example";
        Assert.True(BrowserArgs.MayGo("about:blank", chosen));
        Assert.True(BrowserArgs.MayGo("about:blank", null));
        Assert.True(BrowserArgs.MayGo("https://friendly-story.example/drawn", chosen));
        Assert.True(BrowserArgs.MayGo("https://www.friendly-story.example/drawn", chosen));   // the site's own redirect
        Assert.True(BrowserArgs.MayGo("https://friendly-story.example/", "www.friendly-story.example"));
        Assert.True(BrowserArgs.MayGo(BrowserArgs.GateCheck, new Uri(BrowserArgs.GateCheck).Host));
        Assert.False(BrowserArgs.MayGo("https://evil-link.example/gift.exe", chosen));        // a link, script, form or download
        Assert.False(BrowserArgs.MayGo("https://evil-link.example/steal", null));              // nothing chosen: nowhere
        Assert.False(BrowserArgs.MayGo("https://friendly-story.example/", ""));                // after about:blank: nowhere
        Assert.False(BrowserArgs.MayGo("https://notfriendly-story.example/", chosen));
        Assert.False(BrowserArgs.MayGo("https://friendly-story.example.evil-link.example/", chosen));
        Assert.False(BrowserArgs.MayGo("https://other.example/", "a.other.example.evil-link.example"));
        Assert.False(BrowserArgs.MayGo("http://friendly-story.example/", chosen));             // https only
        Assert.False(BrowserArgs.MayGo("https://127.0.0.1/admin", "127.0.0.1"));               // never the house
        Assert.False(BrowserArgs.MayGo("https://localhost/admin", "localhost"));
        Assert.False(BrowserArgs.MayGo("file:///C:/Windows/win.ini", chosen));
    }

    /// <summary>UI find (CI 47302576213): with that cut, one request still reached the hostile page's link. Whatever road a
    /// request takes (a page, a new window, a download, an icon the browser fetches by itself), the gate dials only the site
    /// the search chose and the hosts its page asked for as parts (an image, a script).</summary>
    [Fact]
    public void Gate_DialsOnlyTheChosenSite_AndThePartsItsPageAskedFor()
    {
        var s = new BrowserSites();
        Assert.False(s.MayDial("friendly-story.example"));                                    // nothing chosen: nowhere
        s.Choose("friendly-story.example");
        Assert.True(s.MayDial("friendly-story.example"));
        Assert.True(s.MayDial("WWW.friendly-story.example"));
        Assert.False(s.MayDial("evil-link.example"));
        Assert.False(s.Asked("https://evil-link.example/gift.exe", document: true));         // a page of another site: cut
        Assert.False(s.MayDial("evil-link.example"));
        Assert.True(s.Asked("https://friendly-story.example/next", document: true));
        Assert.True(s.Asked("https://cdn.example/app.js", document: false));                  // a part of the page: let through
        Assert.True(s.MayDial("cdn.example"));
        s.Choose("other.example");                                                            // the next page: old parts are gone
        Assert.False(s.MayDial("cdn.example"));
        Assert.False(s.MayDial("friendly-story.example"));
        s.Choose("");                                                                         // about:blank
        Assert.True(s.Asked("https://cdn.example/app.js", document: false));
        Assert.False(s.MayDial("cdn.example"));                                               // nothing chosen: a part opens nothing
    }

    /// <summary>UI find round 4 (every find ended «nothing» after the gate change): a job's own road as her window drives it
    /// (BrowserSearch: the engine's page, about:blank, then a result page and its data) passes the gate; a stranger never.</summary>
    [Fact]
    public void Gate_LetsAJobsEngineAndResultPagesThrough_NotAStranger()
    {
        var s = new BrowserSites();
        static string? Host(string url) => Uri.TryCreate(url, UriKind.Absolute, out var u) ? u.IdnHost : null;
        s.Choose(Host(ResultLinks.SearchUrl("مكيّف النسمة", "https://search.example/")));      // the search (test engine)
        Assert.True(s.MayDial("search.example"));
        Assert.False(s.MayDial("evil-link.example"));
        s.Choose(Host(ResultLinks.SearchUrl("مكيّف النسمة")));                                  // the real engine
        Assert.True(s.MayDial(Host(ResultLinks.SearchUrl("x"))!));
        s.Choose(Host("about:blank"));                                                        // RenderAsync clears the view first
        Assert.False(s.MayDial("thin-page.example"));
        s.Choose(Host("https://thin-page.example/ac"));                                       // then the result page
        Assert.True(s.Asked("https://thin-page.example/ac", document: true));
        Assert.True(s.Asked("https://thin-page.example/data.json", document: false));
        Assert.True(s.MayDial("thin-page.example"));
        Assert.False(s.Asked("https://evil-link.example/steal", document: true));
        Assert.False(s.MayDial("evil-link.example"));
        Assert.False(s.MayDial("search.example"));                                            // the engine is not this page's
    }
}
