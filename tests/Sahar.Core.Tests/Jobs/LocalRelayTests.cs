using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Text;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Reach;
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
        public SemaphoreSlim? GateBeforeSecond;   // when set, the second event waits for a release
        public bool AbortAfterFirst;              // the upstream dies mid-stream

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
                    if (AbortAfterFirst) { await Task.Delay(100); c.Response.Abort(); continue; }
                    if (GateBeforeSecond is not null) await GateBeforeSecond.WaitAsync(TimeSpan.FromSeconds(10));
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

    // 0.30 the outside door: his Telegram line, through Hermes, to her own turn.
    private int Door(Func<OutsideAsk, CancellationToken, Task<string>>? outside, int[]? count = null)
    {
        var port = FreePort();
        var relay = new LocalRelay(port, () => RelayKey, () => null, () => { if (count is not null) count[0]++; }) { Outside = outside };
        relay.Start();
        _toDispose.Add(new StopOnDispose(relay));
        return port;
    }

    private static string Line(string system, bool stream = false) =>
        $$"""{"model":"sahar","stream":{{(stream ? "true" : "false")}},"messages":[{"role":"system","content":"{{system}}"},{"role":"user","content":"مرحبا"}]}""";

    [Fact]
    public async Task OutsideDoor_AsksHer_WithHerServerDown_AndNeverCounts()
    {
        OutsideAsk? got = null;
        var count = new[] { 0 };
        var port = Door((a, _) => { got = a; return Task.FromResult("أهلين"); }, count);
        var resp = await _http.SendAsync(Req(HttpMethod.Post, port, "/sahar/v1/chat/completions", body: Line(OutsideDoor.Marker)));
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        Assert.Equal("application/json", resp.Content.Headers.ContentType!.MediaType);
        using var doc = System.Text.Json.JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        Assert.Equal("أهلين", doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString());
        Assert.Equal("مرحبا", got!.Text);
        Assert.Equal(0, count[0]);
    }

    [Fact]
    public async Task OutsideDoor_Streams_WhenAsked()
    {
        var port = Door((_, _) => Task.FromResult("hi"));
        var resp = await _http.SendAsync(Req(HttpMethod.Post, port, "/sahar/v1/chat/completions", body: Line(OutsideDoor.Marker, stream: true)));
        Assert.Equal("text/event-stream", resp.Content.Headers.ContentType!.MediaType);
        var text = await resp.Content.ReadAsStringAsync();
        Assert.Contains("\"hi\"", text);
        Assert.EndsWith("data: [DONE]\n\n", text);
    }

    [Fact]
    public async Task OutsideDoor_SideRequestOfHermes_IsAnsweredEmpty_AndNeverHers()
    {
        int asked = 0;
        var port = Door((_, _) => { asked++; return Task.FromResult("x"); });
        var resp = await _http.SendAsync(Req(HttpMethod.Post, port, "/sahar/v1/chat/completions", body: Line("write a title")));
        Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
        using var doc = System.Text.Json.JsonDocument.Parse(await resp.Content.ReadAsStringAsync());
        Assert.Equal("", doc.RootElement.GetProperty("choices")[0].GetProperty("message").GetProperty("content").GetString());
        Assert.Equal(0, asked);
        resp = await _http.SendAsync(Req(HttpMethod.Post, port, "/sahar/v1/chat/completions", body: Line("write a title", stream: true)));
        Assert.Equal("text/event-stream", resp.Content.Headers.ContentType!.MediaType);
    }

    [Fact]
    public async Task OutsideDoor_WrongKey_401_AndModels_200()
    {
        int asked = 0;
        var port = Door((_, _) => { asked++; return Task.FromResult("x"); });
        Assert.Equal(HttpStatusCode.Unauthorized, (await _http.SendAsync(Req(HttpMethod.Post, port, "/sahar/v1/chat/completions", "bad", Line(OutsideDoor.Marker)))).StatusCode);
        Assert.Equal(0, asked);
        var models = await _http.SendAsync(Req(HttpMethod.Get, port, "/sahar/v1/models"));
        Assert.Equal(HttpStatusCode.OK, models.StatusCode);
        Assert.Contains("\"sahar\"", await models.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task OutsideDoor_NotThere_404()
    {
        var port = Door(null);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.SendAsync(Req(HttpMethod.Post, port, "/sahar/v1/chat/completions", body: Line(OutsideDoor.Marker)))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await _http.SendAsync(Req(HttpMethod.Get, port, "/sahar/v1/models"))).StatusCode);
    }

    [Fact]
    public async Task OutsideDoor_HermesHangsUp_HerTurnIsToldToStop()
    {
        var stopped = new TaskCompletionSource();
        var port = Door(async (_, ct) =>
        {
            try { await Task.Delay(Timeout.Infinite, ct); } catch (OperationCanceledException) { stopped.SetResult(); throw; }
            return "";
        });
        using var cts = new CancellationTokenSource(300);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _http.SendAsync(Req(HttpMethod.Post, port, "/sahar/v1/chat/completions", body: Line(OutsideDoor.Marker)), cts.Token));
        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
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
        var port = FreePort();
        var relay = new LocalRelay(port, () => RelayKey, () => null, () => { });
        relay.Start();
        _toDispose.Add(new StopOnDispose(relay));
        Assert.Equal(new IPEndPoint(IPAddress.Loopback, port), relay.LocalEndpoint);
        Assert.Equal(8650, LocalRelay.ProductionPort);
    }

    private static async Task<string> Raw(int port, string request, int bodyBytes = 0)
    {
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(IPAddress.Loopback, port);
        var s = tcp.GetStream();
        await s.WriteAsync(Encoding.ASCII.GetBytes(request));
        if (bodyBytes > 0) await s.WriteAsync(new byte[bodyBytes]);
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var sb = new StringBuilder();
        var buf = new byte[1024];
        try
        {
            int n;
            while ((n = await s.ReadAsync(buf, cts.Token)) > 0) sb.Append(Encoding.ASCII.GetString(buf, 0, n));
        }
        catch (IOException) { }
        return sb.ToString();
    }

    [Fact]
    public async Task OversizeHeaders_431()
    {
        var (_, port, _) = Relay(() => null);
        var r = await Raw(port, $"POST /v1/chat/completions HTTP/1.1\r\nX-Pad: {new string('a', 20000)}\r\n\r\n");
        Assert.StartsWith("HTTP/1.1 431", r);
    }

    [Fact]
    public async Task OversizeBody_413()
    {
        var (_, port, count) = Relay(() => null);
        var r = await Raw(port, $"POST /v1/chat/completions HTTP/1.1\r\nAuthorization: Bearer {RelayKey}\r\nContent-Length: {9 * 1024 * 1024}\r\n\r\n");
        Assert.StartsWith("HTTP/1.1 413", r);
        Assert.Equal(0, count[0]);
    }

    [Fact]
    public async Task TransferEncoding_Refused()
    {
        var (_, port, count) = Relay(() => null);
        var r = await Raw(port, $"POST /v1/chat/completions HTTP/1.1\r\nAuthorization: Bearer {RelayKey}\r\ntransfer-encoding: chunked\r\n\r\n0\r\n\r\n");
        Assert.StartsWith("HTTP/1.1 411", r);
        Assert.Equal(0, count[0]);
    }

    [Fact]
    public async Task Streams_FirstEvent_BeforeSecond()
    {
        using var up = new Upstream { GateBeforeSecond = new SemaphoreSlim(0) };
        var (_, port, _) = Relay(() => (up.Endpoint, UpstreamKey));
        var resp = await _http.SendAsync(Req(HttpMethod.Post, port, "/v1/chat/completions", body: "{}"), HttpCompletionOption.ResponseHeadersRead);
        using var stream = await resp.Content.ReadAsStreamAsync();
        var buf = new byte[64];
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var n = await stream.ReadAsync(buf, cts.Token);   // arrives while the upstream still holds the second event
        Assert.Contains("data: one", Encoding.UTF8.GetString(buf, 0, n));
        up.GateBeforeSecond.Release();
        var rest = await new StreamReader(stream).ReadToEndAsync(cts.Token);
        Assert.Contains("data: two", rest);
    }

    [Fact]
    public async Task UpstreamDies_MidStream_ClientConnectionEnds()
    {
        using var up = new Upstream { AbortAfterFirst = true };
        var (_, port, _) = Relay(() => (up.Endpoint, UpstreamKey));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var r = await Raw(port, $"POST /v1/chat/completions HTTP/1.1\r\nAuthorization: Bearer {RelayKey}\r\nContent-Length: 2\r\n\r\n{{}}");
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(4));   // Raw gives up after 5 s: the end came from the relay
        Assert.Contains("data: one", r);
        Assert.DoesNotContain("data: two", r);
    }

    [Fact]
    public async Task UpstreamDown_BeforeHeaders_502()
    {
        var dead = new Uri($"http://127.0.0.1:{FreePort()}/");
        var (_, port, _) = Relay(() => (dead, UpstreamKey));
        var r = await _http.SendAsync(Req(HttpMethod.Post, port, "/v1/chat/completions", body: "{}"));
        Assert.Equal(HttpStatusCode.BadGateway, r.StatusCode);
    }

    private sealed class LockedBox(ISecretBox inner) : ISecretBox
    {
        public int Writes;
        public byte[]? Read(string name) => inner.Read(name);
        public void Write(string name, ReadOnlySpan<byte> data) { Writes++; inner.Write(name, data); }
        public void Delete(string name) => inner.Delete(name);
        public bool TryRead(string name, out byte[]? data) { data = null; return false; }
    }

    [Fact]
    public void KeyFrom_LockedBox_DoesNotRegenerate()
    {
        var real = new SecretBox(Path.Combine(_dir, DataEraser.JobsFolder), new TestKeyWrap());
        var first = LocalRelay.KeyFrom(real)!;
        var locked = new LockedBox(real);
        Assert.Null(LocalRelay.KeyFrom(locked));
        Assert.Equal(0, locked.Writes);
        Assert.Equal(first, LocalRelay.KeyFrom(real));
    }

    [Fact]
    public void KeyFrom_TwoBoxesOnOneFolder_RacingToCreate_GetTheSameKey()
    {
        // the engine (copy button) and the Mind (relay start) are two processes with one folder: one key, whoever is first
        for (int round = 0; round < 40; round++)
        {
            var folder = Path.Combine(_dir, "race" + round);
            var a = new SecretBox(folder, new TestKeyWrap());
            var b = new SecretBox(folder, new TestKeyWrap());
            using var start = new Barrier(2);
            var ta = Task.Run(() => { start.SignalAndWait(); return LocalRelay.KeyFrom(a); });
            var tb = Task.Run(() => { start.SignalAndWait(); return LocalRelay.KeyFrom(b); });
            var (ka, kb) = (ta.Result, tb.Result);
            Assert.NotNull(ka);
            Assert.Equal(ka, kb);
            Assert.Equal(ka, LocalRelay.KeyFrom(new SecretBox(folder, new TestKeyWrap())));
        }
    }

    [Fact]
    public void Key_GeneratedOnce_Base64Url_AndReused()
    {
        var box = new SecretBox(Path.Combine(_dir, DataEraser.JobsFolder), new TestKeyWrap());
        var a = LocalRelay.KeyFrom(box)!;
        var b = LocalRelay.KeyFrom(box);
        Assert.Equal(a, b);
        Assert.Equal(43, a.Length);   // 32 bytes, base64url, no padding
        Assert.Matches("^[A-Za-z0-9_-]{43}$", a);
        Assert.Equal(a, Encoding.UTF8.GetString(box.Read("relay")!));
    }
}
