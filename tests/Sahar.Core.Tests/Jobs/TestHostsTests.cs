using System.Net;
using System.Net.Sockets;
using System.Text;
using Sahar.Core.Jobs;

namespace Sahar.Core.Tests.Jobs;

/// <summary>0.27 Task 20: the test-only resolver hook (<c>SAHAR_TEST_RESOLVE</c>, test mode only) that lets the jarvis UI stage's
/// fake Hermes serve the cited page at a public-looking name on loopback. Proves it is explicit and narrow: only the names it
/// lists dial 127.0.0.1; every other name, every address literal and every redirect is vetted as in production; without it
/// (production: <c>new PageFetcher(PageFetcher.CreateHandler(PageFetcher.SystemResolve), PageFetcher.SystemResolve)</c>) a name
/// resolving to loopback is refused as before.</summary>
public class TestHostsTests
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

    private static HttpResponseMessage Page(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "text/html") };

    private static HttpResponseMessage Redirect(string to) =>
        new(HttpStatusCode.Found) { Headers = { Location = new Uri(to, UriKind.RelativeOrAbsolute) } };

    /// <summary>What a hostile or careless DNS would say: loopback for every name (the guard must refuse it unless mapped).</summary>
    private static Task<IPAddress[]> LoopbackDns(string h, CancellationToken ct) => Task.FromResult(new[] { IPAddress.Loopback });

    [Fact]
    public void Parse_KeepsOnlyPublicLookingNames()
    {
        var t = TestHosts.Parse(" Mics.Review-Lab.test , bad, 127.0.0.1, localhost, a.localhost, [::1], ,x.example.com.")!;
        Assert.True(t.Maps("mics.review-lab.test"));
        Assert.True(t.Maps("MICS.review-lab.TEST"));
        Assert.True(t.Maps("x.example.com"));
        Assert.True(t.Maps("x.example.com."));
        Assert.False(t.Maps("bad"));
        Assert.False(t.Maps("127.0.0.1"));
        Assert.False(t.Maps("localhost"));
        Assert.False(t.Maps("a.localhost"));
        Assert.False(t.Maps("::1"));
        Assert.False(t.Maps("other.review-lab.test"));
        Assert.Equal(2, t.Count);
    }

    [Theory]
    [InlineData(null)] [InlineData("")] [InlineData("  ")] [InlineData("localhost,127.0.0.1,nodot")]
    public void Parse_NothingUsable_IsNull(string? value) => Assert.Null(TestHosts.Parse(value));

    [Fact]
    public void FromEnvironment_OnlyInTestMode()
    {
        var old = Environment.GetEnvironmentVariable(TestHosts.Variable);
        try
        {
            Environment.SetEnvironmentVariable(TestHosts.Variable, "mics.review-lab.test");
            Assert.Null(TestHosts.FromEnvironment(testMode: false));   // production: the variable means nothing
            Assert.True(TestHosts.FromEnvironment(testMode: true)!.Maps("mics.review-lab.test"));
        }
        finally { Environment.SetEnvironmentVariable(TestHosts.Variable, old); }
    }

    [Fact]
    public async Task MappedName_PassesTheGuard_WithoutAskingDns()
    {
        var asked = 0;
        Task<IPAddress[]> Dns(string h, CancellationToken ct) { asked++; return LoopbackDns(h, ct); }
        var h = new FakeHandler(_ => Page("<p>hello mapped</p>"));
        var f = new PageFetcher(h, Dns, TestHosts.Parse("mics.review-lab.test"));
        Assert.Equal("hello mapped", await f.TextAsync("https://mics.review-lab.test:8643/a", default));
        Assert.Equal(0, asked);
    }

    [Fact]
    public async Task UnmappedName_ToLoopback_StillRefused()
    {
        var h = new FakeHandler(_ => Page("leak"));
        var f = new PageFetcher(h, LoopbackDns, TestHosts.Parse("mics.review-lab.test"));
        Assert.Null(await f.TextAsync("https://other.review-lab.test/a", default));
        Assert.Null(await f.TextAsync("https://127.0.0.1/a", default));   // an address literal is never a mapped name
        Assert.Null(await f.TextAsync("https://[::1]/a", default));
        Assert.Empty(h.Seen);
    }

    [Fact]
    public async Task MappedName_StaysHttpsOnly()
    {
        var h = new FakeHandler(_ => Page("x"));
        Assert.Null(await new PageFetcher(h, LoopbackDns, TestHosts.Parse("mics.review-lab.test")).TextAsync("http://mics.review-lab.test/a", default));
        Assert.Empty(h.Seen);
    }

    [Fact]
    public async Task MappedName_RedirectToPrivate_Refused()
    {
        var h = new FakeHandler(u => u.Host == "mics.review-lab.test" ? Redirect("https://10.0.0.5/secret") : Page("leak"));
        Assert.Null(await new PageFetcher(h, LoopbackDns, TestHosts.Parse("mics.review-lab.test")).TextAsync("https://mics.review-lab.test/a", default));
        Assert.Single(h.Seen);
        var h2 = new FakeHandler(u => u.Host == "mics.review-lab.test" ? Redirect("https://inside.review-lab.test/secret") : Page("leak"));
        Assert.Null(await new PageFetcher(h2, LoopbackDns, TestHosts.Parse("mics.review-lab.test")).TextAsync("https://mics.review-lab.test/a", default));
        Assert.Single(h2.Seen);
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Sahar.slnx"))) dir = dir.Parent;
        return dir?.FullName ?? throw new DirectoryNotFoundException("repo root (Sahar.slnx) not found");
    }

    /// <summary>The wiring: the Mind's research host builds the hook only from its --test-mode flag (MindHost passes the flag
    /// Program read from its own command line), and nothing else in the product reads the variable or parses names.</summary>
    [Fact]
    public void Wiring_TestModeOnly_ProductionCallUnchanged()
    {
        var src = Path.Combine(Root(), "src");
        var host = File.ReadAllText(Path.Combine(src, "Sahar.Mind", "Hermes", "ResearchHost.cs"));
        Assert.Contains("TestHosts.FromEnvironment(testMode)", host);
        Assert.Contains("new PageFetcher(PageFetcher.CreateHandler(PageFetcher.SystemResolve, test), PageFetcher.SystemResolve, test)", host);
        var study = File.ReadAllText(Path.Combine(src, "Sahar.Mind", "Learn", "StudyHost.cs"));   // 0.28: the same wiring for a page she studies
        Assert.Contains("TestHosts.FromEnvironment(testMode)", study);
        Assert.Contains("new PageFetcher(PageFetcher.CreateHandler(PageFetcher.SystemResolve, test), PageFetcher.SystemResolve, test)", study);
        var find = File.ReadAllText(Path.Combine(src, "Sahar.Mind", "Find", "FindHost.cs"));   // 0.32.1: the pages of a find
        Assert.Contains("TestHosts.FromEnvironment(testMode)", find);
        Assert.Contains("new PageFetcher(PageFetcher.CreateHandler(PageFetcher.SystemResolve, test), PageFetcher.SystemResolve, test)", find);
        Assert.Contains("new Hermes.ResearchHost(Settings, Send, _runtime, _registry, () => _lastUse = DateTimeOffset.UtcNow, testMode)",
            File.ReadAllText(Path.Combine(src, "Sahar.Mind", "MindHost.cs")));
        Assert.Contains("new MindHost(pipe, Arg(\"--script\"), args.Contains(\"--test-mode\"))", File.ReadAllText(Path.Combine(src, "Sahar.Mind", "Program.cs")));
        // 0.32.1: her browser window's gate, from the Settings app's own --test-mode flag.
        Assert.Contains("new BrowserGate(new GateLimits(), Sahar.Core.Jobs.TestHosts.FromEnvironment(options.TestMode))",
            File.ReadAllText(Path.Combine(src, "Sahar.Settings", "Browser", "BrowserHost.cs")));
        foreach (var f in Directory.EnumerateFiles(src, "*.cs", SearchOption.AllDirectories).Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")))
        {
            if (Path.GetFileName(f) == "TestHosts.cs") continue;
            var text = File.ReadAllText(f);
            Assert.DoesNotContain("SAHAR_TEST_RESOLVE", text);
            Assert.DoesNotContain("TestHosts.Parse(", text);
            if (Path.GetFileName(f) is not ("ResearchHost.cs" or "StudyHost.cs" or "BrowserHost.cs" or "FindHost.cs")) Assert.DoesNotContain("TestHosts.FromEnvironment(", text);
        }
    }

    /// <summary>The real handler's connect step: a mapped name dials 127.0.0.1 on the URL's port; the same name without the hook
    /// (the production wiring) never opens a socket even though DNS says loopback.</summary>
    [Fact]
    public async Task Handler_MappedNameDialsLoopback_ProductionWiringDoesNot()
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var url = $"https://mics.review-lab.test:{port}/a";

        using (var production = PageFetcher.CreateHandler(LoopbackDns))
            Assert.Null(await new PageFetcher(production, LoopbackDns).TextAsync(url, default));
        Assert.False(listener.Pending());   // refused before any socket was opened

        var hosts = TestHosts.Parse("mics.review-lab.test");
        using var test = PageFetcher.CreateHandler(LoopbackDns, hosts);
        var fetch = new PageFetcher(test, LoopbackDns, hosts).TextAsync(url, default);
        using var accepted = await listener.AcceptTcpClientAsync().WaitAsync(TimeSpan.FromSeconds(10));
        Assert.True(accepted.Connected);   // it dialled loopback on the URL's port
        accepted.Close();   // no TLS here: the fetch then ends unreachable (null), never an exception
        Assert.Null(await fetch);
    }
}
