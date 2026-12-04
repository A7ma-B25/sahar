using System.Diagnostics;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Learn.Readers;

namespace Sahar.Core.Tests.Jobs;

/// <summary>0.32 Task A3: a Wikipedia page's text without its footnote and edit marks (a mark inside a sentence would fail a true quote).</summary>
public class WikiTextTests
{
    [Theory]
    [InlineData("بنيت القلعة[12] سنة 1230[13].", "بنيت القلعة سنة 1230.")]
    [InlineData("بنيت القلعة[١٢] سنة 1230[أ].", "بنيت القلعة سنة 1230.")]
    [InlineData("التاريخ[عدل]\nبنيت[عدل المصدر] هنا[بحاجة لمصدر].", "التاريخ\nبنيت هنا.")]
    [InlineData("History[edit]\nIt is salty.[citation needed]", "History\nIt is salty.")]
    [InlineData("one[note 3] two[1][2] three", "one two three")]
    [InlineData("array[index] stays", "array[index] stays")]
    [InlineData("[kept] [a] [12 men] [note x] [editor] [1", "[kept] [a] [12 men] [note x] [editor] [1")]
    [InlineData("[[12]]", "[]")]
    [InlineData("", "")]
    public void Clean(string from, string to) => Assert.Equal(to, WikiText.Clean(from));

    [Theory] [InlineData("[")] [InlineData("[1")] [InlineData("[note ")] [InlineData("[عدل ")]
    public void ManyOpenBrackets_StaysFast(string open)
    {
        var s = string.Concat(Enumerable.Repeat(open, 500_000 / open.Length));
        var clock = Stopwatch.StartNew();
        Assert.Equal(s, WikiText.Clean(s));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(1));
    }

    [Fact]
    public void QuoteAcrossAMark_IsFound() =>
        Assert.Equal(SourceCheck.Verified, QuoteCheck.Check("the castle was built in the year 1230 by", WikiText.Clean("the castle was built[4] in the year 1230[5] by him")));

    /// <summary>The marks as Wikipedia writes them, through her own article reader.</summary>
    [Fact]
    public void ARealMark_InARealPage()
    {
        var html = "<main><div class=\"mw-heading\"><h2>History</h2><span class=\"mw-editsection\"><span>[</span><a href=\"#\">edit</a><span>]</span></span></div>"
            + "<p>The castle was built<sup class=\"reference\"><a href=\"#\"><span class=\"cite-bracket\">[</span>4<span class=\"cite-bracket\">]</span></a></sup> in the year 1230"
            + "<sup>[<i><a href=\"#\">citation needed</a></i>]</sup> by the king of the old city on the hill.</p></main>";
        var text = WikiText.Clean(ArticleText.From(html).Text);
        Assert.DoesNotContain("[", text);
        Assert.Contains("The castle was built in the year 1230 by the king of the old city on the hill.", text);
    }
}
