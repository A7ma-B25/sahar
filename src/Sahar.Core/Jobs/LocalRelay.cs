using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Reach;

namespace Sahar.Core.Jobs;

/// <summary>
/// 0.27 the loopback relay to her big local brain (spec §7.1). Her llama-server runs on a random port with a random key
/// each time, so Hermes (profile sahar-research-local) cannot find it by itself; this listener sits on a fixed
/// 127.0.0.1:8650 behind a fixed key and forwards only <c>POST /v1/chat/completions</c> (streamed through as it arrives)
/// and <c>GET /v1/models</c> to the current server. The client's relay key is never forwarded: upstream gets the llama-server key.
/// Any other path/method 404, a wrong or missing key 401 (compared in constant time), no running server 503, upstream down 502.
/// A winsock <see cref="TcpListener"/> on <see cref="IPAddress.Loopback"/> (http.sys would need a URL ACL) with a minimal
/// HTTP/1.1 handler: one request per connection, <c>Connection: close</c>, headers ≤ 16 KiB (431), only Content-Length bodies
/// (Transfer-Encoding 411) ≤ 8 MiB (413), 30 s to receive the request; the generation itself has no timeout. A failure after the
/// response started closes the client's socket at once. <paramref name="counted"/> fires once per forwarded chat request
/// (a usage count; it never receives text). Never logs, and no response echoes a key, a body or a URL.
/// </summary>
public sealed class LocalRelay(int port, Func<string> relayKey, Func<(Uri Endpoint, string Key)?> target, Action counted)
{
    public const int ProductionPort = 8650;
    public const string BoxName = "relay";
    private const string ChatPath = "/v1/chat/completions";
    private const string ModelsPath = "/v1/models";
    private const string OutsidePath = "/sahar/v1/chat/completions";
    private const string OutsideModelsPath = "/sahar/v1/models";
    private const int MaxHeaderBytes = 16 * 1024;
    private const int MaxBodyBytes = 8 * 1024 * 1024;
    private static readonly TimeSpan ReceiveTimeout = TimeSpan.FromSeconds(30);

    /// <summary>0.30 her outside door; null while it is not hers to answer (then its paths are not there at all).</summary>
    public Func<OutsideAsk, CancellationToken, Task<string>>? Outside { get; init; }

    private readonly object _gate = new();
    private TcpListener? _listener;
    private HttpClient? _client;
    private CancellationTokenSource? _cts;

    /// <summary>The bound endpoint (always loopback); null while stopped.</summary>
    public IPEndPoint? LocalEndpoint => _listener?.LocalEndpoint as IPEndPoint;

    /// <summary>The relay key: 32 random bytes as base64url (no padding), generated once and kept in the <c>relay</c> box.
    /// null when the box cannot be read this moment (busy, locked): a key that may exist is never overwritten; retry later.</summary>
    public static string? KeyFrom(ISecretBox box)
    {
        // one hold of the box's cross-process lock: the engine (copy button) and her Mind may ask at the same moment
        var bytes = box.GetOrCreate(BoxName, () =>
            Encoding.UTF8.GetBytes(Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_')));
        return bytes is null ? null : Encoding.UTF8.GetString(bytes);
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_listener is not null) return;
            var l = new TcpListener(IPAddress.Loopback, port);
            l.Start();
            _listener = l;
            _client = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };
            _cts = new CancellationTokenSource();
            var (client, ct) = (_client, _cts.Token);
            _ = Task.Run(() => Loop(l, client, ct));
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            if (_listener is null) return;
            try { _cts?.Cancel(); } catch (ObjectDisposedException) { }
            try { _listener.Stop(); } catch (Exception) { }
            _client?.Dispose();
            _cts?.Dispose();
            _listener = null; _client = null; _cts = null;
        }
    }

    private async Task Loop(TcpListener l, HttpClient client, CancellationToken ct)
    {
        // Only a stop ends the loop: an accept error (a reset, a handle limit) must not silently kill the relay.
        while (!ct.IsCancellationRequested)
        {
            TcpClient c;
            try { c = await l.AcceptTcpClientAsync(ct).ConfigureAwait(false); }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            catch (Exception)
            {
                try { await Task.Delay(100, ct).ConfigureAwait(false); } catch (OperationCanceledException) { return; }
                continue;
            }
            _ = Task.Run(() => Handle(c, client, ct));
        }
    }

    private async Task Handle(TcpClient tcp, HttpClient client, CancellationToken ct)
    {
        using var _ = tcp;
        var s = tcp.GetStream();
        var started = false;   // the response status line went out
        try
        {
            using var recv = CancellationTokenSource.CreateLinkedTokenSource(ct);
            recv.CancelAfter(ReceiveTimeout);
            var req = await ReadRequest(s, recv.Token).ConfigureAwait(false);
            if (req.Status != 0) { await Reply(s, req.Status).ConfigureAwait(false); return; }

            if (Outside is { } outside && (req.Method, req.Path) is ("POST", OutsidePath) or ("GET", OutsideModelsPath))
            {
                if (!KeyMatches(req.Authorization)) { await Reply(s, 401).ConfigureAwait(false); return; }
                if (req.Path == OutsideModelsPath) { await Ok(s, "application/json", OutsideDoor.Models()).ConfigureAwait(false); return; }
                // Hermes' own side request (a title, a summary) is no turn of hers: an empty answer, never an error it would retry.
                var ask = OutsideDoor.Parse(req.Body);
                var text = "";
                if (ask is not null)
                {
                    using var gone = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    var watching = Watch(s, gone);
                    text = await outside(ask, gone.Token).ConfigureAwait(false);
                    try { gone.Cancel(); } catch (ObjectDisposedException) { }
                }
                var (type, answer) = OutsideDoor.Reply(text, ask?.Stream ?? OutsideDoor.WantsStream(req.Body));
                await Ok(s, type, answer).ConfigureAwait(false);
                return;
            }
            var isChat = req.Method == "POST" && req.Path == ChatPath;
            if (!isChat && !(req.Method == "GET" && req.Path == ModelsPath)) { await Reply(s, 404).ConfigureAwait(false); return; }
            if (!KeyMatches(req.Authorization)) { await Reply(s, 401).ConfigureAwait(false); return; }
            var t = target();
            if (t is null) { await Reply(s, 503).ConfigureAwait(false); return; }
            if (isChat) counted();

            using var up = new HttpRequestMessage(isChat ? HttpMethod.Post : HttpMethod.Get, new Uri(t.Value.Endpoint, req.Path));
            up.Headers.Authorization = new AuthenticationHeaderValue("Bearer", t.Value.Key);
            if (isChat)
            {
                up.Content = new ByteArrayContent(req.Body);   // sends its exact Content-Length
                if (req.ContentType is not null && MediaTypeHeaderValue.TryParse(req.ContentType, out var ctype)) up.Content.Headers.ContentType = ctype;
            }
            HttpResponseMessage resp;
            try { resp = await client.SendAsync(up, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false); }
            catch (Exception) when (!ct.IsCancellationRequested) { await Reply(s, 502).ConfigureAwait(false); return; }
            using (resp)
            {
                var head = $"HTTP/1.1 {(int)resp.StatusCode} {resp.ReasonPhrase}\r\n"
                    + (resp.Content.Headers.ContentType is { } rt ? $"Content-Type: {rt}\r\n" : "")
                    + "Connection: close\r\n\r\n";
                await s.WriteAsync(Encoding.ASCII.GetBytes(head), ct).ConfigureAwait(false);
                started = true;
                await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
                var buf = new byte[8192];
                int n;
                while ((n = await src.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
                {
                    await s.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
                    await s.FlushAsync(ct).ConfigureAwait(false);
                }
            }
        }
        catch (Exception)
        {
            // Before the status line: a fixed 502 if we still can. After it: nothing to say — the socket closes now so the client sees the end.
            if (!started) { try { await Reply(s, 502).ConfigureAwait(false); } catch (Exception) { } }
        }
    }

    private bool KeyMatches(string? header)
    {
        const string scheme = "Bearer ";
        if (header is null || !header.StartsWith(scheme, StringComparison.OrdinalIgnoreCase)) return false;
        var given = Encoding.UTF8.GetBytes(header[scheme.Length..].Trim());
        var want = Encoding.UTF8.GetBytes(relayKey());
        return CryptographicOperations.FixedTimeEquals(given, want);
    }

    private sealed record Request(int Status, string Method, string Path, string? Authorization, string? ContentType, byte[] Body);

    /// <summary>Reads the request line, headers and (Content-Length) body. Status ≠ 0 = refuse with it.</summary>
    private static async Task<Request> ReadRequest(NetworkStream s, CancellationToken ct)
    {
        Request Refuse(int status) => new(status, "", "", null, null, []);
        var head = new byte[MaxHeaderBytes];
        var len = 0;
        int end;
        while ((end = IndexOfBlankLine(head, len)) < 0)
        {
            if (len == head.Length) return Refuse(431);
            var n = await s.ReadAsync(head.AsMemory(len), ct).ConfigureAwait(false);
            if (n == 0) return Refuse(400);
            len += n;
        }
        var lines = Encoding.Latin1.GetString(head, 0, end).Split("\r\n");
        var parts = lines[0].Split(' ');
        if (parts.Length != 3 || !parts[2].StartsWith("HTTP/1.", StringComparison.Ordinal)) return Refuse(400);
        string? auth = null, ctype = null, clen = null;
        var chunked = false;
        for (var i = 1; i < lines.Length; i++)
        {
            var colon = lines[i].IndexOf(':');
            if (colon <= 0) return Refuse(400);
            var name = lines[i][..colon].Trim();
            var value = lines[i][(colon + 1)..].Trim();
            if (name.Equals("Authorization", StringComparison.OrdinalIgnoreCase)) auth = value;
            else if (name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase)) ctype = value;
            else if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase)) clen = value;
            else if (name.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase)) chunked = true;
        }
        if (chunked) return Refuse(411);
        long length = 0;
        if (clen is not null && !long.TryParse(clen, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out length)) return Refuse(400);
        if (length > MaxBodyBytes) return Refuse(413);
        var body = new byte[length];
        var have = Math.Min(len - (end + 4), (int)length);
        Array.Copy(head, end + 4, body, 0, have);
        while (have < length)
        {
            var n = await s.ReadAsync(body.AsMemory(have), ct).ConfigureAwait(false);
            if (n == 0) return Refuse(400);
            have += n;
        }
        var target = parts[1];
        var q = target.IndexOf('?');
        return new Request(0, parts[0], q < 0 ? target : target[..q], auth, ctype, body);
    }

    private static int IndexOfBlankLine(byte[] b, int len)
    {
        for (var i = 0; i + 3 < len; i++)
            if (b[i] == '\r' && b[i + 1] == '\n' && b[i + 2] == '\r' && b[i + 3] == '\n') return i;
        return -1;
    }

    /// <summary>One request per connection: anything that ends the reading side means the client left.</summary>
    private static async Task Watch(NetworkStream s, CancellationTokenSource gone)
    {
        try { while (await s.ReadAsync(new byte[256], gone.Token).ConfigureAwait(false) > 0) { } }
        catch (Exception) { }
        try { gone.Cancel(); } catch (ObjectDisposedException) { }
    }

    private static async Task Ok(NetworkStream s, string type, byte[] body)
    {
        var head = Encoding.ASCII.GetBytes($"HTTP/1.1 200 OK\r\nContent-Type: {type}\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n");
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await s.WriteAsync(head, cts.Token).ConfigureAwait(false);
        await s.WriteAsync(body, cts.Token).ConfigureAwait(false);
    }

    private static async Task Reply(NetworkStream s, int status)
    {
        var (reason, body) = status switch
        {
            400 => ("Bad Request", "{\"error\":\"bad request\"}"),
            401 => ("Unauthorized", "{\"error\":\"unauthorized\"}"),
            404 => ("Not Found", "{\"error\":\"not found\"}"),
            411 => ("Length Required", "{\"error\":\"content-length required\"}"),
            413 => ("Payload Too Large", "{\"error\":\"too large\"}"),
            431 => ("Request Header Fields Too Large", "{\"error\":\"headers too large\"}"),
            503 => ("Service Unavailable", "{\"error\":\"local brain not running\"}"),
            _ => ("Bad Gateway", "{\"error\":\"relay error\"}"),
        };
        var bytes = Encoding.UTF8.GetBytes($"HTTP/1.1 {status} {reason}\r\nContent-Type: application/json\r\nContent-Length: {body.Length}\r\nConnection: close\r\n\r\n{body}");
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await s.WriteAsync(bytes, cts.Token).ConfigureAwait(false);
    }
}
