using System.Text.RegularExpressions;
using Sahar.Core.Mind.Eyes;

namespace Sahar.Core.Tests.Mind.Eyes;

/// <summary>24/12: a heavy page: the read was given up after 1.2 s, but its work went on and held the lock, so the next check could not
/// read («مو متأكدة») and his look was refused. One clock for the whole read: it ends in its time, and the lock is free.</summary>
public sealed class ReadClockTests
{
    /// <summary>A page whose every request takes a second, or as long as it is given: she is out when the time is over, not after the page.</summary>
    [Fact]
    public void AHeavyPage_EndsInItsTime_AndTheLockIsFree()
    {
        var now = TimeSpan.Zero;
        var clock = new ReadClock(TimeSpan.FromMilliseconds(1200), () => now);
        var gate = new object();
        int asked = 0;
        Assert.Throws<TimeoutException>(() =>
        {
            lock (gate)
                for (int i = 0; i < 10; i++)
                {
                    uint ms = clock.Next(2000);
                    asked++;
                    now += TimeSpan.FromMilliseconds(Math.Min(1000, ms));
                }
        });
        Assert.Equal(2, asked);
        Assert.Equal(TimeSpan.FromMilliseconds(1200), now);
        Assert.False(Monitor.IsEntered(gate));
        Assert.True(clock.Over);
    }

    [Fact]
    public void ARequest_GetsWhatIsLeft_AndNeverMoreThanItsOwnLimit()
    {
        var now = TimeSpan.Zero;
        var clock = new ReadClock(TimeSpan.FromSeconds(12), () => now);
        Assert.Equal(2000u, clock.Next(2000));
        now = TimeSpan.FromMilliseconds(11_500);
        Assert.Equal(500u, clock.Next(2000));
        now = TimeSpan.FromMilliseconds(11_999.9);
        Assert.True(clock.Over);   // less than a millisecond: 0 would mean «no limit»
        Assert.Throws<TimeoutException>(() => clock.Next(2000));
    }

    /// <summary>The engine has no unit tests: its wiring is read. Every request to another program asks the clock right before it.</summary>
    [Fact]
    public void EveryRequest_AsksTheClockFirst()
    {
        string Src(string file) => File.ReadAllText(Path.Combine(Sahar.Core.Tests.Review.AuditFixTests.RootFolder(), "src", "Sahar.Engine", "Glances", file)).ReplaceLineEndings("\n");
        var page = Src("UiaPage.cs");
        foreach (var ask in new[] { "Slot(_uia, ElementFromHandle)", "Slot(root, FindAllBuildCache)", "Slot(doc, FindFirst)", "Slot(e, FindAll)", "Slot(doc, GetCurrentPatternAs)",
            "Slot(pattern, DocumentRange)", "Slot(range, RangeGetText)", "Slot(doc, BuildUpdatedCache)", "Slot(e, CurrentName)", "Text(e, property, GetCurrentPropertyValue)" })
        {
            var at = Regex.Matches(page, Regex.Escape(ask));
            Assert.NotEmpty(at);
            foreach (Match m in at) Assert.Matches(@"InTime\(\);[^\n]*(\n[^\n]*)?$", page[..m.Index]);   // on its line or the one before
        }
        var focus = Src("Uia.cs");
        foreach (var ask in new[] { "[GetFocusedElement]", "[CurrentProcessId]", "[CurrentIsPassword]" })
            Assert.Matches(@"UiaPage\.InTime\(\);[^\n]*(\n[^\n]*)?$", focus[..focus.IndexOf(ask, StringComparison.Ordinal)]);
        Assert.DoesNotContain("TotalMilliseconds, blocked", page);   // no second, separate limit
    }
}
