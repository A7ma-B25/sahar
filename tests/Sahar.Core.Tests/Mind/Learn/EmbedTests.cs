using System.Net;
using System.Text;
using System.Text.Json;
using Sahar.Core.Mind.Learn;
using Sahar.Core.Mind.Models;

namespace Sahar.Core.Tests.Mind.Learn;

/// <summary>0.28 Task 3: the small model that finds by meaning (a second llama-server, here a fake one).</summary>
public sealed class EmbedTests
{
    private sealed class Fake(Func<string[], string> answer, HttpStatusCode code = HttpStatusCode.OK) : HttpMessageHandler
    {
        public List<string[]> Asked { get; } = [];
        public string? Auth { get; private set; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Auth = r.Headers.Authorization?.ToString();
            using var d = JsonDocument.Parse(await r.Content!.ReadAsStringAsync(ct));
            string[] input = [.. d.RootElement.GetProperty("input").EnumerateArray().Select(x => x.GetString()!)];
            Asked.Add(input);
            return new HttpResponseMessage(code) { Content = new StringContent(answer(input), Encoding.UTF8, "application/json") };
        }
    }

    private static string Rows(string[] input, string v = "[3,0,4]") =>
        "{\"data\":[" + string.Join(',', input.Select((_, i) => $"{{\"index\":{input.Length - 1 - i},\"embedding\":{v}}}")) + "]}";

    private static EmbedClient Client(Fake f) => new(f, 8099, "key");
    private static Embedder Make(Fake f, bool there = true) => new(() => there, _ => Task.FromResult<EmbedClient?>(Client(f)));

    [Fact]
    public async Task Embed_MissingModel_Defers()
    {
        var f = new Fake(i => Rows(i));
        var r = await Make(f, there: false).EmbedAsync(["نص"], query: false, TestContext.Current.CancellationToken);
        Assert.Equal("missing", r.Code);
        Assert.Empty(r.Vectors);
        Assert.Empty(f.Asked);
    }

    [Fact]
    public async Task Embed_QueryHasInstruction()
    {
        var f = new Fake(i => Rows(i));
        var e = Make(f);
        await e.EmbedAsync(["سؤال"], query: true, TestContext.Current.CancellationToken);
        await e.EmbedAsync(["مقطع"], query: false, TestContext.Current.CancellationToken);
        Assert.StartsWith("Instruct: ", f.Asked[0][0]);
        Assert.EndsWith("سؤال", f.Asked[0][0]);
        Assert.Equal("مقطع", f.Asked[1][0]);
        Assert.Equal("Bearer key", f.Auth);
    }

    [Fact]
    public async Task Embed_Normalized()
    {
        var r = await Make(new Fake(i => Rows(i))).EmbedAsync(["أ", "ب"], false, TestContext.Current.CancellationToken);
        Assert.Equal("ok", r.Code);
        Assert.Equal(2, r.Vectors.Count);
        Assert.Equal([0.6f, 0f, 0.8f], r.Vectors[0]);
    }

    [Fact]
    public async Task Embed_AnswersInTheOrderAsked()
    {
        var f = new Fake(_ => "{\"data\":[{\"index\":1,\"embedding\":[0,1]},{\"index\":0,\"embedding\":[1,0]}]}");
        var r = await Make(f).EmbedAsync(["أ", "ب"], false, TestContext.Current.CancellationToken);
        Assert.Equal([1f, 0f], r.Vectors[0]);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("not json")]
    [InlineData("{\"data\":[]}")]
    [InlineData("{\"data\":[{\"index\":0,\"embedding\":[0,0]}]}")]
    public async Task Embed_BadAnswer_IsFailed(string body)
    {
        var r = await Make(new Fake(_ => body)).EmbedAsync(["أ"], false, TestContext.Current.CancellationToken);
        Assert.Equal("failed", r.Code);
    }

    [Fact]
    public async Task Embed_ServerSaysNo_OrNeverStarts_IsFailed()
    {
        Assert.Equal("failed", (await Make(new Fake(i => Rows(i), HttpStatusCode.InternalServerError)).EmbedAsync(["أ"], false, TestContext.Current.CancellationToken)).Code);
        var none = new Embedder(() => true, _ => Task.FromResult<EmbedClient?>(null));
        Assert.Equal("failed", (await none.EmbedAsync(["أ"], false, TestContext.Current.CancellationToken)).Code);
    }

    [Fact]
    public async Task Embed_NothingAsked_IsOkAndQuiet()
    {
        var f = new Fake(i => Rows(i));
        Assert.Equal("ok", (await Make(f).EmbedAsync([], false, TestContext.Current.CancellationToken)).Code);
        Assert.Empty(f.Asked);
    }

    [Fact]
    public void Args_OnTheCpu_PooledLast()
    {
        var a = EmbedArgs.For("m.gguf", 8099, "key", 4).ToList();
        string Of(string f) => a[a.IndexOf(f) + 1];
        Assert.Contains("--embedding", a);
        Assert.Equal("last", Of("--pooling"));
        Assert.Equal("0", Of("-ngl"));
        Assert.Equal("none", Of("--device"));
        Assert.Equal("127.0.0.1", Of("--host"));
        Assert.Equal(Of("-c"), Of("-ub"));   // a pooled text must fit one physical batch
    }

    [Fact]
    public void Pin_IsTheCheckedFile()
    {
        var p = ModelCatalog.Embedding;
        Assert.Equal(639_150_592, p.Bytes);
        Assert.Equal("06507c7b42688469c4e7298b0a1e16deff06caf291cf0a5b278c308249c3e439", p.Sha256);
        Assert.Equal("https://huggingface.co/Qwen/Qwen3-Embedding-0.6B-GGUF/resolve/370f27d7550e0def9b39c1f16d3fbaa13aa67728/Qwen3-Embedding-0.6B-Q8_0.gguf",
            ModelCatalog.PinUrl(p).ToString());
        Assert.Equal(ModelCatalog.ProjectorUrl(), ModelCatalog.PinUrl(ModelCatalog.Projector));
    }
}
