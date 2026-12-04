using Sahar.Core.Find;
using Sahar.Core.Link;

namespace Sahar.Core.Tests.Find;

/// <summary>0.32.1 C1: the pipe between the engine and her browser window.</summary>
public class BrowserWireTests
{
    /// <summary>Review I2: the window stays up 8 s after a search. «وقّفي» pressed then still stops her answer, so the
    /// window tells the engine every time (with the last job's id), not only while a job runs.</summary>
    [Fact]
    public void StopPressed_AfterTheJob_StillTellsTheEngine()
    {
        var host = HostSource();
        int at = host.IndexOf("_window.StopPressed += ", StringComparison.Ordinal);
        var handler = host[at..host.IndexOf("};", at, StringComparison.Ordinal)];
        Assert.Contains("Send(new BrowserMsg { T = \"stopped\", Id = _jobId });", handler);
        Assert.DoesNotContain("if (", handler);
    }

    /// <summary>Review I4a: the start check that finds the gate not in use is «no-gate» (her own fault, its own line), never
    /// «blocked» (the search engine stopped her, which offers his Chrome).</summary>
    [Fact]
    public void GateNotInUse_IsNoGate_NotBlocked()
    {
        var host = HostSource();
        Assert.DoesNotContain("FindCode.Blocked", host);
        Assert.Contains("Code = await _ready! ? FindCode.Ok : FindCode.NoGate", host);
    }

    private static string HostSource()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Sahar.slnx"))) dir = dir.Parent;
        return File.ReadAllText(Path.Combine(dir!.FullName, "src", "Sahar.Settings", "Browser", "BrowserHost.cs"));
    }

    [Fact]
    public void Wire_RoundTrips()
    {
        var hits = new[] { new SearchHit("https://a.example/x", "عنوان", "") };
        var back = BrowserWire.Read(BrowserWire.Write(new BrowserMsg { T = "result", Id = 7, Code = FindCode.Ok, Hits = [.. hits] }))!;
        Assert.Equal("result", back.T);
        Assert.Equal(7, back.Id);
        Assert.Equal(FindCode.Ok, back.Code);
        Assert.Equal(hits, back.Hits);

        var q = BrowserWire.Read(BrowserWire.Write(new BrowserMsg { T = "search", Id = 8, Q = "سعر الذهب اليوم" }))!;
        Assert.Equal(("search", 8, "سعر الذهب اليوم"), (q.T, q.Id, q.Q));
        Assert.DoesNotContain('\n', BrowserWire.Write(new BrowserMsg { T = "result", Id = 1, Text = "a\nb" }));
    }

    [Theory]
    [InlineData("""{"t":"run","id":1}""")]
    [InlineData("""{"t":""}""")]
    [InlineData("""{"id":1}""")]
    [InlineData("not json")]
    [InlineData("")]
    public void UnknownMessage_IsIgnored(string line) => Assert.Null(BrowserWire.Read(line));

    [Fact]
    public async Task OverlongLine_Closes()
    {
        var ct = TestContext.Current.CancellationToken;
        var ok = new BrowserLines(new StringReader("{\"t\":\"ready\"}\n" + new string('a', 100) + "\n"), max: 50);
        Assert.Equal("{\"t\":\"ready\"}", await ok.NextAsync(ct));
        await Assert.ThrowsAsync<InvalidDataException>(() => ok.NextAsync(ct));

        // The lines come in pieces of any size; a half line at the end is dropped.
        var parts = new BrowserLines(new StringReader("one\ntwo\nthr"), max: 50);
        Assert.Equal("one", await parts.NextAsync(ct));
        Assert.Equal("two", await parts.NextAsync(ct));
        Assert.Null(await parts.NextAsync(ct));
    }

    // test-build's core job runs on Linux: the paths are built with this system's separator (CI 47353988306).
    private static readonly string Her = Path.Combine(Path.GetTempPath(), "Apps", "Sahar");

    [Theory]
    [InlineData("Sahar.Engine.exe", true)]
    [InlineData("sahar.engine.EXE", true)]
    [InlineData("Other.exe", false)]                     // another program in her folder
    [InlineData("../../Temp/Sahar.Engine.exe", false)]   // her name, another folder
    [InlineData("Sahar.Settings/Sahar.Engine.exe", false)]
    [InlineData("", false)]
    [InlineData(null, false)]
    public void Client_NotTheEngine_IsRefused(string? exe, bool ok) =>
        Assert.Equal(ok, LinkTrust.Server(string.IsNullOrEmpty(exe) ? exe : Path.Combine(Her, exe.Replace('/', Path.DirectorySeparatorChar)), Her, null));

    [Fact]
    public void Open_NotFromHits_IsRefused()
    {
        var hits = new BrowserHits();
        Assert.False(hits.Has("https://a.example/x"));
        hits.Keep([new SearchHit("https://a.example/x", "", "")]);
        Assert.True(hits.Has("https://a.example/x"));
        Assert.False(hits.Has("https://a.example/x?more"));
        Assert.False(hits.Has("https://b.example/"));
        Assert.False(hits.Has("HTTPS://A.EXAMPLE/X"));   // the very link, nothing like it
    }
}
