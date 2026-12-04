using System.Net;
using System.Text;
using Sahar.Core.Jobs;

namespace Sahar.Core.Tests.Jobs;

/// <summary>0.32 Task A1: Wikipedia search (spec §8.2). A fake handler that keeps the requests; nothing here uses the net.</summary>
public class WebSearchTests
{
    private const string Two = """{"pages":[{"key":"Moon","title":"Moon","excerpt":"a"},{"key":"Sun","title":"Sun","excerpt":null}]}""";
    private const string None = """{"pages":[]}""";

    private sealed class FakeHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> reply) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) => reply(r, ct);
    }

    private readonly List<HttpRequestMessage> _sent = [];
    private readonly List<TimeSpan> _delays = [];
    private readonly List<string> _log = [];
    private string _take = "ok";
    private int _taken, _open, _mostOpen;
    private bool _fault;
    private Func<HttpResponseMessage> _reply = () => Json(200, Two);
    private WebSearch? _search;

    private static HttpResponseMessage Json(int status, string body) =>
        new((HttpStatusCode)status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    private Task<SearchReply> Search(string q, CancellationToken ct = default) =>
        (_search ??= new WebSearch(new FakeHandler(async (r, c) =>
        {
            _sent.Add(r);
            _mostOpen = Math.Max(_mostOpen, ++_open);
            await Task.Yield();
            c.ThrowIfCancellationRequested();
            _open--;
            return _fault ? throw new HttpRequestException("no such host") : _reply();
        }), () => { _taken++; return _take; }, (d, _) => { _delays.Add(d); return Task.CompletedTask; }, _log.Add)).WikipediaAsync(q, ct);

    private Task<SearchReply> Ask(int status, string body)
    {
        _reply = () => Json(status, body);
        return Search("x");
    }

    [Theory]
    [InlineData("قلعة حلب", "ar.wikipedia.org")]
    [InlineData("solar cell", "en.wikipedia.org")]
    [InlineData("GPS شرح", "ar.wikipedia.org")]
    [InlineData("1956؟", "en.wikipedia.org")]   // Arabic digits and marks are not letters
    public void Language_ByLetters(string q, string host) => Assert.Equal(host, WebSearch.Address(q).Host);

    [Fact]
    public void Address_IsTheRestSearch() =>
        Assert.Equal("https://en.wikipedia.org/w/rest.php/v1/search/page?q=solar%20cell&limit=8", WebSearch.Address("solar cell").AbsoluteUri);

    [Theory] [InlineData("a&limit=99")] [InlineData("a#b")] [InlineData("a?b=c")]
    public void Query_IsEscaped(string q)
    {
        var u = WebSearch.Address(q);
        Assert.Equal("?q=" + Uri.EscapeDataString(q) + "&limit=8", u.Query);
        Assert.Equal("", u.Fragment);
    }

    [Fact]
    public void Parse_MakesOurLinks()
    {
        var h = WebSearch.Parse("""{"pages":[{"key":"A/B?c","title":"A/B?c","excerpt":"x <span class=\"searchmatch\">y</span> &amp; z"}]}""", "en")!;
        Assert.Equal("https://en.wikipedia.org/wiki/A%2FB%3Fc", h[0].Url);
        Assert.Equal("A/B?c", h[0].Title);
        Assert.Equal("x y & z", h[0].Excerpt);
    }

    /// <summary>A key is a name on that wiki, never an address.</summary>
    [Theory] [InlineData("//evil.example/x")] [InlineData("https://evil.example/")] [InlineData("../../evil")] [InlineData("@evil.example")]
    public void Parse_AKeyCannotLeaveTheSite(string key)
    {
        var h = Assert.Single(WebSearch.Parse($$"""{"pages":[{"key":"{{key}}","title":"t"}]}""", "ar")!);
        Assert.Equal("ar.wikipedia.org", new Uri(h.Url).Host);
        Assert.StartsWith("https://ar.wikipedia.org/wiki/", h.Url);
    }

    [Theory]
    [InlineData("")] [InlineData("{")] [InlineData("[]")] [InlineData("{}")] [InlineData("""{"pages":{}}""")] [InlineData("""{"pages":null}""")]
    [InlineData("""{"pages":[1]}""")] [InlineData("""{"pages":[{"title":"t"}]}""")] [InlineData("""{"pages":[{"key":5,"title":"t"}]}""")] [InlineData("""{"pages":[{"key":" ","title":"t"}]}""")]
    public void Parse_AnotherShape_IsNull(string json) => Assert.Null(WebSearch.Parse(json, "en"));

    [Fact] public void Parse_NoPages_IsEmpty_NotNull() => Assert.Empty(WebSearch.Parse(None, "en")!);

    [Fact]
    public void Parse_AtMostEight()
    {
        var pages = string.Join(",", Enumerable.Range(0, 20).Select(i => $$"""{"key":"k{{i}}","title":"t"}"""));
        Assert.Equal(WebSearch.Limit, WebSearch.Parse($$"""{"pages":[{{pages}}]}""", "en")!.Count);
    }

    [Theory]
    [InlineData(200, Two, "ok")] [InlineData(200, None, "none")] [InlineData(200, "<html>", "blocked")]
    [InlineData(202, Two, "blocked")] [InlineData(301, "", "blocked")] [InlineData(403, "", "blocked")] [InlineData(429, "", "blocked")] [InlineData(500, "", "blocked")]
    public async Task EveryOutcome_HasItsOwnCode(int status, string body, string code)
    {
        var r = await Ask(status, body);
        Assert.Equal(code, r.Code);
        Assert.Equal(code == "ok" ? 2 : 0, r.Hits.Count);
        Assert.Single(_sent);   // an answer of any kind is final
        Assert.Equal(1, _taken);
    }

    [Fact]
    public async Task TooBig_Blocked()
    {
        Assert.Equal("blocked", (await Ask(200, """{"pages":[],"x":" """ + new string('a', WebSearch.MaxBytes) + "\"}")).Code);
        _reply = () => new(HttpStatusCode.OK) { Content = new StreamContent(new Endless()) };   // no length told
        Assert.Equal("blocked", (await Search("y")).Code);
    }

    [Fact]
    public async Task NoNet_Offline_AfterOneRetry()
    {
        _fault = true;
        Assert.Equal("offline", (await Search("x")).Code);
        Assert.Equal(2, _sent.Count);
        Assert.Equal(1, _taken);
        Assert.Equal([WebSearch.Gap], _delays);   // the second request too waits its 2 seconds
    }

    [Fact]
    public async Task Retry_CanAnswer_AndTakesOnce()
    {
        _fault = true;
        _reply = () => Json(200, Two);
        var s = new WebSearch(new FakeHandler((_, _) =>
        {
            var f = _fault;
            _fault = false;
            return f ? throw new HttpRequestException() : Task.FromResult(Json(200, Two));
        }), () => { _taken++; return "ok"; }, (_, _) => Task.CompletedTask, _log.Add);
        Assert.Equal("ok", (await s.WikipediaAsync("x", default)).Code);
        Assert.Equal(1, _taken);
    }

    [Fact]
    public async Task ALineCutInTheBody_IsOffline_NotBlocked()
    {
        _reply = () => new(HttpStatusCode.OK) { Content = new StreamContent(new Cut()) };
        Assert.Equal("offline", (await Search("x")).Code);
        Assert.Equal(2, _sent.Count);
    }

    [Fact]
    public async Task ABrokenPackedBody_IsBlocked()
    {
        _reply = () => new(HttpStatusCode.OK) { Content = new StreamContent(new Cut(new InvalidDataException())) };
        Assert.Equal("blocked", (await Search("x")).Code);
        Assert.Single(_sent);
    }

    [Theory] [InlineData("limit")] [InlineData("busy")]
    public async Task Refused_SendsNothing(string t)
    {
        _take = t;
        Assert.Equal(t, (await Search("x")).Code);
        Assert.Empty(_sent);
    }

    [Fact]
    public async Task TwoSearches_TwoSecondsApart()
    {
        await Search("a");
        await Search("b");
        Assert.Equal([WebSearch.Gap], _delays);
    }

    [Fact]
    public async Task OneAtATime()
    {
        await Task.WhenAll(Search("a"), Search("b"), Search("c"));
        Assert.Equal(1, _mostOpen);
        Assert.Equal(3, _sent.Count);
        Assert.Equal([WebSearch.Gap, WebSearch.Gap], _delays);
    }

    /// <summary>His own stop is not «no net»; the next search still works, and nothing was counted.</summary>
    [Fact]
    public async Task Cancelled_Throws_AndTheNextWorks()
    {
        using var stop = new CancellationTokenSource();
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => Search("a", stop.Token));
        Assert.Equal(0, _taken);
        Assert.Equal("ok", (await Search("b")).Code);
    }

    [Fact]
    public async Task HonestName_NoCookie()
    {
        await Search("x");
        Assert.Equal(WebSearch.UserAgent, _sent[0].Headers.UserAgent.ToString());
        Assert.False(_sent[0].Headers.Contains("Cookie"));
        Assert.Equal(HttpMethod.Get, _sent[0].Method);
        Assert.Null(_sent[0].Content);
    }

    [Fact]
    public async Task Log_HoldsNoQuery()
    {
        await Search("سنجاب");
        _fault = true;
        await Search("سنجاب");
        Assert.Equal(2, _log.Count);
        Assert.DoesNotContain(_log, l => l.Contains("سنجاب") || l.Contains("http") || l.Contains("Moon"));
        Assert.StartsWith("search: ok hits=2 ms=", _log[0]);
    }

    private sealed class Endless : Stream
    {
        public override int Read(byte[] b, int o, int c) { Array.Fill(b, (byte)' ', o, c); return c; }
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
        public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
    }

    private sealed class Cut(Exception? what = null) : Stream
    {
        public override int Read(byte[] b, int o, int c) => throw what ?? new IOException("cut");
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => 0; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long o, SeekOrigin s) => throw new NotSupportedException();
        public override void SetLength(long v) => throw new NotSupportedException();
        public override void Write(byte[] b, int o, int c) => throw new NotSupportedException();
    }
}
