using Sahar.Core.Mind.Eyes;

namespace Sahar.Core.Tests.Mind.Eyes;

/// <summary>25/12: Esc for a look that still waits its turn was lost: it was known only once its turn had come.</summary>
public sealed class OpenLooksTests
{
    private static readonly CancellationToken Ct = TestContext.Current.CancellationToken;

    [Fact]
    public async Task Esc_ReachesALookThatStillWaitsBehindAGlance()
    {
        var open = new OpenLooks();
        using var one = new SemaphoreSlim(0, 1);   // a glance is under way
        var glance = open.Begin("g1", Ct);
        var look = open.Begin("d2", Ct);
        var waits = one.WaitAsync(TimeSpan.FromSeconds(30), look.Token);
        open.Cancel("d2");
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waits.WaitAsync(TimeSpan.FromSeconds(5), Ct));
        Assert.False(glance.IsCancellationRequested);
        open.End(look);
        open.End(glance);
    }

    [Fact]
    public void Esc_BeforeTheLookEvenRan_IsNotLost_AndAnOldOneTouchesNothing()
    {
        var open = new OpenLooks();
        var first = open.Begin("d1", Ct);
        open.Cancel("d1");
        Assert.True(first.IsCancellationRequested);
        var second = open.Begin("d2", Ct);   // he asks again while the first one still ends
        open.End(first);
        open.Cancel("d1");
        open.Cancel(null);
        Assert.False(second.IsCancellationRequested);
        open.CancelAll();
        Assert.True(second.IsCancellationRequested);
        open.End(second);
        open.CancelAll();   // nothing is open: nothing happens
    }
}
