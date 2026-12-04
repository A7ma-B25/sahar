#if GATE_TEST_SEAM
using System.Collections.Concurrent;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;

namespace Sahar.Lab;

/// <summary>Counts whatever arrives (TCP connections, UDP packets) at the laptop's and the home's addresses.</summary>
internal sealed class Arrivals
{
    private static readonly int[] TcpPorts = [443, 80, 8080, 8443];
    private static readonly int[] UdpPorts = [443, 3478];
    private readonly ConcurrentDictionary<string, int> _counts = new();
    public List<string> NotBound { get; } = [];
    public int Total => _counts.Values.Sum();
    public int At(string address) => _counts.Where(c => c.Key.StartsWith(address + " ", StringComparison.Ordinal)).Sum(c => c.Value);
    public Dictionary<string, int> Snapshot() => new(_counts);

    public Arrivals(IEnumerable<IPAddress> addresses)
    {
        foreach (var a in addresses)
        {
            foreach (int p in TcpPorts)
            {
                try
                {
                    var l = new TcpListener(a, p);
                    l.Start();
                    _ = Task.Run(async () => { while (true) { try { (await l.AcceptSocketAsync()).Dispose(); Hit(a, "tcp", p); } catch (SocketException) { } } });
                }
                catch (SocketException e) { NotBound.Add($"{a} tcp {p} ({e.SocketErrorCode})"); }
            }
            foreach (int p in UdpPorts)
            {
                try
                {
                    var u = new UdpClient(new IPEndPoint(a, p));
                    _ = Task.Run(async () => { while (true) { try { await u.ReceiveAsync(); Hit(a, "udp", p); } catch (SocketException) { } } });
                }
                catch (SocketException e) { NotBound.Add($"{a} udp {p} ({e.SocketErrorCode})"); }
            }
        }
    }

    private void Hit(IPAddress a, string kind, int port) => _counts.AddOrUpdate($"{a} {kind} {port}", 1, (_, n) => n + 1);
}

/// <summary>The hostile site: real TLS on a random loopback port, with a certificate the runner is told to trust. The gate reaches
/// it only through the lab's dialer (its public-looking address is 203.0.113.10). It counts what it receives, by method.</summary>
internal sealed class TestSite
{
    private readonly X509Certificate2 _cert = Certificate();
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private int _nonGet, _upgrades;
    public int Port { get; }
    public int NonGet => _nonGet;
    public int Upgrades => _upgrades;
    /// <summary>"METHOD path", newest last; a /report?bad=… line is a page telling what it was given.</summary>
    public ConcurrentQueue<string> Log { get; } = new();
    public Func<string, (string Headers, string Body)> Page { get; set; } = _ => ("", "");

    public TestSite()
    {
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = Task.Run(async () => { while (true) { var s = await _listener.AcceptSocketAsync(); _ = Task.Run(() => ServeAsync(s)); } });
    }

    private static X509Certificate2 Certificate()
    {
        var now = DateTimeOffset.UtcNow;
        using var caKey = RSA.Create(2048);
        var caReq = new CertificateRequest("CN=GateProbe lab root", caKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        caReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        caReq.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        using var ca = caReq.CreateSelfSigned(now.AddDays(-1), now.AddDays(10));
        using (var store = new X509Store(StoreName.Root, StoreLocation.LocalMachine))   // a throwaway runner's store (Program checks)
        {
            store.Open(OpenFlags.ReadWrite);
            store.Add(X509CertificateLoader.LoadCertificate(ca.RawData));
        }
        using var key = RSA.Create(2048);
        var req = new CertificateRequest("CN=gate.test", key, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName("gate.test");
        san.AddDnsName("*.gate.test");
        req.CertificateExtensions.Add(san.Build());
        req.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        req.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature | X509KeyUsageFlags.KeyEncipherment, true));
        req.CertificateExtensions.Add(new X509EnhancedKeyUsageExtension([new Oid("1.3.6.1.5.5.7.3.1")], false));
        using var leaf = req.Create(ca, now.AddHours(-12), now.AddDays(9), RandomNumberGenerator.GetBytes(12));
        using var with = leaf.CopyWithPrivateKey(key);
        return X509CertificateLoader.LoadPkcs12(with.Export(X509ContentType.Pfx), null, X509KeyStorageFlags.Exportable);   // SChannel wants a stored key
    }

    private async Task ServeAsync(Socket s)
    {
        try
        {
            using var tls = new SslStream(new NetworkStream(s, true));
            using var time = new CancellationTokenSource(TimeSpan.FromSeconds(20));
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = _cert }, time.Token);
            var buf = new byte[32 * 1024];
            int have = 0, end = -1;
            while (end < 0 && have < buf.Length)
            {
                int n = await tls.ReadAsync(buf.AsMemory(have), time.Token);
                if (n == 0) return;
                have += n;
                end = buf.AsSpan(0, have).IndexOf("\r\n\r\n"u8);
            }
            if (end < 0) return;
            var head = Encoding.Latin1.GetString(buf, 0, end);
            var parts = head.Split("\r\n")[0].Split(' ');
            if (parts.Length != 3) return;
            var (method, path) = (parts[0], parts[1]);
            Log.Enqueue(method + " " + path);
            if (method is not ("GET" or "HEAD" or "OPTIONS")) Interlocked.Increment(ref _nonGet);
            if (head.Contains("\r\nUpgrade: websocket", StringComparison.OrdinalIgnoreCase)) Interlocked.Increment(ref _upgrades);
            var q = path.Contains('?')
                ? path[(path.IndexOf('?') + 1)..].Split('&').Select(x => x.Split('=', 2)).Where(x => x.Length == 2)
                    .GroupBy(x => x[0]).ToDictionary(g => g.Key, g => Uri.UnescapeDataString(g.First()[1]))
                : [];
            var (status, type, extra, body) = ("200 OK", "text/html; charset=utf-8", "", "");
            if (path.StartsWith("/t/", StringComparison.Ordinal)) (extra, body) = Page(path[3..].Split('?')[0]);
            else if (path.StartsWith("/html", StringComparison.Ordinal)) body = q.GetValueOrDefault("b", "");
            else if (path.StartsWith("/js", StringComparison.Ordinal)) (type, extra, body) = ("text/javascript", "Service-Worker-Allowed: /\r\n", q.GetValueOrDefault("c", ""));
            else if (path.StartsWith("/r?", StringComparison.Ordinal)) (status, extra) = (q.GetValueOrDefault("s", "302") + " Go", "Location: " + q["u"] + "\r\n");
            else if (path.StartsWith("/file", StringComparison.Ordinal)) (type, extra, body) = ("application/octet-stream", "Content-Disposition: attachment; filename=gateprobe.bin\r\n", "file");
            else (type, body) = ("text/plain", "ok");
            var bytes = Encoding.UTF8.GetBytes(body);
            await tls.WriteAsync(Encoding.Latin1.GetBytes($"HTTP/1.1 {status}\r\nContent-Type: {type}\r\nContent-Length: {bytes.Length}\r\nCache-Control: no-store\r\n"
                + "Access-Control-Allow-Origin: *\r\nAccess-Control-Allow-Headers: *, content-type\r\nAccess-Control-Allow-Methods: GET, POST, PUT, DELETE, PATCH\r\n"
                + $"Access-Control-Allow-Private-Network: true\r\n{extra}Connection: close\r\n\r\n"), time.Token);
            if (method != "HEAD") await tls.WriteAsync(bytes, time.Token);
            await tls.ShutdownAsync();
            await Task.Delay(100);
        }
        catch (Exception) { /* a client that left */ }
    }
}
#endif
