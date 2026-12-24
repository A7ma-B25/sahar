using Sahar.Core.Jobs;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Jobs;

/// <summary>0.32.0 (spec §8.3): «محلي فقط», read for the jobs and for her own senses.</summary>
public sealed class WebRuleTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-webrule-").FullName;

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    [Fact]
    public void NetAllowed_LocalOnly_False() => Assert.False(WebRule.NetAllowed(new() { MindLocalOnly = true }));

    [Fact]
    public void NetAllowed_Online_True() => Assert.True(WebRule.NetAllowed(new()));

    [Fact]
    public void Unreadable_IsNotKnown()
    {
        var path = Path.Combine(_dir, "settings.json");
        Assert.False(WebRule.LocalOnlyNow(path));     // missing = a fresh install
        File.WriteAllText(path, "{ broken");
        Assert.Null(WebRule.LocalOnlyNow(path));
    }

    [Fact]
    public void Now_ReadsTheFileEachTime()
    {
        var path = Path.Combine(_dir, "settings.json");
        File.WriteAllText(path, "{\"mindLocalOnly\": true}");
        Assert.True(WebRule.LocalOnlyNow(path));
        File.WriteAllText(path, "{\"mindLocalOnly\": false, \"mindWebUnderLocalOnly\": true}");   // the switch of 0.32 in an old file: read past
        Assert.False(WebRule.LocalOnlyNow(path));
    }
}
