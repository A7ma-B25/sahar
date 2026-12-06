using Sahar.Core.Mind.Online;
using static Sahar.Core.Tests.Mind.Turn.TurnRunnerTests;

namespace Sahar.Core.Tests.Mind.Online;

/// <summary>0.26 (spec §4.7): offline is said plainly — once when the net drops, once when it is back — and it stays
/// until a probe really reaches a provider (no 60-second rest that pretends the net came back).</summary>
public sealed class OnlineStateTests
{
    private DateTimeOffset _now = new(2026, 12, 10, 12, 0, 0, TimeSpan.FromHours(3));
    private OnlineState New() => new(new MemBox(), () => _now);

    [Fact]
    public void Offline_StaysUntilBack()
    {
        var s = New();
        s.GoOffline();
        _now = _now.AddMinutes(10);
        Assert.True(s.Offline);
        Assert.False(s.Usable("groq"));
        s.BackOnline();
        Assert.False(s.Offline);
        Assert.True(s.Usable("groq"));
    }

    /// <summary>Bug 4: Groq counts its day by UTC; 23:30 and 01:00 at +03:00 are the same UTC day, so the count stays.</summary>
    [Fact(Skip = "phase 2أ: bug 4")]
    public void Groq_UsageKeptAcrossLocalMidnight_SameUtcDay()
    {
        _now = new(2026, 12, 6, 23, 30, 0, TimeSpan.FromHours(3));
        var s = New();
        s.Seen("groq", new(Remaining: 900, Limit: 1000, RetryAfterS: null));
        _now = new(2026, 12, 7, 1, 0, 0, TimeSpan.FromHours(3));
        Assert.Equal((100, (int?)1000), s.Usage("groq"));
    }

    [Fact]
    public void BackLine_OncePerOutage()
    {
        var s = New();
        Assert.False(s.TakeBackLine());
        s.BackOnline();                 // never offline: nothing to say
        Assert.False(s.TakeBackLine());
        s.GoOffline();
        s.GoOffline();                  // the same outage
        Assert.False(s.TakeBackLine()); // not back yet
        s.BackOnline();
        Assert.True(s.TakeBackLine());
        Assert.False(s.TakeBackLine());
        s.BackOnline();
        Assert.False(s.TakeBackLine());
        s.GoOffline();                  // a new outage
        s.BackOnline();
        Assert.True(s.TakeBackLine());
    }

    [Fact]
    public void OfflineLine_IsSpecText()
    {
        Assert.Equal("النت مقطوع، عم اشتغل من راسي، رح كون أبطأ شوي 🌙", OnlineTurn.OfflineLine);
        Assert.Equal("رجع النت ✨", OnlineTurn.BackLine);
    }
}
