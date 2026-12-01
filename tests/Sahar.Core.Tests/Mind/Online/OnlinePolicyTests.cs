using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Runtime;
using static Sahar.Core.Tests.Mind.Turn.TurnRunnerTests;

namespace Sahar.Core.Tests.Mind.Online;

/// <summary>0.26.1 Task 9: online errors rest by their reason; 403 and 429 are told once a day each.</summary>
public sealed class OnlinePolicyTests
{
    private static readonly DateTimeOffset Evening = new(2026, 12, 1, 22, 30, 0, TimeSpan.Zero);

    [Fact]
    public void Blocked_Rests24h() => Assert.Equal(TimeSpan.FromHours(24), OnlinePolicy.RestFor(OnlineErrors.Blocked, Evening));

    [Fact]
    public void Quota_RestsUntilUtcMidnight() => Assert.Equal(new TimeSpan(1, 30, 0), OnlinePolicy.RestFor(OnlineErrors.Quota, Evening));

    [Fact]
    public void Quota_RestUsesUtcEvenWithLocalOffset() =>
        Assert.Equal(new TimeSpan(1, 30, 0), OnlinePolicy.RestFor(OnlineErrors.Quota, Evening.ToOffset(TimeSpan.FromHours(3))));

    [Fact]
    public void Server_Rests45s() => Assert.Equal(TimeSpan.FromSeconds(45), OnlinePolicy.RestFor(OnlineErrors.Server, Evening));

    [Fact]
    public void KeyBad_And_Others_HaveNoTimedRest()
    {
        Assert.Null(OnlinePolicy.RestFor(OnlineErrors.KeyBad, Evening));
        Assert.Null(OnlinePolicy.RestFor(OnlineErrors.Timeout, Evening));
    }

    [Fact]
    public void KeyBad_DoesNotRestOthers()
    {
        var s = new OnlineState(new MemBox(), () => Evening);
        s.Rest("groq", OnlineErrors.KeyBad, null);
        Assert.False(s.Usable("groq"));
        Assert.True(s.Usable("openrouter"));
        s.KeyChanged("groq");
        Assert.True(s.Usable("groq"));
    }

    [Fact]
    public void Blocked_RestsThatProviderOnly_For24h()
    {
        var now = Evening;
        var s = new OnlineState(new MemBox(), () => now);
        s.Rest("groq", OnlineErrors.Blocked, null);
        Assert.False(s.Usable("groq"));
        Assert.True(s.Usable("openrouter"));
        now = Evening.AddHours(23);
        Assert.False(s.Usable("groq"));
        now = Evening.AddHours(24).AddSeconds(1);
        Assert.True(s.Usable("groq"));
    }

    [Fact]
    public void TellOnce_ByReason_IsPerReasonPerDay_AndKeepsTheOldOne()
    {
        var now = Evening;
        var box = new MemBox();
        var s = new OnlineState(box, () => now);
        Assert.True(s.TellOnce(OnlineErrors.Blocked));
        Assert.False(s.TellOnce(OnlineErrors.Blocked));
        Assert.True(s.TellOnce(OnlineErrors.Quota));
        Assert.True(s.TellOnce());   // the old "all out" tell is its own, untouched
        Assert.False(new OnlineState(box, () => now).TellOnce(OnlineErrors.Quota));   // survives a restart
        now = Evening.AddHours(3);   // next day
        Assert.True(s.TellOnce(OnlineErrors.Blocked));
    }

    [Fact]
    public void KeyChanged_EndsBlocked_ButNotTheDaysQuotaRest()
    {
        var s = new OnlineState(new MemBox(), () => Evening);
        s.Rest("groq", OnlineErrors.Blocked, null);
        s.Rest("openrouter", OnlineErrors.Quota, null);
        s.KeyChanged("groq");
        s.KeyChanged("openrouter");
        Assert.True(s.Usable("groq"));
        Assert.False(s.Usable("openrouter"));
    }
}
