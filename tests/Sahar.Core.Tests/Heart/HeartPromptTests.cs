using Sahar.Core.Mind;
using Sahar.Core.Mind.Turn;

namespace Sahar.Core.Tests.Heart;

/// <summary>0.22 heart §6: her feelings reach the local brain's moment; the heart proposes the initiative topic.</summary>
public sealed class HeartPromptTests
{
    [Fact]
    public void Initiative_CarriesTheHeartsTopic_ChatDoesNot()
    {
        var s = new Situation("10:00", "mon", Feelings: "فضول 0.5 · مزاج: عادية وهادية · بدها: فضول", Topic: "سؤال صغير عنه أو عن شغله");
        var msgs = PromptBuilder.Build("P", [], "", s, "initiative", null);
        var user = msgs[^1].Content;
        Assert.Contains("قلبك بيقترح: سؤال صغير عنه أو عن شغله", user);
        Assert.Contains("فضول 0.5", user);   // the moment's feelings line
        Assert.DoesNotContain("\"mood\"", user);
        var chat = PromptBuilder.Build("P", [], "", s with { Topic = null }, "chat", "شلونك؟")[^1].Content;
        Assert.DoesNotContain("قلبك بيقترح", chat);
        Assert.DoesNotContain("قلبك بيقترح", PromptBuilder.Build("P", [], "", new Situation("10:00", "mon"), "initiative", null)[^1].Content);
    }

    [Fact]
    public void Online_NeverGetsHerFeelings()
    {
        var s = new Situation("10:00", "mon", Feelings: "حزن 0.4", Topic: "x");
        Assert.Equal("الوقت 10:00، mon", Sahar.Core.Mind.Online.OnlinePolicy.Moment(s));
    }
}
