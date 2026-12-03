using Sahar.Core.Mind.Voice;

namespace Sahar.Core.Tests.Mind.Voice;

/// <summary>0.29 talking on without «سحر», one-word requests, and what is never a request.</summary>
public sealed class TalkOnTests
{
    [Theory]
    [InlineData("سحر", false, WakeNext.Listen)]
    [InlineData("سحر وقفي", false, WakeNext.Short)]
    [InlineData("سحر افتحي كروم", false, WakeNext.SameBreath)]
    [InlineData("سحر افتحي كروم", true, WakeNext.Listen)]   // cut by its length: his sentence goes on
    public void AfterHerName(string said, bool capped, WakeNext next) => Assert.Equal(next, TalkOn.After(WakeWord.Match(said), capped));

    [Theory]
    [InlineData("شكرا للمشاهدة")]
    [InlineData("اشتركوا في القناة")]
    [InlineData("ترجمة نانسي قنقر")]
    [InlineData("[موسيقى]")]
    [InlineData("…")]
    [InlineData("Thanks for watching!")]
    public void NoiseIsNeverARequest(string text) => Assert.True(TalkOn.Noise(text));

    [Theory]
    [InlineData("شكراً يا سحر")]
    [InlineData("حطيلي موسيقى")]
    [InlineData("دوريلي على قناة طبخ")]
    [InlineData("إي")]
    public void HisWordsAreNotNoise(string text) => Assert.False(TalkOn.Noise(text));

    [Theory]
    [InlineData("خلص", true)]
    [InlineData("خلص شكراً", true)]
    [InlineData("يعطيكي العافية", true)]
    [InlineData("باي", true)]
    [InlineData("خلصي الملف وابعتيه", false)]
    [InlineData("شكراً، وهلق افتحي كروم", false)]
    public void Goodbye_EndsTheTalk(string text, bool ends) => Assert.Equal(ends, TalkOn.Goodbye(text));

    [Fact]
    public void Follows_OnlyWhenOnAndNothingSaysQuiet()
    {
        var t = new TalkOn();
        t.Named();
        Assert.True(t.MayFollow(on: true, quiet: false));
        Assert.False(t.MayFollow(on: false, quiet: false));
        Assert.False(t.MayFollow(on: true, quiet: true));
    }

    [Fact]
    public void Follows_FiveTimes_ThenWaitsForHerName()
    {
        var t = new TalkOn();
        t.Named();
        t.Heard("شو أخبار الطقس؟");
        for (int i = 0; i < TalkOn.Most; i++)
        {
            Assert.True(t.MayFollow(true, false));
            t.Followed();
        }
        Assert.False(t.MayFollow(true, false));
        t.Named();
        Assert.True(t.MayFollow(true, false));
    }

    [Fact]
    public void Goodbye_IsNotFollowed()
    {
        var t = new TalkOn();
        t.Named();
        t.Heard("خلص شكراً");
        Assert.False(t.MayFollow(true, false));
        t.Named();
        t.Heard("شو الساعة");
        Assert.True(t.MayFollow(true, false));
    }
}
