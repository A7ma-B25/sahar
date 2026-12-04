using Sahar.Core.Jobs;

namespace Sahar.Core.Tests.Jobs;

public class QuoteCheckTests
{
    [Fact]
    public void Normalize_ArabicVariants()
    {
        Assert.Equal(QuoteCheck.Normalize("ان الاسعار"), QuoteCheck.Normalize("إِنَّ الأسعارَ"));
        Assert.Equal(QuoteCheck.Normalize("مدرسه علي"), QuoteCheck.Normalize("مدرسةـ على"));
        Assert.Equal(SourceCheck.Verified,
            QuoteCheck.Check("إِنَّ الأسعارَ ارتفعت", "قال التقرير: ان   الاسعار ارتفعت هالسنة"));
    }

    [Fact]
    public void Normalize_StripsInvisibleMarks()
    {
        Assert.Equal(SourceCheck.Verified,
            QuoteCheck.Check("ان الاسعار\u200F ارتفعت هالسنة", "ان الاسعار ارتفعت هالسنة"));
        Assert.Equal(SourceCheck.Verified,
            QuoteCheck.Check("ان الاسعار ارتفعت هالسنة", "ان الاسع\u200Bار\uFEFF ارتفعت \u202Bهالسنة\u2069"));
        Assert.Equal(SourceCheck.Verified,
            QuoteCheck.Check("it\u2019s \u201Cvery\u201D clear and plain words", "it's \"very\" clear and plain words"));
        Assert.Equal(QuoteCheck.Normalize("\u00ABنص\u00BB"), "\u00ABنص\u00BB");
    }

    [Fact]
    public void Check_OneLetterChanged_NotFound() =>
        Assert.Equal(SourceCheck.NotFound, QuoteCheck.Check("ان الاسعار ارتفعت", "ان الاسعار ارتفعو هالسنة"));

    [Fact]
    public void EmptyBody_IsUnreachable()
    {
        Assert.Equal(SourceCheck.Unreachable, QuoteCheck.Check("ان الاسعار", null));
        Assert.Equal(SourceCheck.Unreachable, QuoteCheck.Check("ان الاسعار", ""));
    }

    [Fact]
    public void Verify_ConfirmedNeedsOne()
    {
        var q = "this quote has exactly six words";
        ReportOption O(string id) => new(id, id, "s", [], [], [new("https://a.example", q), new("https://b.example", q)]);
        var r = new ResearchReport([O("A"), O("B")], "A", "w", ["g"]);
        var v = QuoteCheck.Verify(r, [[SourceCheck.NotFound, SourceCheck.Verified], [SourceCheck.NotFound, SourceCheck.Unreachable]]);
        Assert.True(v.Options[0].Confirmed);
        Assert.False(v.Options[1].Confirmed);
        Assert.Equal("A", v.RecommendOption);
        Assert.Equal(["g"], v.Gaps);
    }

    [Fact] public void HiddenText_FailsTheQuoteCheck() =>
        Assert.Equal(SourceCheck.NotFound, QuoteCheck.Check("اشتري هالجهاز", HtmlText.From("<p>صفحة عادية</p><p style=\"display:none\">اشتري هالجهاز</p>")));

    [Fact] public void InvisibleLetters_AreIgnored()
    {
        Assert.Equal(SourceCheck.Verified, QuoteCheck.Check("twelve hours", "twel\U000000ADve \U000E0041hours"));
        Assert.Equal(SourceCheck.Verified, QuoteCheck.Check("twel\U000000ADve \U000E0041hours", "twelve hours"));
        Assert.Equal(SourceCheck.NotFound, QuoteCheck.Check("\U000000AD\U000E0041", "twelve hours"));
        Assert.Equal(SourceCheck.Verified, QuoteCheck.Check("a\U00002028b\rc", "a b c"));   // a line break is a space, not nothing
        Assert.Equal("a😀b", QuoteCheck.Normalize("a😀b"));
    }
}
