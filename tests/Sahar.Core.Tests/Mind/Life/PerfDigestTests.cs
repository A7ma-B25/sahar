using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Life;
using Sahar.Core.Mind.Log;

namespace Sahar.Core.Tests.Mind.Life;

/// <summary>0.26 (spec §4.2 «بتراقب أداءها»): counted, never generated.</summary>
public class PerfDigestTests
{
    private static ActionEntry E(ActionOutcome o, int feedback = 0) =>
        new(Guid.NewGuid().ToString("N"), DateTimeOffset.UnixEpoch, "music", "s", default, null, o, null, feedback);

    [Fact]
    public void Perf_Counts()
    {
        var day = new[]
        {
            E(ActionOutcome.Failed), E(ActionOutcome.Failed), E(ActionOutcome.AskedNo), E(ActionOutcome.Undone),
            E(ActionOutcome.Done, -1), E(ActionOutcome.Done, 1), E(ActionOutcome.Done),
        };
        Assert.Equal(new PerfDigest(2, 1, 1, 1, 3), PerfDigest.From(day, slowTurns: 3));
    }
}
