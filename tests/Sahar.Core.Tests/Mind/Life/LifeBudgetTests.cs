using System.Text.Json;
using Sahar.Core.Mind.Life;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Mind.Life;

/// <summary>0.26 (spec §4.2, §7.3): her daily brain budget, «وقت تفكيري باليوم».</summary>
public class LifeBudgetTests
{
    private static readonly DateOnly Day = new(2026, 12, 10);

    [Fact]
    public void Budget_ChargesStartDay()
    {
        var started = new DateTimeOffset(2026, 12, 10, 23, 58, 0, TimeSpan.FromHours(3));
        var (day, seconds) = LifeBudget.Charge(started, TimeSpan.FromMinutes(4));
        Assert.Equal(Day, day);
        Assert.Equal(240, seconds);
    }

    [Fact]
    public void Budget_ZeroIsOff()
    {
        var b = new LifeBudget(0);
        Assert.False(b.Allows(Day, 0));
        Assert.False(b.Allows(Day, 30));
    }

    [Fact]
    public void Budget_Limit()
    {
        var b = new LifeBudget(20);
        Assert.True(b.Allows(Day, 1199));
        Assert.False(b.Allows(Day, 1200));
    }

    [Theory]
    [InlineData("7", 5)]
    [InlineData("75", 60)]
    [InlineData("-1", 0)]
    [InlineData("35", 35)]
    public void Settings_LifeMinutes_ClampsAndSteps(string json, int want)
    {
        Assert.Equal(20, new SaharSettings().MindLifeMinutes);
        Assert.Contains("mindLifeMinutes", SettingsPatch.Keys);
        var s = SettingsPatch.Apply(new SaharSettings(), "mindLifeMinutes", JsonDocument.Parse(json).RootElement, out var error);
        Assert.Null(error);
        Assert.Equal(want, s.MindLifeMinutes);
    }

    [Fact]
    public void Settings_LifeMinutes_RefusesNonNumber()
    {
        SettingsPatch.Apply(new SaharSettings(), "mindLifeMinutes", JsonDocument.Parse("\"20\"").RootElement, out var error);
        Assert.NotNull(error);
    }
}
