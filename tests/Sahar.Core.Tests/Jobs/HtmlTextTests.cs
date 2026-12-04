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
    [InlineData("<p hidden>سر</p>ظاهر")] 
    [InlineData("<span style=\"Display : NONE\">سر</span>ظاهر")] [InlineData("<b style='visibility:hidden'>سر</b>ظاهر")]
    [InlineData("<i style=\"font-size:0px\">سر</i>ظاهر")] [InlineData("<template>سر</template>ظاهر")]
    // attribute tricks
    [InlineData("<DIV HIDDEN>سر</dIv>ظاهر")] [InlineData("<div\n\thidden = ''\n>سر</div>ظاهر")] [InlineData("<div/hidden/>سر</div>ظاهر")]
    [InlineData("<div class='a>b' hidden>سر</div>ظاهر")] [InlineData("<div x' hidden>سر</div>ظاهر")] [InlineData("<div a=b='> <i hidden>سر</i></div>ظاهر")]
    [InlineData("<div title=it's hidden>سر</div>ظاهر")] [InlineData("<div =\"hidden\" hidden>سر</div>ظاهر")] [InlineData("<div style=display:none>سر</div>ظاهر")]
    [InlineData("<div style=\"color:red;display:none !important;\">سر</div>ظاهر")] [InlineData("<div style='display:/**/none'>سر</div>ظاهر")]
    [InlineData("<div style=\"display&#58;none\">سر</div>ظاهر")] 
    [InlineData("<div style='font-size:.0em'>سر</div>ظاهر")] [InlineData("<x-box hidden>سر<x-boy>سر</x-boy>سر</x-box>ظاهر")]
    [InlineData("<div hidden/>سر</div>ظاهر")] [InlineData("<template><template></template>سر</template>ظاهر")]
    // the close is the real one
    [InlineData("<div hidden><!-- </div> -->سر</div>ظاهر")] [InlineData("<div hidden><p title='</div>'>سر</p></div>ظاهر")] [InlineData("<div hidden><script>'</div>'</script>سر</div>ظاهر")]
    [InlineData("<div hidden></divx>سر</div >ظاهر")] [InlineData("<!--><div hidden>-->سر</div>ظاهر")] [InlineData("<!-- a --!><div hidden>سر<!-- -->سر</div>ظاهر")]
    [InlineData("<textarea hidden><div>سر</textarea>ظاهر")] [InlineData("<script></scriptx>سر</script>ظاهر")] [InlineData("</ x='><div hidden>سر</div>ظاهر")]
    [InlineData("<svg><path style='display:none'/></svg><div hidden><svg><g/></svg>سر</div>ظاهر")]
    // p and li may have no close of their own
    [InlineData("<p hidden>سر<p>ظاهر")] [InlineData("<ul><li hidden>سر<li>ظاهر</ul>")] [InlineData("<p hidden>سر<p hidden>سر<p>ظاهر")] [InlineData("<li hidden>سر<ul><li>سر</li></ul>سر</li>ظاهر")]
    [InlineData("<p hidden>سر<p hidden>سر</p>ظاهر")] 
    // a close that does not count, or is the parent's; the first style attribute, the last rule in it
    [InlineData("<div hidden><table><tr><td></div>سر</td></tr></table></div>ظاهر")]
    [InlineData("<b><p hidden></b>سر</p>ظاهر")]
    [InlineData("<p hidden><button></p>سر</button></p>ظاهر")]
    [InlineData("<div><section hidden>سر</div>ظاهر")]
    [InlineData("<table><tr hidden><td>سر<tr><td>ظاهر</table>")]
    [InlineData("<dl><dt hidden>سر<dd>ظاهر</dl>")]
    [InlineData("<td style=\"display:none\">سر<td>ظاهر")]
    [InlineData("<div style=\"display:none !important;display:block\">سر</div>ظاهر")]
    [InlineData("<div style=\"display:block;display:none\">سر</div>ظاهر")]
    [InlineData("<div style=\"display:none;display:\">سر</div>ظاهر")]
    [InlineData("<div style=\"display:none\" style=\"display:block\">سر</div>ظاهر")]
    [InlineData("<template shadowrootmode=x>سر</template>ظاهر")]
    [InlineData("<div hidden id=\"S:1\" style=\"display:none\">سر</div>ظاهر")]
    [InlineData("<div hidden id=\"s:1\">سر</div>ظاهر")]
    [InlineData("<div hidden id=\"x\" id=\"S:1\">سر</div>ظاهر")]
    [InlineData("<div style=\"visibility:visible;visibility:hidden\">سر</div>ظاهر")]
    [InlineData("<li hidden><ul></li>سر</ul></li>ظاهر")]
    [InlineData("<div hidden>سر<p>سر</div>ظاهر")]
    [InlineData("<div hidden>سر<b>سر</div>ظاهر")]
    [InlineData("<p hidden>سر<div>ظاهر</div>")]
    [InlineData("<div hidden>سر<div hidden>سر</div>سر</div>ظاهر")]
    [InlineData("<b hidden>سر<p>سر</b></p>ظاهر")]
    [InlineData("<div hidden></span></p></table>سر</div>ظاهر")]
    public void Hidden_Dropped(string html) => Assert.Equal("ظاهر", HtmlText.From(html));

    [Theory]
    [InlineData("<p class=\"hidden\">a</p>")] [InlineData("<p data-hidden=\"1\">a</p>")] [InlineData("<p style=\"opacity:0.9\">a</p>")]
    [InlineData("<p title=\"x hidden y\">a</p>")] [InlineData("<input hidden>a")] [InlineData("<p hidden=\"until-found\">a</p>")]
    [InlineData("<p aria-hidden=\"false\">a</p>")] [InlineData("<p aria-hidden>a</p>")] [InlineData("<p style=\"font-size:10px;opacity:.5\">a</p>")] [InlineData("<p style=\"overflow:hidden\">a</p>")]
    [InlineData("<p style=\"visibility:visible;display:block\">a</p>")] [InlineData("<p style=\"x-display:none\">a</p>")] [InlineData("<p style=\"font-size:0.8rem\">a</p>")] [InlineData("<p style=\"font-size:05px\">a</p>")]
    [InlineData("<hidden>a</hidden>")] [InlineData("</p hidden>a")] [InlineData("<!x hidden>a")] [InlineData("<?x hidden>a")] [InlineData("<svg><path hidden /></svg>a")]
    [InlineData("<p alt=hidden>a</p>")] [InlineData("<p hidden></p>a")] [InlineData("<p style>a</p>")] [InlineData("<p style=';:;/*'>a</p>")] [InlineData("<a href=x/hidden>a</a>")]
    public void Visible_Kept(string html) => Assert.Equal("a", HtmlText.From(html));

    /// <summary>0.32 review: what he can see on real pages. Losing it is worse than keeping a hidden word; an element nobody closed never takes the rest of the page.</summary>
    public static TheoryData<string, string> Real => new()
    {
        { "<i class=\"fa\" aria-hidden=\"true\"/> Price 100<p>para</p>", "Price 100 para" },
        { "<i class=\"fa\" hidden/> Price 100<p>para</p>", "Price 100 para" },
        { "<div><span hidden> Price 100</div><p>para</p>", "Price 100 para" },
        { "<td style=\"display:none\">id<td>Phone", "Phone" },
        { "<table><tr><td style=\"display:none\">id<td>Phone<tr><td>Laptop</table><p>after", "Phone Laptop after" },
        { "<table><tr><th hidden>id<th>Name<tbody><tr hidden><td>x<tr><td>Phone</table>after", "Name Phone after" },
        { "<p hidden>x<div>visible", "visible" },
        { "<p hidden>x<h2>visible</h2>more", "visible more" },
        { "<p hidden><b>x<ul><li>visible</ul>", "visible" },
        { "<p hidden>x<hr>visible", "visible" },
        { "<ul><li hidden>x</ul>visible", "visible" },
        { "<ul><li hidden>x<ol><li>y</ol><li>visible</ul>after", "visible after" },
        { "<dl><dt hidden>a<dd>visible</dl><p>after", "visible after" },
        { "<div hidden>one<p>two</p>", "one two" },
        { "a<section><div hidden>x</section>visible", "a visible" },
        { "<body><div hidden>a<p>visible</p></body></html>", "a visible" },
        { "<main><div hidden>a<p>visible</p></main>", "a visible" },
        { "a<div hidden>b<div>c</div>d", "a b c d" },
        { "a<span hidden>b<em>c", "abc" },
        { "a<template> b", "a b" },
        { "a <title hidden> b", "a b" },
        { "<span aria-hidden=\"true\">$</span>100", "$100" },
        { "<div aria-hidden=TRUE>a</div>b", "a b" },
        { "<div style=\"opacity:0\">a</div>", "a" },
        { "<div style='opacity:0%'>a</div>", "a" },
        { "<body style=\"opacity:0\"><p>a</p></body>", "a" },
        { "<html hidden><body style=\"display:none\"><main hidden><p>a</p></main></body></html>", "a" },
        { "<HTML style=\"visibility:hidden\"><p>a</p>", "a" },
        { "<div hidden id=\"S:0\"><p>a</p></div>", "a" },
        { "<div id=S:1f hidden>a<i hidden>x</i></div>", "a" },
        { "<my-card><template shadowrootmode=\"open\"><p>a</p></template></my-card>", "a" },
        { "<template SHADOWROOTMODE=closed>a</template>", "a" },
        { "<div style=\"display:none;display:block\">a</div>", "a" },
        { "<div style=\"visibility:hidden; VISIBILITY : visible\">a</div>", "a" },
        { "<div style=\"font-size:0;font-size:14px\">a</div>", "a" },
        { "<div style=\"color:red\" style=\"display:none\">a</div>", "a" },
        { "<div style=\"display:none!important;display:block!important\">a</div>", "a" },
        { "<div hidden=until-found hidden>a</div>", "a" },
        { "</p><p hidden>x</p></div></li>a", "a" },
        { "<table><tr><td>a</div><td>b</table>c", "a b c" },
    };

    [Theory] [MemberData(nameof(Real))]
    public void RealPages_AreKept(string html, string want) => Assert.Equal(want, HtmlText.From(html));

    [Theory]
    [InlineData("<select><option hidden>Pick<option>a</select><p>after", "a after")] [InlineData("<select><optgroup hidden><option>x<optgroup><option>a</select>after", "a after")]
    [InlineData("<textarea hidden>a", "a")] [InlineData("a<svg><title/></svg><div hidden>x</div> b<svg><title>c</title></svg> d", "a b c d")]
    public void RealPages_AreKept_HereOnly(string html, string want) => Assert.Equal(want, HtmlText.From(html));

    [Fact] public void Hidden_InsideAWord_JoinsIt() => Assert.Equal("word", HtmlText.From("wo<span hidden>x</span>rd"));

    /// <summary>Soft hyphens and tag letters, written as they are or as entities; LRM/RLM stay, and a line break is still a space.</summary>
    [Fact]
    public void InvisibleLetters_Dropped() =>
        Assert.Equal("twelve hours\U0000200F x y", HtmlText.From("twel&shy;ve &#xE0041;\U0000200Bhours\U0000200F\rx\U00002028y"));

    [Theory]
    [InlineData("<div hidden>")] [InlineData("<p hidden>")] [InlineData("<li hidden>")] [InlineData("<p hidden><b a='>'>")] [InlineData("<template>")] [InlineData("<p hidden><ul>")]
    [InlineData("<div hidden></div>")] [InlineData("<b style='display:none")] [InlineData("<b style=';;/**/&amp;:' hidden><p hidden>")] [InlineData("<div hidden><script></scriptx>")] [InlineData("<div hidden><!--")]
    [InlineData("<!-->")] [InlineData("<p hidden x")] [InlineData("<script></scriptx")] [InlineData("--")] [InlineData("<!-- --")] [InlineData("<p style=/**/")] [InlineData("<p hidden></p")] [InlineData("<hr hidden>")]
    [InlineData("<td hidden>")] [InlineData("<tr hidden><td>")] [InlineData("<option hidden>")] [InlineData("<span hidden>")] [InlineData("<i hidden/>")] [InlineData("<section hidden>")] [InlineData("<b hidden><div hidden>")] [InlineData("<b><hr>")]
    [InlineData("<div hidden></p>")] [InlineData("<b hidden><p></b>")] [InlineData("<span hidden><div></span>")] [InlineData("<table hidden><td></div>")] [InlineData("<p hidden><button>")] [InlineData("<title hidden>")] [InlineData("<textarea hidden><title>")] [InlineData("<ul><li hidden>")] [InlineData("<div hidden id='S:1'>")]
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

    /// <summary>Half open and half closed, so that every close has the whole pile in front of it; and a new name in every tag.</summary>
    [Theory]
    [InlineData("<div hidden>", "</div>")] [InlineData("<div hidden>", "</span>")] [InlineData("<b hidden><p>", "</b>")] [InlineData("<b hidden>", "<hr>")] [InlineData("<span hidden>", "</div>")] [InlineData("<b hidden>", "</b><p>")] [InlineData("<section><li hidden>", "</ul></section>")]
    [InlineData("<x{0} hidden>", "</x{0}>")] [InlineData("<b hidden>", "<td><tr>")]
    public void Hidden_OpenThenClose_IsFast(string open, string close)
    {
        var n = 5_000_000 / (open.Length + close.Length + (open.Contains("{0}") ? 12 : 0));
        string All(string one) => one.Contains("{0}") ? string.Concat(Enumerable.Range(0, n).Select(i => one.Replace("{0}", i.ToString()))) : string.Concat(Enumerable.Repeat(one, n));
        var html = "<p>ظاهر</p>" + All(open) + All(close);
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
