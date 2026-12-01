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
}
