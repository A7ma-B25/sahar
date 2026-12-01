using System.Net;
using Sahar.Core.Jobs;

namespace Sahar.Core.Tests.Jobs;

public class JobGuardsTests
{
    [Fact]
    public void Https_Only()
    {
        Assert.True(UrlGuard.SchemeOk(new Uri("https://example.com/a")));
        Assert.False(UrlGuard.SchemeOk(new Uri("http://example.com/a")));
        Assert.False(UrlGuard.SchemeOk(new Uri("ftp://example.com/a")));
        Assert.False(UrlGuard.SchemeOk(new Uri("file:///etc/passwd")));
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("127.9.9.9")]
    [InlineData("10.0.0.1")]
    [InlineData("172.16.0.1")]
    [InlineData("172.31.255.255")]
    [InlineData("192.168.1.1")]
    [InlineData("169.254.169.254")]
    [InlineData("100.64.0.1")]
    [InlineData("100.127.255.255")]
    [InlineData("0.0.0.0")]
    [InlineData("0.1.2.3")]
    [InlineData("::1")]
    [InlineData("::")]
    [InlineData("fc00::1")]
    [InlineData("fd12:3456::1")]
    [InlineData("fe80::1")]
    [InlineData("febf::1")]
    [InlineData("::ffff:10.0.0.1")]
    [InlineData("::ffff:127.0.0.1")]
    [InlineData("::ffff:192.168.0.5")]
    [InlineData("::ffff:169.254.1.1")]
    [InlineData("::ffff:100.64.0.1")]
    [InlineData("::ffff:0.0.0.0")]
    public void Private_Rejected(string ip) => Assert.False(UrlGuard.AddressOk(IPAddress.Parse(ip)));

    [Theory]
    [InlineData("1.1.1.1")]
    [InlineData("8.8.8.8")]
    [InlineData("172.15.255.255")]
    [InlineData("172.32.0.1")]
    [InlineData("100.63.255.255")]
    [InlineData("100.128.0.1")]
    [InlineData("2606:4700:4700::1111")]
    [InlineData("::ffff:1.1.1.1")]
    public void Public_Allowed(string ip) => Assert.True(UrlGuard.AddressOk(IPAddress.Parse(ip)));

    [Fact]
    public void FifthIdentical_Trips()
    {
        var b = new LoopBreaker();
        for (var i = 0; i < 4; i++) Assert.False(b.Add("web_search", "a1"));
        Assert.True(b.Add("web_search", "a1"));
    }

    [Fact]
    public void DifferentArgs_Resets()
    {
        var b = new LoopBreaker();
        for (var i = 0; i < 4; i++) Assert.False(b.Add("web_search", "a1"));
        Assert.False(b.Add("web_search", "a2"));
        for (var i = 0; i < 3; i++) Assert.False(b.Add("web_search", "a2"));
        Assert.False(b.Add("web_extract", "a2"));
        for (var i = 0; i < 3; i++) Assert.False(b.Add("web_extract", "a2"));
        Assert.True(b.Add("web_extract", "a2"));
    }

    [Fact]
    public void Invariant_Extra_memory() =>
        Assert.Equal("extra", ToolsetInvariant.Problem(["web_search", "memory"]));

    [Fact]
    public void Invariant_Empty() => Assert.Equal("empty", ToolsetInvariant.Problem([]));

    [Fact]
    public void Invariant_OK()
    {
        Assert.Null(ToolsetInvariant.Problem(["web_search"]));
        Assert.Null(ToolsetInvariant.Problem(["web_extract", "web_search"]));
    }
}
