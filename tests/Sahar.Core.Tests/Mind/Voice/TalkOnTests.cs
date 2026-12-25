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

    /// <summary>He said only «سحر» and a video's words came after it in the untouched sound: taken for his whole request, what he said
    /// next was thrown away.</summary>
    [Theory]
    [InlineData("سحر", false, WakeNext.Listen)]
    [InlineData("سحر شو الأخبار", false, WakeNext.Short)]
    [InlineData("سحر شو الأخبار", true, WakeNext.Listen)]
    public void AfterHerName_WhileTheSpeakersPlay_MoreIsWaitedFor(string said, bool capped, WakeNext next) =>
        Assert.Equal(next, TalkOn.After(WakeWord.Match(said), capped, played: true));

    [Theory]
    [InlineData("شكرا للمشاهدة")]
    [InlineData("اشتركوا في القناة")]
    [InlineData("ترجمة نانسي قنقر")]
    [InlineData("[موسيقى]")]
    [InlineData("…")]
    [InlineData("Thanks for watching!")]
    [InlineData("شكرا للمشاهدة شكرا للمشاهدة")]
    [InlineData("اشتركوا بالقناة")]
    [InlineData("المترجم للقناة")]
    [InlineData("شكرا على مشاهدتكم")]
    [InlineData("سحر. شكرا للمشاهدة")]   // her name whisper was led to write, and a subtitle
    [InlineData("(تصفيق)")]
    public void NoiseIsNeverARequest(string text) => Assert.True(TalkOn.Noise(text));

    [Theory]
    [InlineData("شكراً يا سحر")]
    [InlineData("حطيلي موسيقى")]
    [InlineData("دوريلي على قناة طبخ")]
    [InlineData("إي")]
    [InlineData("10.")]
    [InlineData("٥")]
    [InlineData("سحر")]        // only her name: she listens
    [InlineData("سحر …")]
    [InlineData("موسيقى")]     // after her name it may be all of his request
    [InlineData("سحر موسيقى")]
    public void HisWordsAreNotNoise(string text) => Assert.False(TalkOn.Noise(text));

    [Theory]
    [InlineData("موسيقى")]
    [InlineData("Music")]
    [InlineData("you")]
    public void ALoneSoundWord_IsNoiseOnlyWhileTalkingOn(string text)
    {
        Assert.True(TalkOn.Noise(text, follow: true));
        Assert.False(TalkOn.Noise(text));
    }

    [Theory]
    [InlineData("خلص", true)]
    [InlineData("خلص شكراً", true)]
    [InlineData("يعطيكي العافية", true)]
    [InlineData("باي", true)]
    [InlineData("باي باي", true)]
    [InlineData("شكرا شكرا", true)]
    [InlineData("خلاص", true)]
    [InlineData("تمام، شكراً يا سحر", true)]
    [InlineData("يسلموا", true)]
    [InlineData("يعطيك العافية", true)]
    [InlineData("الله يعطيكي العافية", true)]
    [InlineData("إي", false)]            // his answer to «بدك كمّل؟»
    [InlineData("طيب", false)]
    [InlineData("تمام", false)]
    [InlineData("سحر", false)]
    [InlineData("بس 5", false)]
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

    [Theory]
    [InlineData("سحر", true)]
    [InlineData("سحر …", true)]
    [InlineData("يا سحر!", true)]
    [InlineData("سحر 5", false)]
    [InlineData("سحر وقفي", false)]
    [InlineData("", false)]
    public void OnlyHerName(string text, bool only) => Assert.Equal(only, TalkOn.OnlyName(text));

    [Fact]
    public void EveryWordOfThePipeArrives()
    {
        // what the engine says to the Mind about her talking (a type the wire does not know is dropped without a word)
        foreach (var t in new[] { "speak", "speak-end", "speak-stop", "ear" })
            Assert.Equal(t, Sahar.Core.Mind.Protocol.MindWire.Decode(Sahar.Core.Mind.Protocol.MindWire.Encode(new() { T = t, Id = "v1" }))?.T);
    }
}
