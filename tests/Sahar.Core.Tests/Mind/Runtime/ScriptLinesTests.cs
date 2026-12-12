using Sahar.Core.Mind.Life;
using Sahar.Core.Mind.Runtime;

namespace Sahar.Core.Tests.Mind.Runtime;

/// <summary>CI's fake model's script: her diary page takes as many parts as her heart's marks call for (after 23:00 she is
/// sleepy, a mark, one more part), so the page and review lines answer by the schema asked and never take a chat line.</summary>
public class ScriptLinesTests
{
    [Fact]
    public void DiaryLines_AnswerTheirOwnAsks_NeverAChatLine()
    {
        var s = new ScriptLines(["#journal {\"entry\":\"P\"}", "#review {\"summary\":\"R\"}", "C1", "C2"]);
        Assert.Equal("{\"entry\":\"P\"}", s.Next(LifePrompt.JournalSchema));
        Assert.Equal("{\"entry\":\"P\"}", s.Next(LifePrompt.JournalSchema));   // a second part: the last page line again
        Assert.Equal("{\"summary\":\"R\"}", s.Next(LifePrompt.ReviewSchema));
        Assert.Equal("C1", s.Next(null));
        Assert.Equal("C2", s.Next("{\"type\":\"object\"}"));
        Assert.Equal("C2", s.Next(null));   // the last line answers again, as before
    }

    [Fact]
    public void Untagged_StaysInOrder_ForEveryAsk()
    {
        var s = new ScriptLines(["A", "B"]);
        Assert.Equal("A", s.Next(LifePrompt.JournalSchema));
        Assert.Equal("B", s.Next(LifePrompt.ReviewSchema));
        Assert.Null(new ScriptLines([]).Next(null));
    }
}
