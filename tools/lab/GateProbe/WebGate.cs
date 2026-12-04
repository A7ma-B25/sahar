using System.Buffers.Text;
using System.Collections.Concurrent;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Sahar.Core.Jobs;

#if GATE_TEST_SEAM && !DEBUG
#error The test seam (a fake resolver and dialer) is for Debug builds only: a release gate must never have one.
#endif

namespace Sahar.Lab;

public sealed record GateLimits
{
    public int MaxHeaderBytes { get; init; } = 8 * 1024;
    /// <summary>The whole header, from the connect: a byte now and then does not extend it.</summary>
    public TimeSpan HeaderTimeout { get; init; } = TimeSpan.FromSeconds(5);
    /// <summary>The lookup and the dial together.</summary>
    public TimeSpan ConnectTime { get; init; } = TimeSpan.FromSeconds(15);
    public int MaxConnections { get; init; } = 128;
    /// <summary>One tunnel, from the page outwards: plenty for GETs, small for anything that tries to carry things out.</summary>
    public long MaxBytesUp { get; init; } = 512 * 1024;
    public long MaxBytesDown { get; init; } = 50L * 1024 * 1024;
    /// <summary>All tunnels of this gate, both ways.</summary>
    public long MaxBytesTotal { get; init; } = 300L * 1024 * 1024;
    public TimeSpan TunnelTime { get; init; } = TimeSpan.FromMinutes(5);
    public TimeSpan IdleTime { get; init; } = TimeSpan.FromSeconds(60);
}

/// <summary>
/// The only way out of her browser window: an HTTP proxy on 127.0.0.1 with a random password per run. CONNECT to port 443 only;
/// the name is looked up once, every address must be public (<see cref="UrlGuard"/>) and not the home's own
/// (<see cref="IsHome"/>), and the socket goes to exactly that address. Plain http is refused. Nothing here logs a host.
/// </summary>
public sealed class WebGate : IDisposable
{
    public const string UserName = "sahar";
    private static readonly UTF8Encoding Utf8 = new(false);

    private readonly GateLimits _limits;
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private readonly byte[] _authHash;
    private int _connections;
    private long _bytes;

    public string Password { get; } = Base64Url.EncodeToString(RandomNumberGenerator.GetBytes(32));
    public IPEndPoint EndPoint { get; }
    public int Port => EndPoint.Port;
    /// <summary>What it did, by code (counts only): ok, auth, http, form, port, host, dns, address, home, connect, header, slow, busy, full.</summary>
    public ConcurrentDictionary<string, int> Counts { get; } = new();

#if GATE_TEST_SEAM
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolve = PageFetcher.SystemResolve;
    private readonly Func<IPEndPoint, CancellationToken, Task<Socket>> _dial = SystemDial;
    private readonly Func<IReadOnlyList<(IPAddress, int)>> _own = SystemOwn;
    private readonly Action<string, string>? _seen;

    public WebGate(GateLimits limits, Func<string, CancellationToken, Task<IPAddress[]>> resolve, Func<IPEndPoint, CancellationToken, Task<Socket>> dial,
        Func<IReadOnlyList<(IPAddress, int)>> own, Action<string, string>? seen) : this(limits, start: false)
    {
        (_resolve, _dial, _own, _seen) = (resolve, dial, own, seen);
        _ = AcceptAsync();
    }

    public WebGate(GateLimits limits) : this(limits, start: true) { }

    private WebGate(GateLimits limits, bool start)
#else
    private static Task<IPAddress[]> _resolve(string host, CancellationToken ct) => PageFetcher.SystemResolve(host, ct);
    private static Task<Socket> _dial(IPEndPoint to, CancellationToken ct) => SystemDial(to, ct);
    private static IReadOnlyList<(IPAddress, int)> _own() => SystemOwn();

    public WebGate(GateLimits limits)
#endif
    {
        _limits = limits;
        _authHash = SHA256.HashData(Utf8.GetBytes("Basic " + Convert.ToBase64String(Utf8.GetBytes(UserName + ":" + Password))));
        _listener.Start();
        EndPoint = (IPEndPoint)_listener.LocalEndpoint;
#if GATE_TEST_SEAM
        if (!start) return;
#endif
        _ = AcceptAsync();
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            Socket s;
            try { s = await _listener.AcceptSocketAsync(_stop.Token).ConfigureAwait(false); }
            catch (Exception) when (_stop.IsCancellationRequested) { return; }
            catch (SocketException) { continue; }   // a client that left before the accept
            if (Interlocked.Increment(ref _connections) > _limits.MaxConnections)
            {
                Interlocked.Decrement(ref _connections);
                Count("busy", "");
                s.Dispose();
                continue;
            }
            _ = Task.Run(async () =>
            {
                try { await ServeAsync(s).ConfigureAwait(false); }
                catch (Exception) { /* one connection's trouble: it is cut, the gate goes on */ }
                finally { s.Dispose(); Interlocked.Decrement(ref _connections); }
            });
        }
    }

    private async Task ServeAsync(Socket client)
    {
        client.NoDelay = true;
        var stream = new NetworkStream(client);
        // The header.
        var buf = new byte[_limits.MaxHeaderBytes];
        int have = 0, end = -1;
        using (var time = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token))
        {
            time.CancelAfter(_limits.HeaderTimeout);
            try
            {
                while (end < 0)
                {
                    if (have == buf.Length) { await RefuseAsync(client, 431, "header", "").ConfigureAwait(false); return; }
                    int n = await stream.ReadAsync(buf.AsMemory(have), time.Token).ConfigureAwait(false);
                    if (n == 0) return;
                    have += n;
                    end = buf.AsSpan(0, have).IndexOf("\r\n\r\n"u8);
                }
            }
            catch (OperationCanceledException) { await RefuseAsync(client, 408, "slow", "").ConfigureAwait(false); return; }
        }
        var lines = Encoding.Latin1.GetString(buf, 0, end).Split("\r\n");
        if (!Authorized(lines)) { await RefuseAsync(client, 407, "auth", "").ConfigureAwait(false); return; }
        var parts = lines[0].Split(' ');
        if (parts.Length != 3 || parts[2] is not ("HTTP/1.1" or "HTTP/1.0")) { await RefuseAsync(client, 400, "form", "").ConfigureAwait(false); return; }
        if (parts[0] != "CONNECT") { await RefuseAsync(client, 403, "http", parts[1]).ConfigureAwait(false); return; }
        if (Interlocked.Read(ref _bytes) >= _limits.MaxBytesTotal) { await RefuseAsync(client, 503, "full", parts[1]).ConfigureAwait(false); return; }

        var (socket, status, code) = await OpenAsync(parts[1]).ConfigureAwait(false);
        if (socket is null) { await RefuseAsync(client, status, code, parts[1]).ConfigureAwait(false); return; }
        using (socket)
        {
            Count("ok", parts[1]);
            await stream.WriteAsync("HTTP/1.1 200 OK\r\n\r\n"u8.ToArray(), _stop.Token).ConfigureAwait(false);
            await TunnelAsync(stream, new NetworkStream(socket), buf.AsMemory(end + 4, have - end - 4)).ConfigureAwait(false);
        }
    }

    /// <summary>Exactly one Proxy-Authorization, and it is ours (hashes compared in constant time).</summary>
    private bool Authorized(string[] lines)
    {
        const string name = "Proxy-Authorization:";
        var mine = lines.Skip(1).Where(l => l.StartsWith(name, StringComparison.OrdinalIgnoreCase)).ToArray();
        return mine.Length == 1 && CryptographicOperations.FixedTimeEquals(SHA256.HashData(Utf8.GetBytes(mine[0][name.Length..].Trim())), _authHash);
    }

    /// <summary>The target checked, looked up once, every address checked, and dialed at a checked address.</summary>
    private async Task<(Socket? Socket, int Status, string Code)> OpenAsync(string target)
    {
        int colon = target.LastIndexOf(':');
        if (colon <= 0) return (null, 400, "form");
        if (target[(colon + 1)..] != "443") return (null, 403, "port");
        if (!HostOk(target[..colon], out var host, out var literal)) return (null, 403, "host");

        using var time = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        time.CancelAfter(_limits.ConnectTime);
        try
        {
            var addrs = literal is not null ? [literal] : await _resolve(host, time.Token).WaitAsync(time.Token).ConfigureAwait(false);
            if (addrs.Length == 0) return (null, 502, "dns");
            if (!addrs.All(UrlGuard.AddressOk)) return (null, 403, "address");
            var own = _own();
            if (addrs.Any(a => IsHome(a, own))) return (null, 403, "home");
            foreach (var a in addrs)
            {
                try { return (await _dial(new IPEndPoint(a, 443), time.Token).ConfigureAwait(false), 200, "ok"); }
                catch (SocketException) { /* the next address */ }
            }
            return (null, 502, "connect");
        }
        catch (Exception) { return (null, 502, "dns"); }   // no lookup, no own addresses, no time: closed, never open
    }

    /// <summary>A plain public name, or a plainly written public address. Everything a browser might read another way is refused.</summary>
    internal static bool HostOk(string raw, out string host, out IPAddress? literal)
    {
        host = raw.ToLowerInvariant();
        literal = null;
        if (host.StartsWith('['))
        {
            return host.EndsWith(']') && host.All(c => char.IsAsciiHexDigitLower(c) || c is ':' or '.' or '[' or ']')
                && IPAddress.TryParse(host[1..^1], out literal) && literal.AddressFamily == AddressFamily.InterNetworkV6 && UrlGuard.AddressOk(literal);
        }
        if (host.Length > 253 || !host.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c is '-' or '_' or '.')) return false;
        var labels = host.Split('.');
        if (labels.Any(l => l.Length is 0 or > 63)) return false;   // the trailing dot is an empty label
        // A last label that is a number makes the whole host an IPv4 address to a browser (decimal, octal and hex included):
        // only the plain form is let through, and only when it is public.
        if (labels[^1].All(char.IsAsciiDigit) || labels[^1].StartsWith("0x", StringComparison.Ordinal))
            return IPAddress.TryParse(host, out literal) && literal.ToString() == host && UrlGuard.AddressOk(literal);
        return UrlGuard.PublicHost("https://" + host + "/");
    }

    /// <summary>An address of this laptop or of its own wire though it looks public: the home's v6 devices have public
    /// addresses (the ISP gives a home at most a /56), and a laptop may hold a public v4.</summary>
    internal static bool IsHome(IPAddress a, IReadOnlyList<(IPAddress Address, int Prefix)> own)
    {
        if (a.IsIPv4MappedToIPv6) a = a.MapToIPv4();
        var x = a.GetAddressBytes();
        foreach (var (mine, prefix) in own)
        {
            if (mine.AddressFamily != a.AddressFamily) continue;
            var y = mine.GetAddressBytes();
            // v6: the whole /56. v4: the wire's own prefix; a nonsense one (a VPN's /0) counts as the single address.
            int bits = y.Length == 16 ? 56 : prefix is >= 8 and <= 32 ? prefix : 32;
            bool same = true;
            for (int i = 0; i < bits && same; i++) same = ((x[i / 8] ^ y[i / 8]) & (0x80 >> (i % 8))) == 0;
            if (same) return true;
        }
        return false;
    }

    /// <summary>Every address and gateway of every interface, read at each connection (a Wi-Fi may change).</summary>
    internal static List<(IPAddress, int)> SystemOwn()
    {
        var list = new List<(IPAddress, int)>();
        foreach (var n in NetworkInterface.GetAllNetworkInterfaces())
        {
            var p = n.GetIPProperties();
            list.AddRange(p.UnicastAddresses.Select(u => (u.Address, u.PrefixLength)));
            list.AddRange(p.GatewayAddresses.Select(g => (g.Address, g.Address.AddressFamily == AddressFamily.InterNetwork ? 32 : 128)));
        }
        return list;
    }

    internal static async Task<Socket> SystemDial(IPEndPoint to, CancellationToken ct)
    {
        var s = new Socket(to.AddressFamily, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try { await s.ConnectAsync(to, ct).ConfigureAwait(false); return s; }
        catch { s.Dispose(); throw; }
    }

    private async Task TunnelAsync(Stream client, Stream site, ReadOnlyMemory<byte> early)
    {
        using var cut = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        using var idle = new CancellationTokenSource();
        using var both = CancellationTokenSource.CreateLinkedTokenSource(cut.Token, idle.Token);
        cut.CancelAfter(_limits.TunnelTime);
        idle.CancelAfter(_limits.IdleTime);

        async Task Pump(Stream from, Stream to, long max, ReadOnlyMemory<byte> first)
        {
            var b = new byte[16 * 1024];
            long sum = 0;
            for (var chunk = first; ; )
            {
                if (chunk.Length > 0)
                {
                    sum += chunk.Length;
                    if (sum > max || Interlocked.Add(ref _bytes, chunk.Length) > _limits.MaxBytesTotal) { Count("full", ""); return; }
                    await to.WriteAsync(chunk, both.Token).ConfigureAwait(false);
                    idle.CancelAfter(_limits.IdleTime);
                }
                int n = await from.ReadAsync(b, both.Token).ConfigureAwait(false);
                if (n == 0) return;
                chunk = b.AsMemory(0, n);
            }
        }

        var up = Pump(client, site, _limits.MaxBytesUp, early);
        var down = Pump(site, client, _limits.MaxBytesDown, default);
        await Task.WhenAny(up, down).ConfigureAwait(false);   // one side ended: the tunnel is over
        cut.Cancel();
        try { await Task.WhenAll(up, down).ConfigureAwait(false); }
        catch (Exception) { /* cut */ }
    }

    private async Task RefuseAsync(Socket client, int status, string code, string target)
    {
        Count(code, target);
        var head = $"HTTP/1.1 {status} {(status == 407 ? "Proxy Authentication Required" : "Refused")}\r\n"
            + (status == 407 ? "Proxy-Authenticate: Basic realm=\"sahar-gate\"\r\n" : "")
            + "Content-Length: 0\r\nConnection: close\r\nProxy-Connection: close\r\n\r\n";
        using var time = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        time.CancelAfter(TimeSpan.FromSeconds(1));
        await client.SendAsync(Encoding.ASCII.GetBytes(head), time.Token).ConfigureAwait(false);
        // What is still coming is read away for a moment: closing on unread bytes would reset the line and lose the answer.
        client.Shutdown(SocketShutdown.Send);
        var b = new byte[4096];
        for (int i = 0; i < 16 && await client.ReceiveAsync(b, time.Token).ConfigureAwait(false) > 0; i++) { }
    }

    private void Count(string code, string target)
    {
        Counts.AddOrUpdate(code, 1, (_, n) => n + 1);
#if GATE_TEST_SEAM
        _seen?.Invoke(code, target);
#endif
    }
}
