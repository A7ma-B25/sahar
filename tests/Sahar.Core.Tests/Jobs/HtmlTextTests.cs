using Sahar.Core.Jobs;

namespace Sahar.Core.Tests.Jobs;

public class HtmlTextTests
{
    [Fact]
    public void Script_Removed()
    {
        var t = HtmlText.From("<html><head><style>.a{color:red}</style><script type=\"x\">var s = '<b>no</b>';</script></head>" +
                              "<body>keep <SCRIPT>alert(1)</SCRIPT>this<noscript>enable js</noscript> text</body></html>");
        Assert.Equal("keep this text", t);
    }

    [Fact]
    public void Entities_Decoded_AfterStripping()
    {
        Assert.Equal("a & b <script> x", HtmlText.From("a &amp; b &lt;script&gt;&nbsp;x"));
    }

    [Fact]
    public void Blocks_Separate_Inline_Join()
    {
        Assert.Equal("one two", HtmlText.From("<p>one</p><p>two</p>"));
        Assert.Equal("word", HtmlText.From("<b>wo</b><i>rd</i>"));
    }

    [Fact]
    public void Comments_Dropped_Quotes_InAttributes_Handled()
    {
        Assert.Equal("a b", HtmlText.From("a<!-- hidden <p>x</p> --> <img alt=\"1 > 0\"> b"));
        Assert.Equal("1 < 2", HtmlText.From("1 < 2"));
    }

    [Fact]
    public void Unterminated_Script_DropsRest_AndIsLinear()
    {
        Assert.Equal("a", HtmlText.From("a<script>never closed"));
        var evil = string.Concat(Enumerable.Repeat("<script ", 200_000));
        Assert.Equal("", HtmlText.From(evil));
    }

    [Theory]
    [InlineData("<p hidden>سر</p>ظاهر")] [InlineData("<div aria-hidden=\"true\">سر<div>سر</div>سر</div>ظاهر")]
    [InlineData("<span style=\"Display : NONE\">سر</span>ظاهر")] [InlineData("<b style='visibility:hidden'>سر</b>ظاهر")]
    [InlineData("<i style=\"opacity:0\">سر</i>ظاهر")] [InlineData("<i style=\"font-size:0px\">سر</i>ظاهر")] [InlineData("<template>سر</template>ظاهر")]
    // attribute tricks
    [InlineData("<DIV HIDDEN>سر</dIv>ظاهر")] [InlineData("<div\n\thidden = ''\n>سر</div>ظاهر")] [InlineData("<div/hidden/>سر</div>ظاهر")]
    [InlineData("<div class='a>b' hidden>سر</div>ظاهر")] [InlineData("<div x' hidden>سر</div>ظاهر")] [InlineData("<div a=b='> <i hidden>سر</i></div>ظاهر")]
    [InlineData("<div title=it's hidden>سر</div>ظاهر")] [InlineData("<div =\"hidden\" hidden>سر</div>ظاهر")] [InlineData("<div style=display:none>سر</div>ظاهر")]
    [InlineData("<div style=\"color:red;display:none !important;\">سر</div>ظاهر")] [InlineData("<div style='display:/**/none'>سر</div>ظاهر")]
    [InlineData("<div style=\"display&#58;none\">سر</div>ظاهر")] [InlineData("<div aria-hidden=TRUE>سر</div>ظاهر")] [InlineData("<div style='opacity: 0.0'>سر</div>ظاهر")]
    [InlineData("<div style='opacity:0%'>سر</div>ظاهر")] [InlineData("<div style='font-size:.0em'>سر</div>ظاهر")] [InlineData("<x-box hidden>سر<x-boy>سر</x-boy>سر</x-box>ظاهر")]
    [InlineData("<div hidden/>سر</div>ظاهر")] [InlineData("<template><template></template>سر</template>ظاهر")]
    // the close is the real one
    [InlineData("<div hidden><!-- </div> -->سر</div>ظاهر")] [InlineData("<div hidden><p title='</div>'>سر</p></div>ظاهر")] [InlineData("<div hidden><script>'</div>'</script>سر</div>ظاهر")]
    [InlineData("<div hidden></divx>سر</div >ظاهر")] [InlineData("<!--><div hidden>-->سر</div>ظاهر")] [InlineData("<!-- a --!><div hidden>سر<!-- -->سر</div>ظاهر")]
    [InlineData("<textarea hidden><div>سر</textarea>ظاهر")] [InlineData("<script></scriptx>سر</script>ظاهر")] [InlineData("</ x='><div hidden>سر</div>ظاهر")]
    [InlineData("<svg><path style='opacity:0'/></svg><div hidden><svg><g/></svg>سر</div>ظاهر")]
    // p and li may have no close of their own
    [InlineData("<p hidden>سر<p>ظاهر")] [InlineData("<ul><li hidden>سر<li>ظاهر</ul>")] [InlineData("<p hidden>سر<p hidden>سر<p>ظاهر")] [InlineData("<li hidden>سر<ul><li>سر</li></ul>سر</li>ظاهر")]
    [InlineData("<p hidden>سر<p hidden>سر</p>ظاهر")] [InlineData("ظاهر<div hidden>سر<div>سر</div>سر")] [InlineData("ظاهر<div hidden>سر<b x='سر")]
    public void Hidden_Dropped(string html) => Assert.Equal("ظاهر", HtmlText.From(html));

    [Theory]
    [InlineData("<p class=\"hidden\">a</p>")] [InlineData("<p data-hidden=\"1\">a</p>")] [InlineData("<p style=\"opacity:0.9\">a</p>")]
    [InlineData("<p title=\"x hidden y\">a</p>")] [InlineData("<input hidden>a")] [InlineData("<p hidden=\"until-found\">a</p>")]
    [InlineData("<p aria-hidden=\"false\">a</p>")] [InlineData("<p aria-hidden>a</p>")] [InlineData("<p style=\"font-size:10px;opacity:.5\">a</p>")] [InlineData("<p style=\"overflow:hidden\">a</p>")]
    [InlineData("<p style=\"visibility:visible;display:block\">a</p>")] [InlineData("<p style=\"x-display:none\">a</p>")] [InlineData("<p style=\"font-size:0.8rem\">a</p>")] [InlineData("<p style=\"font-size:05px\">a</p>")]
    [InlineData("<hidden>a</hidden>")] [InlineData("</p hidden>a")] [InlineData("<!x hidden>a")] [InlineData("<?x hidden>a")] [InlineData("<svg><path hidden /></svg>a")]
    [InlineData("<p alt=hidden>a</p>")] [InlineData("<p hidden></p>a")] [InlineData("<p style>a</p>")] [InlineData("<p style=';:;/*'>a</p>")] [InlineData("<a href=x/hidden>a</a>")]
    public void Visible_Kept(string html) => Assert.Equal("a", HtmlText.From(html));

    [Fact] public void Hidden_InsideAWord_JoinsIt() => Assert.Equal("word", HtmlText.From("wo<span hidden>x</span>rd"));

    /// <summary>Soft hyphens and tag letters, written as they are or as entities; LRM/RLM stay, and a line break is still a space.</summary>
    [Fact]
    public void InvisibleLetters_Dropped() =>
        Assert.Equal("twelve hours\U0000200F x y", HtmlText.From("twel&shy;ve &#xE0041;\U0000200Bhours\U0000200F\rx\U00002028y"));

    [Theory]
    [InlineData("<div hidden>")] [InlineData("<p hidden>")] [InlineData("<li hidden>")] [InlineData("<p hidden><b a='>'>")] [InlineData("<template>")] [InlineData("<p hidden><ul>")]
    [InlineData("<div hidden></div>")] [InlineData("<b style='display:none")] [InlineData("<b style=';;/**/&amp;:' hidden><p hidden>")] [InlineData("<div hidden><script></scriptx>")] [InlineData("<div hidden><!--")]
    [InlineData("<!-->")] [InlineData("<p hidden x")] [InlineData("<script></scriptx")] [InlineData("--")] [InlineData("<!-- --")] [InlineData("<p style=/**/")] [InlineData("<p hidden></p")] [InlineData("<hr hidden>")]
    [InlineData("&#xE0041;")] [InlineData("&shy;")] [InlineData("<div hidden></div x='")] [InlineData("<b =")]
    public void Hidden_ManyOpen_IsFast(string part)
    {
        var html = "<body><p>ظاهر</p>" + string.Concat(Enumerable.Repeat(part, 5_000_000 / part.Length));
        var t = System.Diagnostics.Stopwatch.StartNew();
        Assert.StartsWith("ظاهر", HtmlText.From(html));
        Assert.True(t.Elapsed < TimeSpan.FromSeconds(2), $"HtmlText {t.Elapsed}");
        t.Restart();
        Assert.StartsWith("ظاهر", Sahar.Core.Mind.Learn.Readers.ArticleText.From(html).Text);
        Assert.True(t.Elapsed < TimeSpan.FromSeconds(2), $"ArticleText {t.Elapsed}");
    }

    /// <summary>The same for one tag of 5 MB.</summary>
    [Theory]
    [InlineData("<b style='display:none")] [InlineData("<b style='")] [InlineData("<b ")] [InlineData("<b style='/*")]
    public void OneHugeTag_IsFast(string open)
    {
        foreach (var filler in new[] { ";", "/**/", "&", "a ", "a=b ", "display:x;", "hidden=until-found " })
        {
            var html = "<p>ظاهر</p>" + open + string.Concat(Enumerable.Repeat(filler, 5_000_000 / filler.Length)) + "'>سر</b>";
            var t = System.Diagnostics.Stopwatch.StartNew();
            Assert.StartsWith("ظاهر", HtmlText.From(html));
            Assert.True(t.Elapsed < TimeSpan.FromSeconds(2), $"{filler} {t.Elapsed}");
        }
    }
}
