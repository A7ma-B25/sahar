using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Sahar.Core.Find;
using Sahar.Core.Jobs;

namespace Sahar.Core.Tests.Find;

/// <summary>0.32.1 C2: the only way out of her browser window (probe 3's gate, over plain sockets with a fake lookup and dial).</summary>
public sealed class BrowserGateTests
{
    private readonly ConcurrentQueue<IPEndPoint> _dialed = new();
    private int _lookups;

    private BrowserGate Gate(Func<string, int, IPAddress[]>? dns = null, GateLimits? limits = null, IReadOnlyList<(IPAddress, int)>? own = null,
        Func<Socket>? upstream = null) =>
        new(limits ?? new GateLimits(), (host, _) => Task.FromResult((dns ?? ((_, _) => [IPAddress.Parse("203.0.113.7")]))(host, Interlocked.Increment(ref _lookups))),
            (ep, _) =>
            {
                _dialed.Enqueue(ep);
                return upstream is null ? throw new SocketException((int)SocketError.ConnectionRefused) : Task.FromResult(upstream());
            }, () => own ?? []);

    private static string Auth(string password) =>
        "Proxy-Authorization: Basic " + Convert.ToBase64String(Encoding.ASCII.GetBytes(BrowserGate.UserName + ":" + password)) + "\r\n";

    private static string Connect(BrowserGate g, string target) => $"CONNECT {target} HTTP/1.1\r\nHost: {target}\r\n{Auth(g.Password)}\r\n";

    /// <summary>One raw request; reads until the header ends or the gate closes. Status 0: closed with no answer.</summary>
    private static async Task<(int Status, string Head, TcpClient Client)> Ask(BrowserGate g, string request)
    {
        var c = new TcpClient();
        await c.ConnectAsync(IPAddress.Loopback, g.Port, TestContext.Current.CancellationToken);
        var s = c.GetStream();
        using var t = new CancellationTokenSource(5000);
        var head = new StringBuilder();
        try
        {
            await s.WriteAsync(Encoding.UTF8.GetBytes(request), t.Token);
            var one = new byte[1];
            while (!head.ToString().EndsWith("\r\n\r\n", StringComparison.Ordinal) && await s.ReadAsync(one, t.Token) == 1) head.Append((char)one[0]);
        }
        catch (IOException) { }
        var text = head.ToString();
        return (text.StartsWith("HTTP/1.1 ", StringComparison.Ordinal) ? int.Parse(text.AsSpan(9, 3)) : 0, text, c);
    }

    private async Task Refused(BrowserGate g, string target, params int[] status)
    {
        using (g)
        {
            var (got, _, c) = await Ask(g, Connect(g, target));
            c.Dispose();
            Assert.Contains(got, status.Length == 0 ? [403] : status);
            Assert.Empty(_dialed);
        }
    }

    [Theory]
    [InlineData("127.0.0.1")] [InlineData("192.168.1.1")] [InlineData("10.1.2.3")] [InlineData("172.16.0.1")] [InlineData("100.64.0.1")]
    [InlineData("::1")] [InlineData("fd00::5")] [InlineData("fe80::1")] [InlineData("::ffff:10.0.0.1")] [InlineData("::ffff:127.0.0.1")]
    [InlineData("64:ff9b::7f00:1")] [InlineData("2002:c0a8:101::1")] [InlineData("169.254.169.254")] [InlineData("0.0.0.0")] [InlineData("224.0.0.251")]
    public Task Dial_PrivateAddress_IsRefused(string ip) => Refused(Gate((_, _) => [IPAddress.Parse(ip)]), "evil.example:443");

    [Fact]
    public Task AnyPrivateAmongMany_IsRefused() =>
        Refused(Gate((_, _) => [IPAddress.Parse("203.0.113.7"), IPAddress.Parse("192.168.1.1")]), "evil.example:443");

    [Theory]
    [InlineData("127.0.0.1:443")] [InlineData("192.168.1.1:443")] [InlineData("203.0.113.7:443")] [InlineData("[::1]:443")] [InlineData("[2001:db8::1]:443")]
    [InlineData("[::ffff:c0a8:101]:443")] [InlineData("2130706433:443")] [InlineData("0x7f000001:443")] [InlineData("0177.0.0.1:443")] [InlineData("127.1:443")]
    [InlineData("203.0.113.0x7:443")] [InlineData("127.0.0.1.:443")] [InlineData("1.2.3.4.5:443")]
    public async Task IpLiteral_IsRefused(string target)
    {
        await Refused(Gate(), target, 400, 403);
        Assert.Equal(0, _lookups);
    }

    [Theory]
    [InlineData("localhost:443")] [InlineData("LOCALHOST:443")] [InlineData("a.localhost:443")] [InlineData("router:443")] [InlineData("nas.local:443")]
    [InlineData("x.internal:443")] [InlineData("x.lan:443")] [InlineData("x.home.arpa:443")] [InlineData("example.com.:443")]
    [InlineData("exa mple.com:443")] [InlineData("a@example.com:443")] [InlineData("example.com/x:443")] [InlineData("ex%61mple.com:443")]
    [InlineData("ｅxample.com:443")] [InlineData("a..example.com:443")] [InlineData(".example.com:443")] [InlineData(":443")] [InlineData("example.com")]
    public async Task LocalOrOddName_IsRefused_WithoutALookup(string target)
    {
        await Refused(Gate(), target, 400, 403);
        Assert.Equal(0, _lookups);
    }

    [Theory]
    [InlineData("example.com:80")] [InlineData("example.com:8443")] [InlineData("example.com:0")] [InlineData("example.com:+443")] [InlineData("example.com:0443")]
    [InlineData("example.com:65979")] [InlineData("example.com:443:443")]
    public Task OtherPort_IsRefused(string target) => Refused(Gate(), target, 400, 403);

    [Theory]
    [InlineData("GET http://example.com/ HTTP/1.1")] [InlineData("POST http://example.com/ HTTP/1.1")] [InlineData("GET / HTTP/1.1")]
    [InlineData("GET https://example.com/ HTTP/1.1")]
    public async Task PlainHttp_IsRefused(string line)
    {
        using var g = Gate();
        var (status, _, c) = await Ask(g, $"{line}\r\nHost: example.com\r\n{Auth(g.Password)}\r\n");
        c.Dispose();
        Assert.Equal(403, status);
        Assert.Empty(_dialed);
    }

    [Theory]
    [InlineData("nonsense")] [InlineData("CONNECT example.com:443")] [InlineData("CONNECT example.com:443 HTTP/0.9")] [InlineData("connect example.com:443 HTTP/1.1")]
    public async Task BrokenRequestLine_IsRefused(string line)
    {
        using var g = Gate();
        var (status, _, c) = await Ask(g, $"{line}\r\n{Auth(g.Password)}\r\n");
        c.Dispose();
        Assert.Contains(status, new[] { 400, 403 });
        Assert.Empty(_dialed);
    }

    [Fact]
    public async Task NoPassword_Is407()
    {
        using var g = Gate();
        foreach (var auth in new[] { "", Auth("wrong"), Auth(""), Auth(g.Password + "x"), "Proxy-Authorization: Bearer " + g.Password + "\r\n",
                                     Auth(g.Password) + Auth("wrong"), Auth(g.Password).Replace("Proxy-Authorization", "X-Other") })
        {
            var (status, head, c) = await Ask(g, $"CONNECT example.com:443 HTTP/1.1\r\n{auth}\r\n");
            c.Dispose();
            Assert.Equal(407, status);
            Assert.Contains("Proxy-Authenticate: Basic", head);
            Assert.DoesNotContain(g.Password, head);
        }
        Assert.Equal(0, _lookups);
        Assert.Empty(_dialed);
    }

    [Fact]
    public void EveryGate_HasItsOwnPassword_OnLoopbackOnly()
    {
        using var a = Gate();
        using var b = Gate();
        Assert.NotEqual(a.Password, b.Password);
        Assert.True(a.Password.Length >= 32);
        Assert.Equal(IPAddress.Loopback, a.EndPoint.Address);
    }

    [Fact]
    public Task NameWithNoAddress_IsRefused() => Refused(Gate((_, _) => []), "evil.example:443", 502);

    [Fact]
    public Task FailedLookup_IsRefused() => Refused(Gate((_, _) => throw new SocketException()), "evil.example:443", 502);

    [Theory]
    [InlineData("203.0.113.9", "203.0.113.9", 32)]
    [InlineData("203.0.113.200", "203.0.113.9", 24)]
    [InlineData("2001:db8:1:100::5", "2001:db8:1:100::9", 128)]
    [InlineData("2001:db8:1:1aa::5", "2001:db8:1:100::9", 64)]
    public Task PublicAddressOfTheHome_IsRefused(string asked, string mine, int prefix) =>
        Refused(Gate((_, _) => [IPAddress.Parse(asked)], own: [(IPAddress.Parse(mine), prefix)]), "evil.example:443");

    [Theory]
    [InlineData("203.0.113.7", "203.0.114.9", 24)]
    [InlineData("203.0.113.7", "10.0.0.2", 0)]
    [InlineData("2001:db8:1:200::5", "2001:db8:1:100::9", 64)]
    public async Task AnotherNetwork_IsNotTheHome(string asked, string mine, int prefix)
    {
        using var g = Gate((_, _) => [IPAddress.Parse(asked)], own: [(IPAddress.Parse(mine), prefix)]);
        (await Ask(g, Connect(g, "ok.example:443"))).Client.Dispose();
        Assert.Single(_dialed);
    }

    [Fact]
    public async Task OwnAddressesUnreadable_RefuseEverything()
    {
        using var g = new BrowserGate(new GateLimits(), (_, _) => Task.FromResult(new[] { IPAddress.Parse("203.0.113.7") }),
            (ep, _) => { _dialed.Enqueue(ep); throw new SocketException(); }, () => throw new InvalidOperationException());
        var (status, _, c) = await Ask(g, Connect(g, "ok.example:443"));
        c.Dispose();
        Assert.Equal(502, status);
        Assert.Empty(_dialed);
    }

    [Fact]
    public async Task DnsChange_IsDialedAtTheCheckedAddress()
    {
        using var g = Gate((_, n) => [IPAddress.Parse(n == 1 ? "203.0.113.7" : "127.0.0.1")]);
        (await Ask(g, Connect(g, "rebind.example:443"))).Client.Dispose();
        Assert.Equal(1, _lookups);
        Assert.Equal(new IPEndPoint(IPAddress.Parse("203.0.113.7"), 443), Assert.Single(_dialed));

        var (status, _, c) = await Ask(g, Connect(g, "rebind.example:443"));
        c.Dispose();
        Assert.Equal(403, status);
        Assert.Single(_dialed);
    }

    [Fact]
    public async Task HugeHeader_IsCut()
    {
        using var g = Gate(limits: new GateLimits { MaxHeaderBytes = 4096 });
        var (status, _, c) = await Ask(g, "CONNECT example.com:443 HTTP/1.1\r\nX: " + new string('a', 4096));
        c.Dispose();
        Assert.Equal(431, status);
        Assert.Empty(_dialed);
    }

    [Fact]
    public async Task SlowHeader_IsCut_EvenWhenAByteKeepsComing()
    {
        using var g = Gate(limits: new GateLimits { HeaderTimeout = TimeSpan.FromMilliseconds(400) });
        using var c = new TcpClient();
        var ct = TestContext.Current.CancellationToken;
        await c.ConnectAsync(IPAddress.Loopback, g.Port, ct);
        var s = c.GetStream();
        var start = Environment.TickCount64;
        var drip = Task.Run(async () =>
        {
            try { while (true) { await s.WriteAsync("C"u8.ToArray(), ct); await Task.Delay(50, ct); } }
            catch (Exception) { }
        }, ct);
        var buf = new byte[256];
        int n = 0;
        try { n = await s.ReadAsync(buf, ct).AsTask().WaitAsync(TimeSpan.FromSeconds(5), ct); }
        catch (IOException) { }
        Assert.InRange(Environment.TickCount64 - start, 300, 4000);
        if (n > 0) Assert.StartsWith("HTTP/1.1 408", Encoding.ASCII.GetString(buf, 0, n));
        c.Dispose();
        await drip;
    }

    [Fact]
    public async Task TooManyConnections_AreCut()
    {
        using var g = Gate(limits: new GateLimits { MaxConnections = 2 });
        var ct = TestContext.Current.CancellationToken;
        using var a = new TcpClient();
        using var b = new TcpClient();
        await a.ConnectAsync(IPAddress.Loopback, g.Port, ct);
        await b.ConnectAsync(IPAddress.Loopback, g.Port, ct);
        await Task.Delay(200, ct);
        var (status, _, c) = await Ask(g, Connect(g, "example.com:443"));
        c.Dispose();
        Assert.Contains(status, new[] { 0, 503 });
        Assert.Empty(_dialed);
        a.Dispose();
        b.Dispose();
        await Task.Delay(300, ct);
        (await Ask(g, Connect(g, "example.com:443"))).Client.Dispose();
        Assert.Single(_dialed);
    }

    /// <summary>An upstream for a good tunnel: the gate gets one end, the test the other.</summary>
    private static (Func<Socket> Gate, Task<Socket> Far, TcpListener Listener) Pair()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        return (() =>
        {
            var s = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
            s.Connect(l.LocalEndpoint);
            return s;
        }, l.AcceptSocketAsync(), l);
    }

    private static async Task<int> ReadAll(NetworkStream s, CancellationToken ct)
    {
        var buf = new byte[4096];
        int total = 0;
        try { while (await s.ReadAsync(buf, ct).AsTask().WaitAsync(TimeSpan.FromSeconds(5), ct) is var n and > 0) total += n; }
        catch (IOException) { }
        return total;
    }

    [Fact]
    public async Task GoodTunnel_CarriesBytesBothWays()
    {
        var (near, far, l) = Pair();
        using var _ = l;
        using var g = Gate(upstream: near);
        var ct = TestContext.Current.CancellationToken;
        var (status, _, c) = await Ask(g, Connect(g, "Example.COM:443") + "early");
        using var __ = c;
        Assert.Equal(200, status);
        using var site = await far;
        var buf = new byte[5];
        await new NetworkStream(site).ReadExactlyAsync(buf, ct);
        Assert.Equal("early", Encoding.ASCII.GetString(buf));
        site.Send("hi"u8);
        var two = new byte[2];
        await c.GetStream().ReadExactlyAsync(two, ct);
        Assert.Equal("hi", Encoding.ASCII.GetString(two));
        site.Close();
        Assert.Equal(0, await ReadAll(c.GetStream(), ct));
    }

    [Fact]
    public async Task Tunnel_IsCut_WhenItSendsOrTakesTooMuch()
    {
        var ct = TestContext.Current.CancellationToken;
        foreach (var up in new[] { true, false })
        {
            var (near, far, l) = Pair();
            using var _ = l;
            using var g = Gate(upstream: near, limits: new GateLimits { MaxBytesUp = 10_000, MaxBytesDown = 10_000 });
            var (_, _, c) = await Ask(g, Connect(g, "example.com:443"));
            using var __ = c;
            using var site = await far;
            var from = up ? c.GetStream() : new NetworkStream(site);
            var to = up ? new NetworkStream(site) : c.GetStream();
            var write = Task.Run(async () => { try { for (int i = 0; i < 100; i++) await from.WriteAsync(new byte[1000], ct); } catch (IOException) { } }, ct);
            Assert.InRange(await ReadAll(to, ct), 0, 10_000);
            await write;
        }
    }

    [Fact]
    public async Task Tunnel_IsCutAfterItsTime_BusyOrIdle()
    {
        var ct = TestContext.Current.CancellationToken;
        foreach (var limits in new[] { new GateLimits { TunnelTime = TimeSpan.FromMilliseconds(500) }, new GateLimits { IdleTime = TimeSpan.FromMilliseconds(500) } })
        {
            var (near, far, l) = Pair();
            using var _ = l;
            using var g = Gate(upstream: near, limits: limits);
            var (_, _, c) = await Ask(g, Connect(g, "example.com:443"));
            using var __ = c;
            using var site = await far;
            bool busy = limits.TunnelTime < TimeSpan.FromSeconds(1);
            var drip = Task.Run(async () => { try { while (busy) { site.Send("x"u8); await Task.Delay(50, ct); } } catch (Exception) { } }, ct);
            var start = Environment.TickCount64;
            await ReadAll(c.GetStream(), ct);
            Assert.InRange(Environment.TickCount64 - start, 300, 4000);
            await drip;
        }
    }

    [Fact]
    public async Task AllTunnelsTogether_HaveACeiling()
    {
        var ct = TestContext.Current.CancellationToken;
        var (near, far, l) = Pair();
        using var _ = l;
        using var g = Gate(upstream: near, limits: new GateLimits { MaxBytesTotal = 5_000 });
        var (_, _, c) = await Ask(g, Connect(g, "example.com:443"));
        using var __ = c;
        using var site = await far;
        var write = Task.Run(async () => { try { for (int i = 0; i < 20; i++) await new NetworkStream(site).WriteAsync(new byte[1000], ct); } catch (IOException) { } }, ct);
        Assert.InRange(await ReadAll(c.GetStream(), ct), 0, 5_000);
        await write;
        Assert.Equal(503, (await Ask(g, Connect(g, "example.com:443"))).Status);
    }

    [Fact]
    public async Task ClosingTheGate_CutsTheOpenTunnels()
    {
        var ct = TestContext.Current.CancellationToken;
        var (near, far, l) = Pair();
        using var _ = l;
        var g = Gate(upstream: near);
        var (status, _, c) = await Ask(g, Connect(g, "example.com:443"));
        using var __ = c;
        Assert.Equal(200, status);
        using var site = await far;
        g.Dispose();
        Assert.Equal(0, await ReadAll(c.GetStream(), ct));
        await Assert.ThrowsAnyAsync<SocketException>(() => new TcpClient().ConnectAsync(IPAddress.Loopback, g.Port, ct).AsTask());
    }

    [Theory]
    [InlineData("127.0.0.1:443")] [InlineData("[::1]:443")] [InlineData("localhost:443")] [InlineData("10.0.0.1:443")]
    public async Task TheRealGate_RefusesTheBasics(string target)
    {
        using var g = new BrowserGate(new GateLimits());
        var (status, _, c) = await Ask(g, Connect(g, target));
        c.Dispose();
        Assert.Equal(403, status);
    }

    [Fact]
    public async Task TestNames_DialLoopback_OnlyWhenListed()
    {
        var (near, far, l) = Pair();
        using var _ = l;
        using var g = new BrowserGate(new GateLimits(), (h, _) => { Interlocked.Increment(ref _lookups); return Task.FromResult(new[] { IPAddress.Parse("10.0.0.1") }); },
            (ep, _) => { _dialed.Enqueue(ep); return Task.FromResult(near()); }, () => [], TestHosts.Parse("search.fake.example"));
        var (status, _, c) = await Ask(g, Connect(g, "Search.Fake.Example:443"));
        c.Dispose();
        Assert.Equal(200, status);
        Assert.Equal(new IPEndPoint(IPAddress.Loopback, 443), Assert.Single(_dialed));
        Assert.Equal(0, _lookups);
        (await far).Dispose();

        // Any other name is checked as always (here: it resolves to a private address).
        Assert.Equal(403, (await Ask(g, Connect(g, "other.example:443"))).Status);
        Assert.Single(_dialed);
    }

    [Fact]
    public async Task Counts_HoldCodesOnly()
    {
        using var g = Gate();
        (await Ask(g, Connect(g, "secret-name.example:80"))).Client.Dispose();
        (await Ask(g, "CONNECT secret-name.example:443 HTTP/1.1\r\n\r\n")).Client.Dispose();
        Assert.Equal(1, g.Counts["port"]);
        Assert.Equal(1, g.Counts["auth"]);
        Assert.DoesNotContain(g.Counts.Keys, k => k.Contains("secret", StringComparison.Ordinal));
    }

    /// <summary>UI find (CI 47302576213): her window's rule of the moment (<see cref="BrowserSites"/>) is asked before any
    /// lookup: a name her job did not choose is refused, whatever asked for it.</summary>
    [Fact]
    public async Task SiteRule_RefusesANameTheJobDidNotChoose_BeforeAnyLookup()
    {
        var (near, far, l) = Pair();
        using var _ = l;
        using var g = Gate(upstream: near);
        g.Sites = h => h == "chosen.example";
        var (status, _, c) = await Ask(g, Connect(g, "evil-link.example:443"));
        c.Dispose();
        Assert.Equal(403, status);
        Assert.Equal(0, _lookups);
        Assert.Empty(_dialed);
        Assert.Equal(1, g.Counts["site"]);
        var chosen = await Ask(g, Connect(g, "Chosen.example:443"));
        chosen.Client.Dispose();
        Assert.Equal(200, chosen.Status);
        (await far).Dispose();
    }
}
