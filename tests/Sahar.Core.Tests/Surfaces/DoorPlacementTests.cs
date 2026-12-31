using Sahar.Core.Brain;
using Sahar.Core.Geometry;
using Sahar.Core.Surfaces;
using Xunit;

namespace Sahar.Core.Tests.Surfaces;

public class DoorPlacementTests
{
    [Theory]
    [InlineData(1f, 0f)]
    [InlineData(1.5f, 0f)]
    [InlineData(1.25f, -1920f)]   // a second screen on the left
    public void The_page_draws_her_body_exactly_where_it_stands(float dpi, float left)
    {
        var monitor = new RectF(left, 40, 1920, 1080);
        var body = new RectF(left + 700, 500, 120 * dpi, 115.5f * dpi);
        var (x, y, size) = DoorPlacement.Drawing(body, monitor, dpi);
        float unit = size / DoorPlacement.Units;
        Assert.Equal(body.X, (x + DoorPlacement.BodyX * unit) * dpi + monitor.X, 0.01f);
        Assert.Equal(body.Y, (y + DoorPlacement.BodyY * unit) * dpi + monitor.Y, 0.01f);
        Assert.Equal(body.Width, DoorPlacement.BodyWidth * unit * dpi, 0.01f);
    }

    [Fact]
    public void Her_own_window_over_the_whole_monitor_is_not_a_fullscreen_app()
    {
        var all = new RectI(0, 0, 1920, 1080);
        Assert.False(Fullscreen.IsFullscreen(all, all, Fullscreen.OwnSurface, hasCaption: false));
        Assert.True(Fullscreen.IsFullscreen(all, all, "SomeGame", hasCaption: false));
    }
}
