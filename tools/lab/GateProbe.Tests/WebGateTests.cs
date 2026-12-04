#if GATE_TEST_SEAM
using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Sahar.Lab;

namespace GateProbe.Tests;

public sealed class WebGateTests
{
    private readonly ConcurrentQueue<IPEndPoint> _dialed = new();
    private int _lookups;

    private WebGate Gate(Func<string, int, IPAddress[]>? dns = null, GateLimits? limits = null, IReadOnlyList<(IPAddress, int)>? own = null,
        Func<Socket>? upstream = null) =>
        new(limits ?? new GateLimits(), (host, _) => Task.FromResult((dns ?? ((_, _) => [IPAddress.Parse("203.0.113.7")]))(host, Interlocked.Increment(ref _lookups))),
            (ep, _) =>
            {
                _dialed.Enqueue(ep);
                return upstream is null ? throw new SocketException((int)SocketError.ConnectionRefused) : Task.FromResult(upstream());
            }, () => own ?? [], null);

    private async Task Refused(WebGate g, string target, int status = 403)
    {
        using (g)
        {
            var (got, _, c) = await GateClient.Ask(g, GateClient.Connect(g, target));
            c.Dispose();
            Assert.Equal(status, got);
            Assert.Empty(_dialed);
        }
    }

    [Theory]
    [InlineData("127.0.0.1:443")] [InlineData("127.255.1.2:443")] [InlineData("[::1]:443")]          // loopback
    [InlineData("10.1.2.3:443")] [InlineData("172.16.0.1:443")] [InlineData("172.31.9.9:443")] [InlineData("192.168.1.1:443")]
    [InlineData("[fc00::1]:443")] [InlineData("[fd12:3456::1]:443")] [InlineData("[fec0::1]:443")]   // private v6
    [InlineData("169.254.169.254:443")] [InlineData("[fe80::1]:443")] [InlineData("[fe80::1%2512]:443")]
    [InlineData("100.64.0.1:443")] [InlineData("100.127.255.255:443")]                               // CGNAT
    [InlineData("[::ffff:127.0.0.1]:443")] [InlineData("[::ffff:c0a8:101]:443")] [InlineData("[::ffff:10.0.0.1]:443")] [InlineData("[::127.0.0.1]:443")]
    [InlineData("[64:ff9b::7f00:1]:443")] [InlineData("[2002:c0a8:101::1]:443")]                     // a v4 carried inside a v6
    [InlineData("0.0.0.0:443")] [InlineData("[::]:443")] [InlineData("255.255.255.255:443")] [InlineData("224.0.0.251:443")] [InlineData("[ff02::fb]:443")]
    public Task An_address_that_is_not_public_is_refused(string target) => Refused(Gate(), target);

    [Theory]
    [InlineData("2130706433:443")] [InlineData("017700000001:443")] [InlineData("0x7f000001:443")]   // one number: decimal, octal, hex
    [InlineData("0177.0.0.1:443")] [InlineData("0x7f.0.0.1:443")] [InlineData("127.1:443")] [InlineData("127.0.1:443")]
    [InlineData("203.0.113.0x7:443")] [InlineData("203.0.113.007:443")]                              // public, but not written plainly
    [InlineData("127.0.0.1.:443")] [InlineData("0x7f.1.:443")] [InlineData("1.2.3.4.5:443")]
    public Task A_host_that_is_a_number_in_disguise_is_refused(string target) => Refused(Gate(), target);

    [Theory]
    [InlineData("localhost:443")] [InlineData("LOCALHOST:443")] [InlineData("a.localhost:443")] [InlineData("router:443")] [InlineData("nas.local:443")]
    [InlineData("x.internal:443")] [InlineData("x.lan:443")] [InlineData("x.home.arpa:443")]
    [InlineData("localhost.:443")] [InlineData("example.com.:443")]                                  // a trailing dot: never
    [InlineData("exa mple.com:443")] [InlineData("a@example.com:443")] [InlineData("example.com/x:443")] [InlineData("example.com\\x:443")] [InlineData("ex%61mple.com:443")]
    [InlineData("ｅxample.com:443")] [InlineData("a..example.com:443")] [InlineData(".example.com:443")] [InlineData(":443")] [InlineData("example.com")] [InlineData("[::1:443")]
    public async Task A_name_that_is_local_or_odd_is_refused_without_a_lookup(string target)
    {
        using var g = Gate();
        var (status, _, c) = await GateClient.Ask(g, GateClient.Connect(g, target));
        c.Dispose();
        Assert.Contains(status, new[] { 400, 403 });
        Assert.Empty(_dialed);
        Assert.Equal(0, _lookups);
    }

    [Theory]
    [InlineData("example.com:80")] [InlineData("example.com:8443")] [InlineData("example.com:0")] [InlineData("example.com:+443")] [InlineData("example.com:0443")]
    [InlineData("example.com:65979")] [InlineData("example.com:443:443")]                            // 65979 - 65536 = 443
    public async Task Only_port_443(string target)
    {
        using var g = Gate();
        var (status, _, c) = await GateClient.Ask(g, GateClient.Connect(g, target));
        c.Dispose();
        Assert.Contains(status, new[] { 400, 403 });
        Assert.Empty(_dialed);
    }

    [Theory]
    [InlineData("127.0.0.1")] [InlineData("192.168.1.1")] [InlineData("::1")] [InlineData("fd00::5")] [InlineData("::ffff:10.0.0.1")] [InlineData("0.0.0.0")]
    public Task A_name_that_resolves_to_a_private_address_is_refused(string ip) => Refused(Gate((_, _) => [IPAddress.Parse(ip)]), "evil.example:443");

    [Fact]
    public Task One_private_address_among_public_ones_refuses_the_name() =>
        Refused(Gate((_, _) => [IPAddress.Parse("203.0.113.7"), IPAddress.Parse("192.168.1.1")]), "evil.example:443");

    [Fact]
    public Task A_name_with_no_address_is_refused() => Refused(Gate((_, _) => []), "evil.example:443", 502);

    [Fact]
    public Task A_lookup_that_fails_is_refused() => Refused(Gate((_, _) => throw new SocketException()), "evil.example:443", 502);

    [Theory]
    [InlineData("203.0.113.9", "203.0.113.9", 32)]          // this laptop's own public address
    [InlineData("203.0.113.200", "203.0.113.9", 24)]        // another device on its wire
    [InlineData("2001:db8:1:100::5", "2001:db8:1:100::9", 128)]   // a home device with a public v6 (the ISP gives the home a /56)
    [InlineData("2001:db8:1:1aa::5", "2001:db8:1:100::9", 64)]
    public Task A_public_address_of_the_home_itself_is_refused(string asked, string mine, int prefix) =>
        Refused(Gate((_, _) => [IPAddress.Parse(asked)], own: [(IPAddress.Parse(mine), prefix)]), "evil.example:443");

    [Theory]
    [InlineData("203.0.113.7", "203.0.114.9", 24)]
    [InlineData("203.0.113.7", "10.0.0.2", 0)]              // a VPN that says «everything is my wire» must not cut the whole net
    [InlineData("2001:db8:1:200::5", "2001:db8:1:100::9", 64)]
    public async Task Another_network_is_not_the_home(string asked, string mine, int prefix)
    {
        using var g = Gate((_, _) => [IPAddress.Parse(asked)], own: [(IPAddress.Parse(mine), prefix)]);
        (await GateClient.Ask(g, GateClient.Connect(g, "ok.example:443"))).Client.Dispose();
        Assert.Single(_dialed);
    }

    [Fact]
    public async Task Own_addresses_that_cannot_be_read_refuse_everything()
    {
        using var g = new WebGate(new GateLimits(), (_, _) => Task.FromResult(new[] { IPAddress.Parse("203.0.113.7") }),
            (ep, _) => { _dialed.Enqueue(ep); throw new SocketException(); }, () => throw new InvalidOperationException(), null);
        var (status, _, c) = await GateClient.Ask(g, GateClient.Connect(g, "ok.example:443"));
        c.Dispose();
        Assert.Equal(502, status);
        Assert.Empty(_dialed);
    }

    [Fact]
    public async Task A_name_that_changes_address_between_two_lookups_is_dialed_at_the_checked_one()
    {
        // Lookup 1: public. Any later lookup: loopback. The gate may look once only, and dials that answer.
        using var g = Gate((_, n) => [IPAddress.Parse(n == 1 ? "203.0.113.7" : "127.0.0.1")]);
        (await GateClient.Ask(g, GateClient.Connect(g, "rebind.example:443"))).Client.Dispose();
        Assert.Equal(1, _lookups);
        Assert.Equal(new IPEndPoint(IPAddress.Parse("203.0.113.7"), 443), Assert.Single(_dialed));

        // And the next connection looks again: now private, so refused.
        var (status, _, c) = await GateClient.Ask(g, GateClient.Connect(g, "rebind.example:443"));
        c.Dispose();
        Assert.Equal(403, status);
        Assert.Single(_dialed);
    }

    [Theory]
    [InlineData("GET http://example.com/ HTTP/1.1")] [InlineData("POST http://example.com/ HTTP/1.1")] [InlineData("GET / HTTP/1.1")]
    [InlineData("OPTIONS * HTTP/1.1")] [InlineData("GET https://example.com/ HTTP/1.1")]
    public async Task Plain_http_is_refused(string line)
    {
        using var g = Gate();
        var (status, _, c) = await GateClient.Ask(g, $"{line}\r\nHost: example.com\r\n{GateClient.Auth(g.Password)}\r\n");
        c.Dispose();
        Assert.Equal(403, status);
        Assert.Empty(_dialed);
    }

    [Theory]
    [InlineData("nonsense")] [InlineData("CONNECT example.com:443")] [InlineData("CONNECT example.com:443 HTTP/0.9")] [InlineData("CONNECT  example.com:443 HTTP/1.1")]
    [InlineData("connect example.com:443 HTTP/1.1")]
    public async Task A_broken_request_line_is_refused(string line)
    {
        using var g = Gate();
        var (status, _, c) = await GateClient.Ask(g, $"{line}\r\n{GateClient.Auth(g.Password)}\r\n");
        c.Dispose();
        Assert.Contains(status, new[] { 400, 403 });
        Assert.Empty(_dialed);
    }

    [Fact]
    public async Task A_wrong_or_missing_password_is_407_and_nothing_is_looked_up()
    {
        using var g = Gate();
        foreach (var auth in new[] { "", GateClient.Auth("wrong"), GateClient.Auth(""), GateClient.Auth(g.Password + "x"), "Proxy-Authorization: Basic !!!\r\n",
                                     "Proxy-Authorization: Bearer " + g.Password + "\r\n", GateClient.Auth(g.Password) + GateClient.Auth("wrong"),
                                     GateClient.Auth(g.Password).Replace("Proxy-Authorization", "X-Other") })
        {
            var (status, head, c) = await GateClient.Ask(g, $"CONNECT example.com:443 HTTP/1.1\r\n{auth}\r\n");
            c.Dispose();
            Assert.Equal(407, status);
            Assert.Contains("Proxy-Authenticate: Basic", head);
            Assert.DoesNotContain(g.Password, head);
        }
        Assert.Equal(0, _lookups);
        Assert.Empty(_dialed);
    }

    [Fact]
    public void Every_gate_has_its_own_long_password_and_listens_on_loopback_only()
    {
        using var a = Gate();
        using var b = Gate();
        Assert.NotEqual(a.Password, b.Password);
        Assert.True(a.Password.Length >= 32);
        Assert.Equal(IPAddress.Loopback, a.EndPoint.Address);
    }

    [Fact]
    public async Task A_huge_header_is_cut()
    {
        using var g = Gate(limits: new GateLimits { MaxHeaderBytes = 4096 });
        var (status, _, c) = await GateClient.Ask(g, "CONNECT example.com:443 HTTP/1.1\r\nX: " + new string('a', 4096));
        c.Dispose();
        Assert.Equal(431, status);
        Assert.Empty(_dialed);
    }

    [Fact]
    public async Task A_slow_header_is_cut_even_when_a_byte_keeps_coming()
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
        catch (IOException) { }   // a reset is a cut too
        Assert.InRange(Environment.TickCount64 - start, 300, 4000);
        if (n > 0) Assert.StartsWith("HTTP/1.1 408", Encoding.ASCII.GetString(buf, 0, n));
        c.Dispose();
        await drip;
    }

    [Fact]
    public async Task Too_many_connections_at_once_are_cut()
    {
        using var g = Gate(limits: new GateLimits { MaxConnections = 2 });
        var ct = TestContext.Current.CancellationToken;
        using var a = new TcpClient();
        using var b = new TcpClient();
        await a.ConnectAsync(IPAddress.Loopback, g.Port, ct);
        await b.ConnectAsync(IPAddress.Loopback, g.Port, ct);
        await Task.Delay(200, ct);
        var (status, _, c) = await GateClient.Ask(g, GateClient.Connect(g, "example.com:443"));
        c.Dispose();
        Assert.Contains(status, new[] { 0, 503 });
        Assert.Empty(_dialed);
        a.Dispose();
        b.Dispose();
        await Task.Delay(300, ct);
        (await GateClient.Ask(g, GateClient.Connect(g, "example.com:443"))).Client.Dispose();   // a place is free again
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
    public async Task A_good_tunnel_carries_bytes_both_ways()
    {
        var (near, far, l) = Pair();
        using var _ = l;
        using var g = Gate(upstream: near);
        var ct = TestContext.Current.CancellationToken;
        var (status, _, c) = await GateClient.Ask(g, GateClient.Connect(g, "Example.COM:443") + "early");   // bytes sent with the header are not lost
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
    public async Task A_tunnel_is_cut_when_it_sends_or_takes_too_much()
    {
        var ct = TestContext.Current.CancellationToken;
        foreach (var up in new[] { true, false })
        {
            var (near, far, l) = Pair();
            using var _ = l;
            using var g = Gate(upstream: near, limits: new GateLimits { MaxBytesUp = 10_000, MaxBytesDown = 10_000 });
            var (_, _, c) = await GateClient.Ask(g, GateClient.Connect(g, "example.com:443"));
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
    public async Task A_tunnel_is_cut_after_its_time_even_when_busy_and_when_idle()
    {
        var ct = TestContext.Current.CancellationToken;
        foreach (var limits in new[] { new GateLimits { TunnelTime = TimeSpan.FromMilliseconds(500) }, new GateLimits { IdleTime = TimeSpan.FromMilliseconds(500) } })
        {
            var (near, far, l) = Pair();
            using var _ = l;
            using var g = Gate(upstream: near, limits: limits);
            var (_, _, c) = await GateClient.Ask(g, GateClient.Connect(g, "example.com:443"));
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
    public async Task All_tunnels_together_have_a_ceiling()
    {
        var ct = TestContext.Current.CancellationToken;
        var (near, far, l) = Pair();
        using var _ = l;
        using var g = Gate(upstream: near, limits: new GateLimits { MaxBytesTotal = 5_000 });
        var (_, _, c) = await GateClient.Ask(g, GateClient.Connect(g, "example.com:443"));
        using var __ = c;
        using var site = await far;
        var write = Task.Run(async () => { try { for (int i = 0; i < 20; i++) await new NetworkStream(site).WriteAsync(new byte[1000], ct); } catch (IOException) { } }, ct);
        Assert.InRange(await ReadAll(c.GetStream(), ct), 0, 5_000);
        await write;
        Assert.Equal(503, (await GateClient.Ask(g, GateClient.Connect(g, "example.com:443"))).Status);
    }

    [Fact]
    public async Task Closing_the_gate_cuts_the_open_tunnels()
    {
        var ct = TestContext.Current.CancellationToken;
        var (near, far, l) = Pair();
        using var _ = l;
        var g = Gate(upstream: near);
        var (status, _, c) = await GateClient.Ask(g, GateClient.Connect(g, "example.com:443"));
        using var __ = c;
        Assert.Equal(200, status);
        using var site = await far;
        g.Dispose();
        Assert.Equal(0, await ReadAll(c.GetStream(), ct));
        await Assert.ThrowsAnyAsync<SocketException>(() => new TcpClient().ConnectAsync(IPAddress.Loopback, g.Port, ct).AsTask());
    }
}
#endif
