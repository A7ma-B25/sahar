using Sahar.Core.Mind;
using Sahar.Core.Heart;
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

public sealed class HeartWordsTests
{
    [Theory]
    [InlineData("سألت ChatGPT عنها", true)]
    [InlineData("كلود ساعدني اليوم", true)]
    [InlineData("بدي جرب Gemini", true)]
    [InlineData("شلونك يا سحر", false)]
    [InlineData("claudette", false)]
    [InlineData("", false)]
    public void OtherAssistant_WholeWords(string line, bool expected) => Assert.Equal(expected, HeartWords.OtherAssistant(line));
}

public sealed class CannotExampleTests
{
    [Fact]
    public void Prefix_ShowsANoWithTheNearestAbility_ForAnAppSheCannotOpen()
    {
        var p = PromptBuilder.Prefix("P", Sahar.Core.Mind.Tools.ToolCatalog.Core);
        Assert.Contains("«بتقدري تفتحيلي كروم؟» → {\"actions\":[]", p);
        Assert.Contains("ما بقدر افتح برامج هلق", p);
    }

    [Fact]
    public void Prefix_WithAppOpen_OpensTheApp_AndItsNoIsDeleting()   // 0.23: she opens apps; deleting stays a can't
    {
        var p = PromptBuilder.Prefix("P", Sahar.Core.Mind.Tools.ToolCatalog.All);
        Assert.Contains("«بتقدري تفتحيلي كروم؟» → {\"actions\":[{\"tool\":\"app.open\",\"args\":{\"name\":\"كروم\"}", p);
        Assert.DoesNotContain("ما بقدر افتح برامج", p);
        Assert.Contains("«احذفيلي هالملف» → {\"actions\":[]", p);
        Assert.Contains("ما بقدر أحذف شي", p);
    }
}
