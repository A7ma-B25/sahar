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
        new Dictionary<string, int> { ["music"] = 2, ["reminder"] = 1 },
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
            var text = All(LifePrompt.Journal(d, Who, english)) + All(LifePrompt.Review(d, Who, english));
            Assert.DoesNotContain(LifePrompt.ChatsHeader, text);
            Assert.DoesNotContain("exam", text);
        }
        var on = All(LifePrompt.Journal(Digest(["we talked about his exam"]), Who, false));
        Assert.Contains(LifePrompt.ChatsHeader, on);
        Assert.Contains("exam", on);
    }

    [Fact]
    public void Prompt_HasHeartAndKinds()
    {
        foreach (var english in new[] { false, true })
        {
            var text = All(LifePrompt.Journal(Digest(), Who, english));
            Assert.Contains(english ? "joy" : "فرح", text);
            Assert.Contains(english ? "worry" : "قلق عليه", text);
            Assert.Contains("music: 2", text);
            Assert.Contains("reminder: 1", text);
            Assert.Contains("\"entry\"", text);
        }
        var review = All(LifePrompt.Review(Digest(yesterday: "امبارح كان هادي"), Who, false));
        Assert.Contains("\"summary\"", review);
        Assert.Contains("\"ideas\"", review);
        Assert.Contains("امبارح كان هادي", All(LifePrompt.Journal(Digest(yesterday: "امبارح كان هادي"), Who, false)));
    }

    [Fact]
    public void Prompt_CatchUpSaysItIsYesterday()
    {
        var d = Digest() with { CatchUp = true };
        Assert.Contains("2026-12-10", All(LifePrompt.Journal(d, Who, true)));
        Assert.Contains(LifePrompt.CatchUpLine, All(LifePrompt.Journal(d, Who, true)));
        Assert.DoesNotContain(LifePrompt.CatchUpLine, All(LifePrompt.Journal(Digest(), Who, true)));
    }

    [Fact]
    public void Prompt_Note_NamesTheFeelingAndEvent()
    {
        var text = All(LifePrompt.Note(Feeling.Pride, "task.done", Who, english: false));
        Assert.Contains("فخر", text);
        Assert.Contains("task.done", text);
    }

    [Fact]
    public void Prompt_HasLast7Summaries()
    {
        var d = Digest() with { Last7 = ["ملخص يوم واحد", "ملخص يوم تاني"] };
        var text = All(LifePrompt.Journal(d, Who, false));
        Assert.Contains("ملخص يوم واحد", text);
        Assert.Contains("ملخص يوم تاني", text);
    }

    [Fact]
    public void Prompt_AsksFeelingAndWhy()
    {
        var text = All(LifePrompt.Journal(Digest(), Who, false));
        Assert.Contains("talked", text);   // the strongest mark of the day, named as the moment to write about
        Assert.Contains("how you felt about it and why", text);
        var none = Digest() with { Heart = [] };
        var plain = All(LifePrompt.Journal(none, Who, false));
        Assert.DoesNotContain("how you felt about it and why", plain);   // no event that day: nothing is invented
        Assert.Contains("do not invent", plain);
    }
}
