using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Jobs;

/// <summary>0.27 Task 16 (spec §7.1): the loopback relay that lets Hermes (profile sahar-research-local) reach her big brain.</summary>
public sealed class LocalRelayTests : IDisposable
{
    private const string RelayKey = "relay-key-for-tests";
    private const string UpstreamKey = "upstream-key-for-tests";
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-relay-").FullName;
    private readonly List<IDisposable> _toDispose = [];
    private readonly HttpClient _http = new();

    public void Dispose()
    {
        foreach (var d in _toDispose) d.Dispose();
        _http.Dispose();
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        var p = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return p;
    }

    private sealed class Upstream : IDisposable
    {
        private readonly HttpListener _l = new();
        public Uri Endpoint { get; }
        public string? LastAuth, LastBody, LastPath, LastMethod;

        public Upstream()
        {
            var port = FreePort();
            Endpoint = new Uri($"http://127.0.0.1:{port}/");
            _l.Prefixes.Add(Endpoint.ToString());
            _l.Start();
            _ = Task.Run(async () =>
            {
                while (_l.IsListening)
                {
                    HttpListenerContext c;
                    try { c = await _l.GetContextAsync(); } catch { return; }
                    LastAuth = c.Request.Headers["Authorization"];
                    LastPath = c.Request.Url!.AbsolutePath;
                    LastMethod = c.Request.HttpMethod;
                    using (var r = new StreamReader(c.Request.InputStream)) LastBody = await r.ReadToEndAsync();
                    c.Response.StatusCode = 201;
                    c.Response.ContentType = "text/event-stream";
                    var b1 = Encoding.UTF8.GetBytes("data: one\n\n");
                    await c.Response.OutputStream.WriteAsync(b1);
                    await c.Response.OutputStream.FlushAsync();
                    var b2 = Encoding.UTF8.GetBytes("data: two\n\n");
                    await c.Response.OutputStream.WriteAsync(b2);
                    c.Response.Close();
                }
            });
        }

        public void Dispose() { try { _l.Close(); } catch { } }
    }

    private (LocalRelay Relay, int Port, int[] Count) Relay(Func<(Uri, string)?> target)
    {
        var port = FreePort();
        var count = new[] { 0 };
        var relay = new LocalRelay(port, () => RelayKey, target, () => count[0]++);
        relay.Start();
        _toDispose.Add(new StopOnDispose(relay));
        return (relay, port, count);
    }

    private sealed class StopOnDispose(LocalRelay r) : IDisposable { public void Dispose() => r.Stop(); }

    private HttpRequestMessage Req(HttpMethod m, int port, string path, string? key = RelayKey, string? body = null)
    {
        var req = new HttpRequestMessage(m, $"http://127.0.0.1:{port}{path}");
        if (key is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", key);
        if (body is not null) req.Content = new StringContent(body, Encoding.UTF8, "application/json");
        return req;
    }

    [Fact]
    public async Task OtherPath_404()
    {
        var (_, port, count) = Relay(() => null);
        var r = await _http.SendAsync(Req(HttpMethod.Get, port, "/v1/embeddings"));
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        r = await _http.SendAsync(Req(HttpMethod.Post, port, "/v1/models", body: "{}"));
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        Assert.Equal(0, count[0]);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("wrong")]
    [InlineData("relay-key-for-testz")]
    public async Task WrongKey_401(string? key)
    {
        using var up = new Upstream();
        var (_, port, count) = Relay(() => (up.Endpoint, UpstreamKey));
        var r = await _http.SendAsync(Req(HttpMethod.Post, port, "/v1/chat/completions", key, "{}"));
        Assert.Equal(HttpStatusCode.Unauthorized, r.StatusCode);
        var text = await r.Content.ReadAsStringAsync();
        Assert.DoesNotContain(RelayKey, text);
        Assert.Null(up.LastAuth);
        Assert.Equal(0, count[0]);
    }

    [Fact]
    public async Task NoTarget_503()
    {
        var (_, port, count) = Relay(() => null);
        var r = await _http.SendAsync(Req(HttpMethod.Post, port, "/v1/chat/completions", body: "{}"));
        Assert.Equal(HttpStatusCode.ServiceUnavailable, r.StatusCode);
        Assert.DoesNotContain(RelayKey, await r.Content.ReadAsStringAsync());
        Assert.Equal(0, count[0]);
    }

    [Fact]
    public async Task Forwards_Chat_And_Counts()
    {
        using var up = new Upstream();
        var (_, port, count) = Relay(() => (up.Endpoint, UpstreamKey));
        var r = await _http.SendAsync(Req(HttpMethod.Post, port, "/v1/chat/completions", body: "{\"stream\":true}"));
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        Assert.Equal("text/event-stream", r.Content.Headers.ContentType?.MediaType);
        Assert.Equal("data: one\n\ndata: two\n\n", await r.Content.ReadAsStringAsync());
        Assert.Equal("Bearer " + UpstreamKey, up.LastAuth);
        Assert.Equal("/v1/chat/completions", up.LastPath);
        Assert.Equal("{\"stream\":true}", up.LastBody);
        Assert.Equal(1, count[0]);
    }

    [Fact]
    public async Task Forwards_Models_WithoutCounting()
    {
        using var up = new Upstream();
        var (_, port, count) = Relay(() => (up.Endpoint, UpstreamKey));
        var r = await _http.SendAsync(Req(HttpMethod.Get, port, "/v1/models"));
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        Assert.Equal("GET", up.LastMethod);
        Assert.Equal("/v1/models", up.LastPath);
        Assert.Equal("Bearer " + UpstreamKey, up.LastAuth);
        Assert.Equal(0, count[0]);
    }

    [Fact]
    public void Binds_LoopbackOnly()
    {
        var relay = new LocalRelay(8650, () => RelayKey, () => null, () => { });
        Assert.Equal("http://127.0.0.1:8650/", relay.Prefix);
        Assert.Equal(8650, LocalRelay.ProductionPort);
    }

    [Fact]
    public void Key_GeneratedOnce_Base64Url_AndReused()
    {
        var box = new SecretBox(Path.Combine(_dir, DataEraser.JobsFolder), new TestKeyWrap());
        var a = LocalRelay.KeyFrom(box);
        var b = LocalRelay.KeyFrom(box);
        Assert.Equal(a, b);
        Assert.Equal(43, a.Length);   // 32 bytes, base64url, no padding
        Assert.Matches("^[A-Za-z0-9_-]{43}$", a);
        Assert.Equal(a, Encoding.UTF8.GetString(box.Read("relay")!));
    }
}
