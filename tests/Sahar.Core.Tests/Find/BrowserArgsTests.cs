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
}
