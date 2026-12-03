using System.Security.Cryptography;
using Sahar.Core.Mind.Download;
using Sahar.Core.Mind.Learn;

namespace Sahar.Core.Tests.Mind.Learn;

/// <summary>0.28 Task 5: the pinned files she fetches on first use — said with their size first, used only when their SHA-256 is the pin.</summary>
public sealed class HelperFileTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-helper-").FullName;
    private static readonly byte[] Good = "the right bytes"u8.ToArray();
    private readonly List<long> _said = [];
    private int _runs;

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private static HelperPin Pin => new("helper", new Uri("https://github.com/x/y/z.exe"), "z.exe", Good.Length, Convert.ToHexStringLower(SHA256.HashData(Good)));

    private HelperFile Make(string state = "done", byte[]? bytes = null) => new(Pin, _dir, (plan, _, _) =>
    {
        _runs++;
        Assert.NotNull(plan.ApprovedAt);
        Assert.NotEmpty(_said);   // said before a byte moves
        if (state == "done") File.WriteAllBytes(plan.File, bytes ?? Good);
        return Task.FromResult(new DownloadResult(state, 0));
    }, p => _said.Add(p.Bytes), () => DateTimeOffset.UnixEpoch);

    [Fact]
    public async Task Helper_AnnouncedOnce()
    {
        var h = Make("paused");
        Assert.False(h.Ready);
        Assert.Equal("paused", await h.EnsureAsync(null, TestContext.Current.CancellationToken));
        Assert.Equal("paused", await h.EnsureAsync(null, TestContext.Current.CancellationToken));
        Assert.Equal([(long)Good.Length], _said);
        Assert.Equal(2, _runs);
    }

    [Fact]
    public async Task Helper_Downloaded_IsReady_AndNeverFetchedAgain()
    {
        var h = Make();
        Assert.Equal("ok", await h.EnsureAsync(null, TestContext.Current.CancellationToken));
        Assert.True(h.Ready);
        Assert.Equal("ok", await Make().EnsureAsync(null, TestContext.Current.CancellationToken));
        Assert.Equal(1, _runs);
    }

    [Fact]
    public async Task Helper_ShaMismatch_NotUsed()
    {
        var wrong = "the wrong bytes"u8.ToArray();   // the same length
        Assert.Equal(Good.Length, wrong.Length);
        File.WriteAllBytes(Path.Combine(_dir, "z.exe"), wrong);
        var h = Make();
        Assert.False(h.Ready);
        Assert.Equal("mismatch", await h.EnsureAsync(null, TestContext.Current.CancellationToken));
        Assert.Equal(0, _runs);
        Assert.Empty(_said);
        Assert.Equal(wrong, File.ReadAllBytes(Path.Combine(_dir, "z.exe")));   // his disk: left as it is
    }

    [Fact]
    public async Task Helper_ReplacedLater_IsNoticed()
    {
        var h = Make();
        await h.EnsureAsync(null, TestContext.Current.CancellationToken);
        File.WriteAllBytes(Path.Combine(_dir, "z.exe"), "the wrong bytes"u8.ToArray());
        File.SetLastWriteTimeUtc(Path.Combine(_dir, "z.exe"), DateTime.UtcNow.AddMinutes(1));
        Assert.False(h.Ready);
    }

    [Fact]
    public async Task Helper_TwoAtOnce_OneDownload()
    {
        var h = Make();
        var r = await Task.WhenAll(h.EnsureAsync(null, TestContext.Current.CancellationToken), h.EnsureAsync(null, TestContext.Current.CancellationToken));
        Assert.Equal(["ok", "ok"], r);
        Assert.Equal(1, _runs);
    }

    [Fact]
    public void Pins_ComeFromOfficialHosts()
    {
        Assert.All(new[] { HelperPin.Embedding, HelperPin.YtDlp }, p =>
        {
            Assert.True(DownloadRules.Allowed(p.Url));
            Assert.Matches("^[0-9a-f]{64}$", p.Sha256);
        });
        Assert.Equal(23_575_744, HelperPin.YtDlp.Bytes);
        Assert.Contains("2026.10.26", HelperPin.YtDlp.Url.ToString());
    }
}
