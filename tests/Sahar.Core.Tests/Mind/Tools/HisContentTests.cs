using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Tests.Mind.Tools;

/// <summary>2ج spec §6ب.3: the tools whose output is his (it never goes to an online brain).</summary>
public sealed class HisContentTests
{
    // Task 5 adds page.read, screen.look and day.summary here when they exist.
    public static readonly string[] His = ["clipboard.read", "file.find", "file.open", "watch.list"];

    [Fact]
    public void Marked_ExactlyThese() =>
        Assert.Equal(His.Order(), ToolCatalog.All.Where(t => t.HisContent).Select(t => t.Name).Order());

    [Theory]
    [InlineData("music.now")]
    [InlineData("weather.now")]
    [InlineData("prayer.next")]
    [InlineData("claude.status")]
    [InlineData("timer.start")]
    public void NotHis(string name) => Assert.False(ToolCatalog.All.Single(t => t.Name == name).HisContent);
}
