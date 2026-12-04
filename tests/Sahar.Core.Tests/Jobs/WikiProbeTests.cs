namespace Sahar.Core.Tests.Jobs;

/// <summary>0.32 Task A4: the rules of the probe itself (everywhere, no net).</summary>
public class WikiProbeTests
{
    [Fact]
    public void Fifteen_TwoShortQueriesEach()
    {
        Assert.Equal(15, WikiProbe.Questions.Count);
        var q = WikiProbe.Questions.SelectMany(x => x.Queries).ToList();
        Assert.Equal(30, q.Distinct().Count());
        Assert.All(q, s => Assert.True(s.Split(' ').Length <= 6));
        Assert.All(WikiProbe.Questions, x => { Assert.Equal(2, x.Queries.Count); Assert.Equal(4, x.Topic.Distinct().Count()); Assert.NotEmpty(x.Answer); });
    }

    [Fact]
    public void Useful_NeedsWordsAndASentence()
    {
        Assert.True(WikiProbe.Useful("the moon moves around the earth every month", ["moon", "earth"]));
        Assert.False(WikiProbe.Useful("moon earth", ["moon", "earth"]));
        Assert.False(WikiProbe.Useful("the moon is a big stone in the sky", ["moon", "earth"]));
        Assert.False(WikiProbe.Useful("moon\nearth\none\ntwo\nthree\nfour\nfive", ["moon", "earth"]));   // a list is not a sentence
    }

    /// <summary>A word counts where a word starts, so the gate does not pass on «disease» for «sea» or «excellent» for «cell».</summary>
    [Theory]
    [InlineData("evaporation is fast", "evaporat", true)] [InlineData("a rare disease", "sea", false)] [InlineData("an excellent idea", "cell", false)]
    [InlineData("تزيد الملوحة هنا", "ملوحه", true)] [InlineData("وبالأيوبيين والقلعة", "ايوبي", true)] [InlineData("المسافة للقمر", "قمر", true)]
    [InlineData("السؤال التالي", "الي", false)] [InlineData("تعلّم آلي", "الي", true)] [InlineData("٣٨٤ ألف", "384", true)] [InlineData("1384", "384", false)]
    public void Has_FromAWordsStart(string text, string word, bool has) => Assert.Equal(has, WikiProbe.Has(text, word));

    [Fact]
    public void Turn_OneOfEach_NoRepeats_AtMostEight()
    {
        Assert.Equal(["a", "x", "b", "y", "c"], WikiProbe.Turn(["a", "b", "c"], ["x", "y", "a"]));
        Assert.Equal(8, WikiProbe.Turn([.. "abcdefgh".Select(c => c.ToString())], [.. "ijklmnop".Select(c => c.ToString())]).Count);
    }

    [Fact]
    public void Pass_Is12Of15_Both()
    {
        Assert.True(WikiProbe.Passed(12, 12));
        Assert.False(WikiProbe.Passed(11, 15));
        Assert.False(WikiProbe.Passed(15, 11));
    }
}
