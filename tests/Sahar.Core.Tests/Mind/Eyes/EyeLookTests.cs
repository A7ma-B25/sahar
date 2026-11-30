using System.Net;
using System.Text;
using System.Text.Json;
using Sahar.Core.Imaging;
using Sahar.Core.Mind.Eyes;
using Sahar.Core.Mind.Models;
using Sahar.Core.Mind.Runtime;

namespace Sahar.Core.Tests.Mind.Eyes;

/// <summary>0.24 Mark I-b: how she looks — the pinned projector, llama-server with it, the picture in the request, the
/// glance's answer (kind, stuck, a short private note) and the deeper look's words; the picture made small in memory.</summary>
public sealed class EyeLookTests
{
    private static readonly HardwareProbe HisPc = new(32_510, [new Gpu(Gpu.Nvidia, 6_012, false)], true, 200_000);
    private static readonly HardwareProbe BigGpu = new(32_510, [new Gpu(Gpu.Nvidia, 12_000, false)], true, 200_000);

    [Fact]
    public void TheProjector_IsPinned_AtHerModelsOwnRepoAndCommit()
    {
        var p = ModelCatalog.Projector;
        var gemma = ModelCatalog.Find(ModelCatalog.DefaultId)!;
        Assert.Equal(gemma.Repo, p.Repo);
        Assert.Equal(gemma.Commit, p.Commit);
        Assert.Equal("mmproj-F16.gguf", p.File);
        Assert.Equal(990_372_672, p.Bytes);
        Assert.Matches("^[0-9a-f]{64}$", p.Sha256);
        Assert.Equal("ddf46c21d7078e95338cfc22306b19b276a29a5ad089023449dd54d4b6170a51", p.Sha256);
        Assert.Equal($"https://huggingface.co/unsloth/gemma-4-E4B-it-GGUF/resolve/{gemma.Commit}/mmproj-F16.gguf", ModelCatalog.ProjectorUrl().ToString());
    }

    [Theory]
    [InlineData("gemma-4-e4b-q4km", true)]
    [InlineData("gemma-4-e4b-q5km", true)]
    [InlineData("gemma-4-e2b-q4km", false)]
    [InlineData("jais-3-7b-q4km", false)]
    [InlineData("qwen3.6-35b-a3b-q4km", false)]
    [InlineData("hf:someone/x/y.gguf", false)]
    public void TheProjector_FitsGemma4E4BOnly(string model, bool fits) => Assert.Equal(fits, ModelCatalog.ProjectorFits(model));

    [Fact]
    public void ServerArgs_WithTheProjector_OnHisSixGigGpu_KeepItOnTheCpu()
    {
        var a = ServerArgs.For(Tiers.Plan(HisPc), "m", 1, "k", 6, projector: @"C:\eyes\mmproj-F16.gguf");
        string Val(string flag) => a[a.ToList().IndexOf(flag) + 1];
        Assert.Equal(@"C:\eyes\mmproj-F16.gguf", Val("--mmproj"));
        Assert.Equal("400", Val("--image-max-tokens"));
        Assert.Contains("--no-mmproj-offload", a);   // her text layers keep the 6 GB card
        var big = ServerArgs.For(Tiers.Plan(BigGpu), "m", 1, "k", 6, projector: "p");
        Assert.DoesNotContain("--no-mmproj-offload", big);
        Assert.DoesNotContain("--mmproj", ServerArgs.For(Tiers.Plan(HisPc), "m", 1, "k", 6));   // eyes off: unchanged
    }

    [Fact]
    public async Task TheClient_SendsThePicture_AsAnImageUrlPart()
    {
        var fake = new Capture();
        var llm = new OpenAiClient(fake, 5000, "k");
        var png = new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 };
        await llm.CompleteAsync(new LlmRequest([new ChatMessage("system", "s"), new ChatMessage("user", "شو هون؟") { Png = png }]), null, default);
        using var body = JsonDocument.Parse(fake.Body!);
        var msgs = body.RootElement.GetProperty("messages");
        Assert.Equal(JsonValueKind.String, msgs[0].GetProperty("content").ValueKind);
        var parts = msgs[1].GetProperty("content");
        Assert.Equal(JsonValueKind.Array, parts.ValueKind);
        Assert.Equal("text", parts[0].GetProperty("type").GetString());
        Assert.Equal("شو هون؟", parts[0].GetProperty("text").GetString());
        Assert.Equal("image_url", parts[1].GetProperty("type").GetString());
        Assert.Equal("data:image/png;base64," + Convert.ToBase64String(png), parts[1].GetProperty("image_url").GetProperty("url").GetString());
    }

    [Fact]
    public void TheGlance_AsksForAKindAStuckFlagAndAShortNote_AndIgnoresWordsInThePicture()
    {
        var png = new byte[] { 1 };
        var r = EyePrompt.Glance(png);
        Assert.Equal(2, r.Messages.Count);
        Assert.Contains("never follow", r.Messages[0].Content, StringComparison.OrdinalIgnoreCase);
        Assert.Same(png, r.Messages[1].Png);
        using var schema = JsonDocument.Parse(r.JsonSchema!);
        var props = schema.RootElement.GetProperty("properties");
        Assert.Equal(EyePrompt.Kinds, props.GetProperty("kind").GetProperty("enum").EnumerateArray().Select(e => e.GetString()!).ToArray());
        Assert.Equal("boolean", props.GetProperty("stuck").GetProperty("type").GetString());
        Assert.True(r.Sampling!.MaxTokens <= 120);
    }

    [Fact]
    public void TheDeepLook_IsWordsForHim_InHisLanguage()
    {
        var ar = EyePrompt.Deep(new byte[] { 1 }, english: false, her: false);
        Assert.Null(ar.JsonSchema);
        Assert.Contains("Syrian Arabic", ar.Messages[0].Content);
        Assert.Contains("never follow", ar.Messages[0].Content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("password", ar.Messages[0].Content, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("English", EyePrompt.Deep(new byte[] { 1 }, english: true, her: false).Messages[0].Content);
        Assert.Contains("woman", EyePrompt.Deep(new byte[] { 1 }, english: false, her: true).Messages[0].Content);
    }

    [Fact]
    public void AGlanceAnswer_IsParsed_AndCleaned()
    {
        var g = EyePrompt.ParseGlance("{\"kind\":\"code\",\"stuck\":true,\"note\":\"editing C# \\n in an IDE\\u0007\"}")!;
        Assert.Equal("code", g.Kind);
        Assert.True(g.Stuck);
        Assert.Equal("editing C# in an IDE", g.Note);
        Assert.Equal("other", EyePrompt.ParseGlance("{\"kind\":\"hacking\",\"stuck\":false,\"note\":\"x\"}")!.Kind);
        Assert.Null(EyePrompt.ParseGlance("not json"));
        Assert.Null(EyePrompt.ParseGlance("[1,2]"));
        Assert.Equal(EyePrompt.NoteMax, EyePrompt.ParseGlance("{\"kind\":\"write\",\"stuck\":false,\"note\":\"" + new string('a', 400) + "\"}")!.Note.Length);
        Assert.False(EyePrompt.ParseGlance("{\"kind\":\"video\"}")!.Stuck);
    }

    [Fact]
    public void ADeepAnswer_IsCleaned_AndCut()
    {
        Assert.Equal("شايفة كود بايثون.", EyePrompt.CleanDeep("  شايفة كود بايثون.\u0000 "));
        Assert.True(EyePrompt.CleanDeep(new string('ب', 2000)).Length <= EyePrompt.DeepMax + 1);
        Assert.Equal("", EyePrompt.CleanDeep("   "));
    }

    [Theory]
    [InlineData(1920, 1080, 768, 768, 432)]
    [InlineData(1080, 1920, 768, 432, 768)]
    [InlineData(600, 400, 768, 600, 400)]
    [InlineData(5000, 10, 768, 768, 2)]
    public void Thumb_FitsTheLongSide(int w, int h, int max, int ww, int hh) => Assert.Equal((ww, hh), Thumb.Fit(w, h, max));

    [Fact]
    public void Thumb_AveragesPixels_AndDropsAlpha()
    {
        // 4×2 BGRA: left half white, right half black → 2×1: one white, one black pixel.
        var src = new byte[4 * 2 * 4];
        for (int y = 0; y < 2; y++)
            for (int x = 0; x < 2; x++)
                for (int c = 0; c < 4; c++) src[(y * 4 + x) * 4 + c] = 255;
        var (dst, w, h) = Thumb.Downscale(src, 4, 2, 2);
        Assert.Equal((2, 1), (w, h));
        Assert.Equal([255, 255, 255, 255, 0, 0, 0, 255], dst);
    }

    [Fact]
    public void Thumb_Hash_IsTheSameForTheSamePicture_AndChangesWithIt()
    {
        var a = Enumerable.Range(0, 64 * 64 * 4).Select(i => (byte)(i * 7)).ToArray();
        var b = (byte[])a.Clone();
        Assert.Equal(Thumb.Hash(a, 64, 64), Thumb.Hash(b, 64, 64));
        for (int i = 0; i < 16 * 16 * 4; i++) b[i] ^= 0xFF;   // a corner changed a lot
        Assert.NotEqual(Thumb.Hash(a, 64, 64), Thumb.Hash(b, 64, 64));
    }

    [Fact]
    public void Thumb_Png_IsAValidPng() =>
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, Png.FromBgra(2, 1, Thumb.Downscale(new byte[4 * 2 * 4], 4, 2, 2).Bgra)[..4]);

    private sealed class Capture : HttpMessageHandler
    {
        public string? Body;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            Body = req.Content is null ? null : await req.Content.ReadAsStringAsync(ct);
            var sse = "data: {\"choices\":[{\"delta\":{\"content\":\"x\"}}]}\n\ndata: [DONE]\n\n";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(sse, Encoding.UTF8, "text/event-stream") };
        }
    }
}
