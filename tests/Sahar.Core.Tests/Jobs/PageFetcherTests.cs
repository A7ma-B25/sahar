using System.Net;
using System.Text;
using Sahar.Core.Jobs;

namespace Sahar.Core.Tests.Jobs;

public class PageFetcherTests
{
    private sealed class FakeHandler(Func<Uri, HttpResponseMessage> reply) : HttpMessageHandler
    {
        public List<Uri> Seen { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Seen.Add(r.RequestUri!);
            return Task.FromResult(reply(r.RequestUri!));
        }
    }

    private static readonly IPAddress Pub = IPAddress.Parse("93.184.216.34");
    private static Task<IPAddress[]> PublicDns(string h, CancellationToken ct) => Task.FromResult(new[] { Pub });

    private static HttpResponseMessage Page(string body, string type = "text/html") =>
        new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, type) };

    private static HttpResponseMessage Redirect(string to) =>
        new(HttpStatusCode.Found) { Headers = { Location = new Uri(to, UriKind.RelativeOrAbsolute) } };

    [Fact]
    public async Task Html_ReturnsText()
    {
        var f = new PageFetcher(new FakeHandler(_ => Page("<p>hello <b>wor</b>ld</p>")), PublicDns);
        Assert.Equal("hello world", await f.TextAsync("https://a.test/x", default));
    }

    [Fact]
    public async Task Redirect_ToPrivate_Refused()
    {
        var h = new FakeHandler(u => u.Host == "a.test" ? Redirect("https://internal.test/secret") : Page("leak"));
        var f = new PageFetcher(h, (host, _) => Task.FromResult(host == "internal.test" ? new[] { IPAddress.Parse("10.0.0.5") } : new[] { Pub }));
        Assert.Null(await f.TextAsync("https://a.test/x", default));
        Assert.Single(h.Seen); // the private hop was never requested
    }

    [Fact]
    public async Task Redirect_ToHttp_Or_IpLiteral_Refused()
    {
        var h = new FakeHandler(_ => Redirect("http://a.test/y"));
        Assert.Null(await new PageFetcher(h, PublicDns).TextAsync("https://a.test/x", default));
        var h2 = new FakeHandler(_ => Redirect("https://169.254.169.254/latest"));
        Assert.Null(await new PageFetcher(h2, PublicDns).TextAsync("https://a.test/x", default));
        Assert.Single(h2.Seen);
    }

    [Fact]
    public async Task Redirect_Relative_Followed()
    {
        var h = new FakeHandler(u => u.AbsolutePath == "/x" ? Redirect("/y") : Page("landed"));
        Assert.Equal("landed", await new PageFetcher(h, PublicDns).TextAsync("https://a.test/x", default));
        Assert.Equal("/y", h.Seen[1].AbsolutePath);
    }

    [Fact]
    public async Task ThreeRedirects_Ok_FourRedirects_Refused()
    {
        var n = 0;
        var ok = new FakeHandler(_ => n++ < 3 ? Redirect("https://a.test/n") : Page("end"));
        Assert.Equal("end", await new PageFetcher(ok, PublicDns).TextAsync("https://a.test/0", default));
        var loop = new FakeHandler(_ => Redirect("https://a.test/n"));
        Assert.Null(await new PageFetcher(loop, PublicDns).TextAsync("https://a.test/0", default));
        Assert.Equal(4, loop.Seen.Count);
    }

    [Fact]
    public async Task FourRedirects_Refused()
    {
        var n = 0;
        var h = new FakeHandler(_ => n++ < 4 ? Redirect("https://a.test/n") : Page("end"));
        Assert.Null(await new PageFetcher(h, PublicDns).TextAsync("https://a.test/0", default));
    }

    [Fact]
    public async Task Http_Start_Refused()
    {
        var h = new FakeHandler(_ => Page("x"));
        Assert.Null(await new PageFetcher(h, PublicDns).TextAsync("http://a.test/", default));
        Assert.Null(await new PageFetcher(h, PublicDns).TextAsync("/relative", default));
        Assert.Empty(h.Seen);
    }

    [Fact]
    public async Task OnePrivateAddress_AmongPublic_Refused()
    {
        var h = new FakeHandler(_ => Page("x"));
        var f = new PageFetcher(h, (_, _) => Task.FromResult(new[] { Pub, IPAddress.Parse("::1") }));
        Assert.Null(await f.TextAsync("https://a.test/", default));
        Assert.Empty(h.Seen);
    }

    [Fact]
    public async Task TooBig_Null()
    {
        var big = new string('a', PageFetcher.MaxBytes + 10);
        var f = new PageFetcher(new FakeHandler(_ => Page(big)), PublicDns);
        Assert.Null(await f.TextAsync("https://a.test/", default));
        // also when the length is not announced
        var chunked = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StreamContent(new MemoryStream(new byte[PageFetcher.MaxBytes + 10])) { Headers = { { "Content-Type", "text/plain" } } },
        });
        Assert.Null(await new PageFetcher(chunked, PublicDns).TextAsync("https://a.test/", default));
    }

    [Fact]
    public async Task WrongType_Or_Error_Null()
    {
        Assert.Null(await new PageFetcher(new FakeHandler(_ => Page("%PDF", "application/pdf")), PublicDns).TextAsync("https://a.test/", default));
        Assert.Null(await new PageFetcher(new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.NotFound)), PublicDns).TextAsync("https://a.test/", default));
        Assert.Equal("plain words", await new PageFetcher(new FakeHandler(_ => Page("plain words", "text/plain")), PublicDns).TextAsync("https://a.test/", default));
    }

    [Fact]
    public async Task EmptyBody_IsUnreachable()
    {
        Assert.Null(await new PageFetcher(new FakeHandler(_ => Page("<html><script>var a=1;</script>  \n <style>p{}</style></html>")), PublicDns).TextAsync("https://a.test/", default));
        Assert.Null(await new PageFetcher(new FakeHandler(_ => Page("")), PublicDns).TextAsync("https://a.test/", default));
    }

    [Fact]
    public async Task Arabic_Charset_Decoded()
    {
        var f = new PageFetcher(new FakeHandler(_ => Page("<p>مرحبا بالعالم</p>")), PublicDns);
        Assert.Equal("مرحبا بالعالم", await f.TextAsync("https://a.test/", default));
    }

    [Fact]
    public async Task Handler_FailureIsNull_CallerCancelThrows()
    {
        var boom = new FakeHandler(_ => throw new HttpRequestException("x"));
        Assert.Null(await new PageFetcher(boom, PublicDns).TextAsync("https://a.test/", default));
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            new PageFetcher(new FakeHandler(_ => Page("x")), PublicDns).TextAsync("https://a.test/", cts.Token));
    }

    [Fact]
    public async Task Rebinding_BetweenCheckAndConnect_Refused()
    {
        // The pre-flight check sees a public address; the connect-time lookup (second call) says loopback.
        var calls = 0;
        Task<IPAddress[]> Rebinding(string h, CancellationToken ct) =>
            Task.FromResult(new[] { calls++ == 0 ? Pub : IPAddress.Loopback });
        using var handler = PageFetcher.CreateHandler(Rebinding);
        var f = new PageFetcher(handler, Rebinding);
        Assert.Null(await f.TextAsync("https://rebind.test/", default));
        Assert.Equal(2, calls); // check, then the callback's own vetting — it refused before any socket was opened
    }

    private sealed class ThrowingContent(Exception e) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) => Task.FromException(e);
        protected override Task<Stream> CreateContentReadStreamAsync() => Task.FromException<Stream>(e);
        protected override bool TryComputeLength(out long length) { length = -1; return false; }
    }

    [Fact]
    public async Task ResolverThrowsArgumentOutOfRange_IsNull()
    {
        var f = new PageFetcher(new FakeHandler(_ => Page("x")), (_, _) => throw new ArgumentOutOfRangeException("hostNameOrAddress"));
        Assert.Null(await f.TextAsync("https://a.test/", default));
    }

    [Fact]
    public async Task BodyStreamThrowsInvalidData_IsNull()
    {
        var h = new FakeHandler(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new ThrowingContent(new InvalidDataException("bad gzip")) { Headers = { { "Content-Type", "text/html" } } },
        });
        Assert.Null(await new PageFetcher(h, PublicDns).TextAsync("https://a.test/", default));
    }

    [Fact]
    public async Task MalformedRelativeLocation_IsNull()
    {
        var h = new FakeHandler(_ => Redirect("//"));
        Assert.Null(await new PageFetcher(h, PublicDns).TextAsync("https://a.test/x", default));
    }
}
