using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Tests.Mind.Tools;

/// <summary>0.25 bug 24: when Pollinations is busy she tries once more after a short wait, then says so plainly.</summary>
public sealed class ImageBusyTests
{
    [Theory]
    [InlineData(500, true)]
    [InlineData(502, true)]
    [InlineData(503, true)]
    [InlineData(504, true)]
    [InlineData(429, false)]   // its own «wait n seconds» line (Retry-After)
    [InlineData(402, false)]
    [InlineData(400, false)]
    [InlineData(200, false)]
    public void Busy_IsAServerOrQueueError(int status, bool busy) => Assert.Equal(busy, MediaTools.ImageBusy(status));

    [Fact]
    public void TheRetryIsShort_AndTheLineSaysBusyAndLater()
    {
        Assert.InRange(MediaTools.ImageRetryAfter.TotalSeconds, 2, 10);
        Assert.Contains("مشغولة", ToolTemplates.ImageBusy);
        Assert.Contains("جرّب بعد شوي", ToolTemplates.ImageBusy);
        Assert.DoesNotContain("Pollinations", ToolTemplates.ImageBusy);   // the drawing service, in her words
    }
}
