using Sahar.Core.Chat;
using Sahar.Core.Link;
using Sahar.Core.Menu;

namespace Sahar.Core.Tests.Chat;

/// <summary>0.23 bug 22: «وقّف المؤقت» works from the door — as a chat line (the fast path, never her brain) and as the
/// menu's «وقّف المؤقت» command while a timer runs.</summary>
public sealed class TimerStopTests
{
    [Theory]
    [InlineData("وقّف المؤقت")]
    [InlineData("وقفي المؤقت")]
    [InlineData("وقّفي التايمر!")]
    [InlineData("يلا وقف المؤقت")]
    [InlineData("الغي المؤقت")]
    [InlineData("stop the timer")]
    [InlineData("cancel timer")]
    public void StopLines_AreTheFastPath(string line) => Assert.Equal(ChatKind.TimerStop, ChatCommands.Parse(line).Kind);

    [Theory]
    [InlineData("وقف")]
    [InlineData("وقفي الموسيقى")]
    [InlineData("المؤقت")]
    public void OtherLines_AreNot(string line) => Assert.NotEqual(ChatKind.TimerStop, ChatCommands.Parse(line).Kind);

    [Fact]
    public void HerReply_SaysWhatHappened()
    {
        var c = ChatCommands.Parse("وقّف المؤقت");
        Assert.Equal("وقّفت المؤقت.", ChatReply.For(c, new ChatContext(null, 0, TimerRunning: true), Sahar.Core.Settings.Gender.Male));
        Assert.Equal("ما في مؤقت شغّال.", ChatReply.For(c, new ChatContext(null, 0), Sahar.Core.Settings.Gender.Male));
    }

    [Fact]
    public void TheMenusStop_IsAWorkingCommandWhileATimerRuns()
    {
        var running = new MenuState(true, false, false);
        var visible = MenuCatalog.Visible(null, _ => true);
        Assert.Contains("timer-cancel", LinkMenu.Working(running, visible, settingsAvailable: false));
        Assert.DoesNotContain("timer-cancel", LinkMenu.Working(new MenuState(false, false, false), visible, settingsAvailable: false));
    }
}
