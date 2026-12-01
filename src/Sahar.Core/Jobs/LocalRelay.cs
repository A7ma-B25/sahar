using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Jobs;

/// <summary>
/// 0.27 the loopback relay to her big local brain (spec §7.1). Her llama-server runs on a random port with a random key
/// each time, so Hermes (profile sahar-research-local) cannot find it by itself; this listener sits on a fixed
/// 127.0.0.1:8650 behind a fixed key and forwards only <c>POST /v1/chat/completions</c> (streamed through as it arrives)
/// and <c>GET /v1/models</c> to the current server. The client's relay key is never forwarded: upstream gets the llama-server key.
/// Any other path 404, a wrong or missing key 401 (compared in constant time), no running server 503.
/// <paramref name="counted"/> fires once per forwarded chat request (a usage count; it never receives text).
/// Never logs, and no response echoes a key, a body or a URL.
/// </summary>
public sealed class LocalRelay(int port, Func<string> relayKey, Func<(Uri Endpoint, string Key)?> target, Action counted)
{
    public const int ProductionPort = 8650;
    public const string BoxName = "relay";
    private const string ChatPath = "/v1/chat/completions";
    private const string ModelsPath = "/v1/models";

    private readonly object _gate = new();
    private HttpListener? _listener;
    private HttpClient? _client;
    private CancellationTokenSource? _cts;

    /// <summary>The only prefix the listener binds: loopback, never a wildcard.</summary>
    public string Prefix => $"http://127.0.0.1:{port}/";

    /// <summary>The relay key: 32 random bytes as base64url (no padding), generated once and kept in the <c>relay</c> box.</summary>
    public static string KeyFrom(ISecretBox box)
    {
        if (box.TryRead(BoxName, out var data) && data is { Length: > 0 }) return Encoding.UTF8.GetString(data);
        var key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        box.Write(BoxName, Encoding.UTF8.GetBytes(key));
        return key;
    }

    public void Start()
    {
        lock (_gate)
        {
            if (_listener is not null) return;
            var l = new HttpListener();
            l.Prefixes.Add(Prefix);
            l.Start();
            _listener = l;
            _client = new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }) { Timeout = Timeout.InfiniteTimeSpan };
            _cts = new CancellationTokenSource();
            var ct = _cts.Token;
            _ = Task.Run(() => Loop(l, _client, ct));
        }
    }

    public void Stop()
    {
        lock (_gate)
        {
            if (_listener is null) return;
            try { _cts?.Cancel(); } catch (ObjectDisposedException) { }
            try { _listener.Close(); } catch (ObjectDisposedException) { }
            _client?.Dispose();
            _cts?.Dispose();
            _listener = null; _client = null; _cts = null;
        }
    }

    private async Task Loop(HttpListener l, HttpClient client, CancellationToken ct)
    {
        while (!ct.IsCancellationRequested && l.IsListening)
        {
            HttpListenerContext c;
            try { c = await l.GetContextAsync().ConfigureAwait(false); }
            catch (Exception) { return; }   // listener closed
            _ = Task.Run(() => Handle(c, client, ct));
        }
    }

    private async Task Handle(HttpListenerContext c, HttpClient client, CancellationToken ct)
    {
        try
        {
            var path = c.Request.Url?.AbsolutePath ?? "";
            var method = c.Request.HttpMethod;
            var isChat = method == "POST" && path == ChatPath;
            if (!isChat && !(method == "GET" && path == ModelsPath)) { Reply(c, 404); return; }
            if (!KeyMatches(c.Request.Headers["Authorization"])) { Reply(c, 401); return; }
            var t = target();
            if (t is null) { Reply(c, 503); return; }
            if (isChat) counted();
            await Forward(c, client, t.Value, path, isChat, ct).ConfigureAwait(false);
        }
        catch (Exception)
        {
            try { Reply(c, 502); } catch (Exception) { }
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

    private static async Task Forward(HttpListenerContext c, HttpClient client, (Uri Endpoint, string Key) t, string path, bool post, CancellationToken ct)
    {
        using var up = new HttpRequestMessage(post ? HttpMethod.Post : HttpMethod.Get, new Uri(t.Endpoint, path));
        up.Headers.Authorization = new AuthenticationHeaderValue("Bearer", t.Key);
        if (post)
        {
            up.Content = new StreamContent(c.Request.InputStream);
            if (!string.IsNullOrEmpty(c.Request.ContentType) && MediaTypeHeaderValue.TryParse(c.Request.ContentType, out var ctype))
                up.Content.Headers.ContentType = ctype;
        }
        using var resp = await client.SendAsync(up, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        c.Response.StatusCode = (int)resp.StatusCode;
        if (resp.Content.Headers.ContentType is { } rt) c.Response.ContentType = rt.ToString();
        c.Response.SendChunked = true;
        await using var src = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        var buf = new byte[8192];
        int n;
        while ((n = await src.ReadAsync(buf, ct).ConfigureAwait(false)) > 0)
        {
            await c.Response.OutputStream.WriteAsync(buf.AsMemory(0, n), ct).ConfigureAwait(false);
            await c.Response.OutputStream.FlushAsync(ct).ConfigureAwait(false);
        }
        c.Response.Close();
    }

    private static void Reply(HttpListenerContext c, int status)
    {
        c.Response.StatusCode = status;
        c.Response.ContentType = "application/json";
        var body = Encoding.UTF8.GetBytes(status switch
        {
            401 => "{\"error\":\"unauthorized\"}",
            404 => "{\"error\":\"not found\"}",
            503 => "{\"error\":\"local brain not running\"}",
            _ => "{\"error\":\"relay error\"}",
        });
        c.Response.ContentLength64 = body.Length;
        c.Response.OutputStream.Write(body);
        c.Response.Close();
    }
}
