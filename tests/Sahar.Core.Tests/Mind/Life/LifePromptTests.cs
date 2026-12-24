using Sahar.Core.Heart;
using Sahar.Core.Mind.Life;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Mind.Life;

/// <summary>0.26 «دفتري» (spec §4.1): what she writes her diary from — kinds, counts and feelings, and his chats only
/// when he allowed learning from them.</summary>
public class LifePromptTests
{
    private static readonly MindAddress Who = new(Gender.Male, "Sami");

    private static LifeDigest Digest(IReadOnlyList<string>? gists = null, string? yesterday = null) => new(
        new DateOnly(2026, 12, 10), false,
        [new HeartMark(new TimeOnly(9, 0), Feeling.Joy, 0.75f, "talked"), new HeartMark(new TimeOnly(14, 30), Feeling.Worry, 0.6f, "task.failed")],
        new Dictionary<string, int> { ["music.control"] = 2, ["reminder.set"] = 1, ["window.switch"] = 1, ["window.minimize"] = 2 },
        gists ?? [], new PerfDigest(1, 0, 0, 0, 2), yesterday);

    private static string All(IEnumerable<Sahar.Core.Mind.Runtime.ChatMessage> m) => string.Join("\n", m.Select(x => x.Content));

    [Fact]
    public void Prompt_NoChatsWhenLearningOff()
    {
        Assert.Empty(LifeDigest.ForPrompt(learnChats: false, ["we talked about his exam"]));
        Assert.Equal(["a", "b"], LifeDigest.ForPrompt(learnChats: true, ["a", "b"]));
        var d = Digest(LifeDigest.ForPrompt(false, ["we talked about his exam"]));
        foreach (var english in new[] { false, true })
        {
            var text = All(LifePrompt.Part(d, DayPart.Closing, Who, english)) + All(LifePrompt.Review(d, Who, english));
            Assert.DoesNotContain(LifePrompt.ChatsHeader, text);
            Assert.DoesNotContain("exam", text);
        }
        var on = All(LifePrompt.Part(Digest(["we talked about his exam"]), DayPart.Closing, Who, false));
        Assert.Contains(LifePrompt.ChatsHeader, on);
        Assert.Contains("exam", on);
    }

    [Fact]
    public void Prompt_HasHeartAndKinds()
    {
        foreach (var english in new[] { false, true })
        {
            var text = All(LifePrompt.Part(Digest(), DayPart.Closing, Who, english));
            Assert.Contains(english ? "joy" : "فرح", text);
            Assert.Contains(english ? "worry" : "قلق: ", text);   // 24/12: no «عليه»: it stayed so for a woman too
            // 1ج: what happened in words, never a code or a tool's name; two tools with one sentence count together
            Assert.Contains(english ? "Sami talked with me" : "Sami حكى معي", text);
            Assert.Contains(english ? "worked the music for him: 2" : "تحكّمتلو بالموسيقى: 2", text);
            Assert.Contains(english ? "arranged the windows for him: 3" : "رتّبتلو الشبابيك عالشاشة: 3", text);
            foreach (var code in new[] { "task.failed", "music.control", "reminder.set", "window." }) Assert.DoesNotContain(code, text);
            Assert.Contains("\"entry\"", text);
        }
        var review = All(LifePrompt.Review(Digest(yesterday: "امبارح كان هادي"), Who, false));
        Assert.Contains("\"summary\"", review);
        Assert.Contains("\"ideas\"", review);
        Assert.Contains("امبارح كان هادي", All(LifePrompt.Part(Digest(yesterday: "امبارح كان هادي"), DayPart.Morning, Who, false)));
    }

    [Fact]
    public void Prompt_CatchUpSaysItIsYesterday()
    {
        var d = Digest() with { CatchUp = true };
        Assert.Contains("2026-12-10", All(LifePrompt.Part(d, DayPart.Closing, Who, true)));
        Assert.Contains(LifePrompt.CatchUpLine, All(LifePrompt.Part(d, DayPart.Closing, Who, true)));
        Assert.DoesNotContain(LifePrompt.CatchUpLine, All(LifePrompt.Part(Digest(), DayPart.Closing, Who, true)));
    }

    [Fact]
    public void Prompt_Note_NamesTheFeelingAndEvent()
    {
        var text = All(LifePrompt.Note(Feeling.Pride, "task.done", Who, english: false));
        Assert.Contains("فخر", text);
        Assert.Contains("عملتلو شغلة وزبطت معي", text);
        Assert.DoesNotContain("task.done", text);
    }

    /// <summary>1ج: two short lines show her how she writes in Syrian (her pages slipped into «وهذا» and «شعرت»).</summary>
    [Fact]
    public void Prompt_ShowsHowSheWrites_InArabicOnly()
    {
        Assert.Contains(LifePrompt.Style, All(LifePrompt.Part(Digest(), DayPart.Evening, Who, false)));
        Assert.Contains(LifePrompt.Style, All(LifePrompt.Note(Feeling.Joy, "talked", Who, false)));
        Assert.DoesNotContain(LifePrompt.Style, All(LifePrompt.Part(Digest(), DayPart.Evening, Who, true)));
        Assert.DoesNotContain(LifePrompt.Style, All(LifePrompt.Note(Feeling.Joy, "talked", Who, true)));
    }

    /// <summary>1ج: how strong is told in words: she wrote «كان بس 0.51 من القوة» on her page.</summary>
    [Theory]
    [InlineData(0.49f, false, "فرح (شوي): ")]
    [InlineData(0.5f, false, "فرح: ")]
    [InlineData(0.7f, false, "فرح (كتير): ")]
    [InlineData(0.49f, true, "joy (a little): ")]
    [InlineData(0.7f, true, "joy (very): ")]
    public void Prompt_HowStrong_InWords_NeverANumber(float value, bool english, string expected)
    {
        var d = Digest() with { Heart = [new HeartMark(new TimeOnly(9, 0), Feeling.Joy, value, "talked")] };
        var text = All(LifePrompt.Part(d, DayPart.Closing, Who, english));
        Assert.Contains((english ? "- 9:00 AM, " : "- تسعة الصبح، ") + expected, text, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("09:00", text);
        Assert.DoesNotContain("0.", text);
    }

    /// <summary>1ج: a count of zero is not told (from «slow replies 0» she wrote that her answers had become slow).</summary>
    [Fact]
    public void Prompt_HowYouDid_TellsOnlyWhatHappened()
    {
        string Closing(PerfDigest p) => All(LifePrompt.Part(Digest() with { Perf = p }, DayPart.Closing, Who, false));
        Assert.Contains("How you did: failed 1, slow replies 2\n", Closing(new(1, 0, 0, 0, 2)));
        Assert.Contains("How you did: they said no 3, undone 4, thumbs down 5\n", Closing(new(0, 3, 4, 5, 0)));
        Assert.DoesNotContain("How you did", Closing(PerfDigest.None));
    }

    [Fact]
    public void Prompt_HasLast7Summaries()
    {
        var d = Digest() with { Last7 = ["ملخص يوم واحد", "ملخص يوم تاني"] };
        var text = All(LifePrompt.Part(d, DayPart.Evening, Who, false));
        Assert.Contains("ملخص يوم واحد", text);
        Assert.Contains("ملخص يوم تاني", text);
    }

    /// <summary>Bug 8 (owner 08/12): her page is written in parts — morning, afternoon, evening, then him and
    /// tomorrow — every feeling with its why, and no word count anywhere.</summary>
    [Fact]
    public void Prompt_EachPart_AsksFeelingsAndWhy_NoWordCount()
    {
        foreach (var part in Enum.GetValues<DayPart>())
        {
            var text = All(LifePrompt.Part(Digest(), part, Who, false));
            Assert.Contains("say why", text);
            Assert.Contains("\"entry\"", text);
            Assert.DoesNotContain("150", text);
            Assert.DoesNotContain("400", text);
        }
        Assert.Contains("morning", All(LifePrompt.Part(Digest(), DayPart.Morning, Who, false)));
        Assert.Contains("afternoon", All(LifePrompt.Part(Digest(), DayPart.Afternoon, Who, false)));
        Assert.Contains("evening", All(LifePrompt.Part(Digest(), DayPart.Evening, Who, false)));
        var closing = All(LifePrompt.Part(Digest(), DayPart.Closing, Who, false));
        Assert.Contains("tomorrow", closing);
        Assert.Contains("how you feel about him", closing);
    }

    [Fact]
    public void Prompt_HowYouDid_OnlyInTheClosing()
    {
        Assert.Contains("How you did", All(LifePrompt.Part(Digest(), DayPart.Closing, Who, false)));
        Assert.DoesNotContain("How you did", All(LifePrompt.Part(Digest(), DayPart.Morning, Who, false)));
    }

    [Fact]
    public void PartOf_SplitsTheDayAtNoonAndFive()
    {
        Assert.Equal(DayPart.Morning, LifePrompt.PartOf(new TimeOnly(0, 0)));
        Assert.Equal(DayPart.Morning, LifePrompt.PartOf(new TimeOnly(11, 59)));
        Assert.Equal(DayPart.Afternoon, LifePrompt.PartOf(new TimeOnly(12, 0)));
        Assert.Equal(DayPart.Afternoon, LifePrompt.PartOf(new TimeOnly(16, 59)));
        Assert.Equal(DayPart.Evening, LifePrompt.PartOf(new TimeOnly(17, 0)));
        Assert.Equal(DayPart.Evening, LifePrompt.PartOf(new TimeOnly(23, 59)));
    }
}
