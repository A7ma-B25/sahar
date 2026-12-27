using System.Net;
using Sahar.Core.Mind.Models;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Mind.Runtime;

/// <summary>26/12 «السرعة»: what her server read of her instructions is kept on disk, so a new start does not read them again
/// (18 s on his laptop).</summary>
public sealed class PrimedFileTests : IDisposable
{
    private static readonly HardwareProbe HisPc = new(32_510, [new Gpu(Gpu.Intel, 128, false), new Gpu(Gpu.Nvidia, 6_012, false)], true, 200_000);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sahar-primed-" + Guid.NewGuid().ToString("N"));

    public PrimedFileTests() => Directory.CreateDirectory(_dir);
    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static IReadOnlyList<string> Args(int port = 1, string key = "k", string? eyes = null, string model = "m") =>
        ServerArgs.For(Tiers.Plan(HisPc), model, port, key, 10, projector: eyes, slots: @"C:\primed");

    [Fact]
    public void TheServerMaySave_OnlyWhenAFolderIsGiven()
    {
        var a = Args().ToList();
        Assert.Equal(@"C:\primed", a[a.IndexOf("--slot-save-path") + 1]);
        Assert.DoesNotContain("--slot-save-path", ServerArgs.For(Tiers.Plan(HisPc), "m", 1, "k", 10));
    }

    [Fact]
    public void ANewPortOrKey_IsTheSameFile()
    {
        var name = PrimedFile.Name(Args(), "b1", 5, "HER");
        Assert.Equal(name, PrimedFile.Name(Args(port: 9, key: "other"), "b1", 5, "HER"));
        Assert.Matches("^primed-[0-9a-f]{32}\\.bin$", name);
    }

    [Fact]
    public void AnythingThatChangesWhatWasRead_IsAnotherFile()
    {
        string[] all =
        [
            PrimedFile.Name(Args(), "b1", 5, "HER"), PrimedFile.Name(Args(), "b1", 5, "HER 2"), PrimedFile.Name(Args(), "b2", 5, "HER"),
            PrimedFile.Name(Args(), "b1", 6, "HER"), PrimedFile.Name(Args(eyes: "p"), "b1", 5, "HER"), PrimedFile.Name(Args(model: "n"), "b1", 5, "HER"),
        ];
        Assert.Equal(all.Length, all.Distinct().Count());
    }

    [Fact]
    public void OnlyTheNewestStay_AndNothingElseIsTouched()
    {
        string At(string n, int minutes)
        {
            var p = Path.Combine(_dir, n);
            File.WriteAllText(p, "x");
            File.SetLastWriteTimeUtc(p, new DateTime(2026, 12, 26, 12, minutes, 0, DateTimeKind.Utc));
            return p;
        }
        var old = At("primed-" + new string('a', 32) + ".bin", 1);
        var half = At("primed-" + new string('d', 32) + ".bin.tmp", 9);   // a save that was cut
        var his = At("notes.txt", 0);
        var newer = At("primed-" + new string('b', 32) + ".bin", 2);
        var newest = At("primed-" + new string('c', 32) + ".bin", 3);
        var last = At("primed-" + new string('e', 32) + ".bin", 4);   // 28/12: his chat, his chat with her eyes open, a line of her own
        PrimedFile.Tidy(_dir);
        Assert.False(File.Exists(old));
        Assert.False(File.Exists(half));
        Assert.True(File.Exists(newer) && File.Exists(newest) && File.Exists(last) && File.Exists(his));
        PrimedFile.Tidy(Path.Combine(_dir, "nowhere"));
    }

    [Fact]
    public async Task TheServerIsAsked_AndANoIsOnlyANo()
    {
        var server = new Slots();
        var client = new OpenAiClient(server, 1, "k");
        Assert.True(await client.SlotAsync("restore", "primed-1.bin", default));
        Assert.Equal("http://127.0.0.1:1/slots/0?action=restore", server.Url);
        Assert.Equal("""{"filename":"primed-1.bin"}""", server.Body);
        Assert.Equal("Bearer k", server.Auth);
        server.Status = HttpStatusCode.BadRequest;
        Assert.False(await client.SlotAsync("restore", "primed-1.bin", default));
        server.Gone = true;
        Assert.False(await client.SlotAsync("save", "primed-1.bin", default));
    }

    [Fact]
    public void EraseEverything_TakesThem() => Assert.Contains(PrimedFile.Folder, DataEraser.ActivityEntries);

    private sealed class Slots : HttpMessageHandler
    {
        public bool Gone;
        public HttpStatusCode Status = HttpStatusCode.OK;
        public string? Url, Body, Auth;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage req, CancellationToken ct)
        {
            if (Gone) throw new HttpRequestException("refused");
            (Url, Auth) = (req.RequestUri!.ToString(), req.Headers.Authorization?.ToString());
            Body = await req.Content!.ReadAsStringAsync(ct);
            return new HttpResponseMessage(Status) { Content = new StringContent("{}") };
        }
    }
}
