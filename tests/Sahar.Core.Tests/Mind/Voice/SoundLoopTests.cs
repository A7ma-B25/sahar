using System.Diagnostics;
using Sahar.Core.Mind.Voice;

namespace Sahar.Core.Tests.Mind.Voice;

/// <summary>Review of 0.42.0 (an old one): his key, then eight seconds of silence with the wake word off. Her ear went to rest from the
/// microphone's own thread, which waited for itself, freed its buffers and wrote into them again: the program fell.</summary>
public sealed class SoundLoopTests
{
    [Fact]
    public void StoppedFromItsOwnWork_ItIsClosedAfterIt_AndAnotherMayStartAtOnce()
    {
        int closed = 0, closedInside = -1, second = 0;
        var waited = TimeSpan.MaxValue;
        using var over = new ManualResetEventSlim();
        _ = new SoundLoop(me =>
        {
            var sw = Stopwatch.StartNew();
            me.Stop();
            waited = sw.Elapsed;
            var again = new SoundLoop(_ => second++, () => { });
            again.Stop();
            closedInside = closed;                               // it still writes into its buffers here
        }, () => { closed++; over.Set(); });
        Assert.True(over.Wait(5000, TestContext.Current.CancellationToken));
        Assert.Equal(0, closedInside);
        Assert.Equal((1, 1), (closed, second));
        Assert.True(waited < TimeSpan.FromMilliseconds(500), $"{waited}");
    }

    [Fact]
    public void StoppedFromOutside_ItIsClosedWhenTheStopReturns()
    {
        int closed = 0;
        var loop = new SoundLoop(me => { while (me.On) Thread.Sleep(5); }, () => closed++);
        loop.Stop();
        Assert.Equal(1, closed);
    }

    /// <summary>«off» comes while the sound waits for the same lock.</summary>
    [Fact]
    public void StoppedByTheOneItsWorkWaitsFor_NothingIsTakenFromUnderIt()
    {
        int closed = 0, closedInside = -1;
        using ManualResetEventSlim inside = new(), over = new();
        var gate = new Lock();
        lock (gate)
        {
            var loop = new SoundLoop(_ => { inside.Set(); lock (gate) closedInside = closed; }, () => { closed++; over.Set(); });
            inside.Wait(TestContext.Current.CancellationToken);
            loop.Stop();
        }
        Assert.True(over.Wait(5000, TestContext.Current.CancellationToken));
        Assert.Equal((0, 1), (closedInside, closed));
    }
}
