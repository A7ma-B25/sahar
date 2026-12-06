using Sahar.Core.Jobs;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Jobs;

/// <summary>0.32.0 (spec §8.3): «محلي فقط» and «اسمحيلي افتح صفحات الويب», read for the jobs.</summary>
public sealed class WebRuleTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-webrule-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    [Fact]
    public void Rule()
    {
        Assert.True(WebRule.Ok(new()));
        Assert.False(WebRule.Ok(new() { MindLocalOnly = true }));
        Assert.True(WebRule.Ok(new() { MindLocalOnly = true, MindWebUnderLocalOnly = true }));
    }

    [Fact]
    public void NetAllowed_LocalOnly_False() => Assert.False(WebRule.NetAllowed(new() { MindLocalOnly = true, MindWebUnderLocalOnly = true }));

    [Fact]
    public void NetAllowed_Online_True() => Assert.True(WebRule.NetAllowed(new()));

    [Fact]
    public void Unreadable_MeansNoWeb()
    {
        var path = Path.Combine(_dir, "settings.json");
        Assert.True(WebRule.OkNow(path));             // missing = a fresh install
        Assert.False(WebRule.LocalOnlyNow(path));
        File.WriteAllText(path, "{ broken");
        Assert.False(WebRule.OkNow(path));
        Assert.Null(WebRule.LocalOnlyNow(path));
    }

    [Fact]
    public void Now_ReadsTheFileEachTime()
    {
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{\"mindLocalOnly\": true}");
        Assert.False(WebRule.OkNow(path));
        Assert.True(WebRule.LocalOnlyNow(path));
        File.WriteAllText(path, "{\"mindLocalOnly\": true, \"mindWebUnderLocalOnly\": true}");
        Assert.True(WebRule.OkNow(path));
        Assert.True(WebRule.LocalOnlyNow(path));
    }
}
