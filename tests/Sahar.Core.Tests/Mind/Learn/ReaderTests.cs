using System.IO.Compression;
using System.Text;
using Sahar.Core.Mind.Learn;
using Sahar.Core.Mind.Learn.Readers;

namespace Sahar.Core.Tests.Mind.Learn;

/// <summary>0.28 Task 4: what she is given, as clean text — or a plain reason why not.</summary>
public sealed class ReaderTests
{
    private const string Article = """
        <html><head><title>مقال &amp; تجربة</title><style>.x{}</style></head><body>
        <header>القائمة الرئيسية</header><nav><ul><li>رابط</li></ul></nav>
        <main><article><h1>العنوان</h1><p>أول <b>فقرة</b> فيها كلام كتير عن القهوة وكيف بتنعمل بالبيت على نار هادية.</p>
        <p>تاني فقرة فيها كلام تاني عن الهيل والبن، وكيف بتختار البن المنيح من السوق بدون ما تنغش.</p>
        <form><input value="بريدك"><p>اشترك</p></form></article></main>
        <script>var s = "<p>سكريبت</p>";</script><footer>حقوق</footer></body></html>
        """;

    [Fact]
    public void Html_KeepsArticle()
    {
        var r = ArticleText.From(Article);
        Assert.Equal("مقال & تجربة", r.Title);
        Assert.Contains("أول فقرة فيها كلام", r.Text);
        Assert.Contains("تاني فقرة", r.Text);
        Assert.Contains("\n\n", r.Text);   // paragraphs stay apart
    }

    [Fact]
    public void Html_DropsScripts()
    {
        var t = ArticleText.From(Article).Text;
        foreach (var gone in new[] { "سكريبت", "القائمة", "رابط", "حقوق", "اشترك", ".x{}", "<" }) Assert.DoesNotContain(gone, t);
    }

    [Fact]
    public void Html_AFormAroundThePage_IsRead()
    {
        var body = string.Concat(Enumerable.Repeat("<p>فقرة عن القهوة والهيل والبن المنيح.</p>", 80));
        var t = ArticleText.From($"<body><form action=\"p.aspx\"><label>اسمك</label><div>{body}</div></form></body>").Text;
        Assert.Contains("فقرة عن القهوة", t);
        Assert.DoesNotContain("اسمك", t);
    }

    [Theory]
    [InlineData("ERROR: [youtube] x: Unable to download API page: <urlopen error [Errno 11001] getaddrinfo failed>", true)]
    [InlineData("ERROR: Read timed out.", true)]
    [InlineData("ERROR: [youtube] x: Video unavailable", false)]
    [InlineData("", false)]
    public void YouTube_NoNet_IsNotTheVideosFault(string errors, bool offline) => Assert.Equal(offline, YtDlpText.Offline(errors));

    /// <summary>0.32: 5 MB of open tags (the first two may never close) is read in one pass (under 1 s here, 3 s on a busy runner; the old way took minutes).</summary>
    [Theory] [InlineData("<form>")] [InlineData("<nav>")] [InlineData("<article>")] [InlineData("<form><p>")] [InlineData("<FORM a='>'>")] [InlineData("<form")]
    [InlineData("<form><<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<<")] [InlineData("<form><p></form><form>")]
    [InlineData("<form><form x ")] [InlineData("<form></form>")] [InlineData("<form><article>")]
    public void Html_ManyOpenForms_IsFast(string tag)
    {
        var html = "<body><p>نص ظاهر</p>" + string.Concat(Enumerable.Repeat(tag, Flood / tag.Length));
        var t = System.Diagnostics.Stopwatch.StartNew();
        Assert.Contains("نص ظاهر", ArticleText.From(html).Text);
        Assert.True(t.Elapsed < TimeSpan.FromSeconds(10), $"{t.Elapsed}");
    }

    private const int Flood = 5_000_000;

    [Fact]
    public void Html_AFormOnlyLittle_IsNotRead()
    {
        static string Form(int n) => "<body><p>قبل</p><form>" + new string('x', n) + "</form><p>بعد</p>";
        foreach (var n in new[] { 1, 1985, 1992 }) Assert.Equal("قبل\n\nبعد", ArticleText.From(Form(n)).Text);
        foreach (var n in new[] { 1993, 1994, 2100 }) Assert.Contains("xxx", ArticleText.From(Form(n)).Text);   // SmallForm counts the close too
    }

    [Fact]
    public void Html_NoArticle_TakesTheBody()
    {
        var t = ArticleText.From("<body><div>سطر أول</div><nav>قائمة</nav><div>سطر تاني</div></body>").Text;
        Assert.Equal("سطر أول\n\nسطر تاني", t);
    }

    [Theory]
    [InlineData("")]
    [InlineData("<")]
    [InlineData("<article><p>نص")]
    [InlineData("<script>ما بيسكّر")]
    [InlineData("<nav><nav></nav>لسا جوا</nav>برا")]
    public void Html_Broken_NeverThrows(string html) => Assert.NotNull(ArticleText.From(html).Text);

    [Fact]
    public void Html_NestedDropped() => Assert.Equal("برا", ArticleText.From("<nav><nav>أ</nav>لسا جوا</nav>برا").Text);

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
    public void Hidden_Dropped(string html)
    {
        var t = ArticleText.From("<body>" + html).Text;
        Assert.DoesNotContain("سر", t);
        Assert.Contains("ظاهر", t);
    }

    [Theory] [MemberData(nameof(Sahar.Core.Tests.Jobs.HtmlTextTests.Real), MemberType = typeof(Sahar.Core.Tests.Jobs.HtmlTextTests))]
    [InlineData("<select><option hidden>Pick<option>a</select><p>after", "after")]
    public void RealPages_AreKept(string html, string want) =>
        Assert.Equal(want, string.Join(' ', ArticleText.From(html).Text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)));

    [Fact]
    public void Hidden_AnArticleHeCannotSee_IsNotTheArticle()
    {
        var secret = string.Concat(Enumerable.Repeat("<p>كلام مخفي طويل كتير.</p>", 40));
        Assert.Equal("ظاهر", ArticleText.From($"<body><article hidden>{secret}</article><p>ظاهر</p></body>").Text);
    }

    [Fact]
    public void InvisibleLetters_Dropped()
    {
        var r = ArticleText.From("<head><title>a&#x200B;b</title></head><p>twel&shy;ve &#xE0041;hours</p><p>x</p>");
        Assert.Equal("twelve hours\n\nx", r.Text);
        Assert.Equal("ab", r.Title);
    }

    [Fact]
    public void Arabic_FoldsPresentationForms()
    {
        Assert.Equal("سلام", ArabicFix.Fold("\uFEB3\uFEFC\uFEE1"));        // seen, lam-alef ligature, meem
        Assert.Equal("الله", ArabicFix.Fold("\uFDF2"));
        Assert.Equal("abc 123 عادي", ArabicFix.Fold("abc 123 عادي"));
        Assert.Equal("محمد", ArabicFix.Fold("محـــمد"));                     // tatweel
    }

    private const string Good = "هذا الكتاب من أفضل الكتب التي قرأتها في السنة الماضية، لأن الكاتب لا يكرر نفسه على الإطلاق في كل فصل من الفصول.";

    private static string Backwards(string s) => new([.. s.Reverse()]);

    [Fact]
    public void Pdf_ReversedArabicDetected()
    {
        Assert.False(ArabicFix.Reversed(Good));
        Assert.True(ArabicFix.Reversed(Backwards(Good)));
        Assert.False(ArabicFix.Reversed("This is plain English text of the book and nothing else in it."));
        Assert.False(ArabicFix.Reversed(""));
        Assert.Equal(Good, ArabicFix.Straighten(Backwards(Good)));
    }

    [Fact]
    public void Arabic_Straighten_KeepsNumbersAndLatin()
    {
        // what a PDF drew, read from its left edge: the Arabic is backwards, the number and the Latin word are not
        var drawn = Backwards("نسخة X من سنة Y في السوق").Replace("X", "Windows").Replace("Y", "2024");
        Assert.Equal("نسخة Windows من سنة 2024 في السوق", ArabicFix.Straighten(drawn));
    }

    [Fact]
    public void Pdf_Reversed_IsFixed()
    {
        var r = PdfPages.Judge([Backwards(Good), Backwards(Good)]);
        Assert.Equal(ReadCode.Ok, r.Code);
        Assert.Equal(Good, r.Pieces[0].Text);
        Assert.Equal("صفحة 2", r.Pieces[1].Place);
    }

    [Fact]
    public void Pdf_ScannedDetected()
    {
        Assert.Equal(ReadCode.Scanned, PdfPages.Judge(["", "  12 ", "ص"]).Code);
        Assert.Equal(ReadCode.Ok, PdfPages.Judge([Good, "", Good]).Code);   // a blank page inside a real book
        Assert.Equal(ReadCode.Empty, PdfPages.Judge([]).Code);
    }

    [Fact]
    public void Pdf_TooManyPages() => Assert.Equal(ReadCode.TooBig, PdfPages.Judge([.. Enumerable.Repeat(Good, PdfPages.MaxPages + 1)]).Code);

    private static byte[] Docx(string xml, string entry = "word/document.xml")
    {
        using var ms = new MemoryStream();
        using (var z = new ZipArchive(ms, ZipArchiveMode.Create))
        using (var w = new StreamWriter(z.CreateEntry(entry).Open(), new UTF8Encoding(false)))
            w.Write(xml);
        return ms.ToArray();
    }

    private const string W = "xmlns:w=\"http://schemas.openxmlformats.org/wordprocessingml/2006/main\"";

    [Fact]
    public void Docx_Paragraphs()
    {
        var r = DocxText.Read(Docx($"<w:document {W}><w:body><w:p><w:r><w:t>أول</w:t></w:r><w:r><w:t xml:space=\"preserve\"> سطر</w:t></w:r></w:p>" +
            "<w:p><w:r><w:t>تاني</w:t><w:tab/><w:t>عمود</w:t><w:br/><w:t>تحت</w:t></w:r><w:del><w:r><w:delText>ممسوح</w:delText></w:r></w:del></w:p></w:body></w:document>"));
        Assert.Equal(ReadCode.Ok, r.Code);
        Assert.Equal("أول سطر\n\nتاني\tعمود\nتحت", r.Pieces[0].Text);
    }

    [Theory]
    [InlineData("<a/>", "other.xml")]
    [InlineData("<w:document", "word/document.xml")]
    [InlineData("<!DOCTYPE a [<!ENTITY x \"y\">]><a>&x;</a>", "word/document.xml")]
    public void Docx_Bad_IsUnreadable(string xml, string entry) => Assert.Equal(ReadCode.Unreadable, DocxText.Read(Docx(xml, entry)).Code);

    [Fact]
    public void Docx_NotAZip() => Assert.Equal(ReadCode.Unreadable, DocxText.Read([1, 2, 3]).Code);

    [Fact]
    public void Plain_Utf8_AndOldArabic()
    {
        Assert.Equal("مرحبا", PlainText.Read(Encoding.UTF8.GetBytes("\uFEFFمرحبا")).Pieces[0].Text);
        Assert.Equal("مرحبا", PlainText.Read([0xE3, 0xD1, 0xCD, 0xC8, 0xC7]).Pieces[0].Text);   // windows-1256
        Assert.Equal("hi", PlainText.Read([.. Encoding.Unicode.GetPreamble(), .. Encoding.Unicode.GetBytes("hi")]).Pieces[0].Text);
        Assert.Equal(ReadCode.Empty, PlainText.Read([]).Code);
        Assert.Equal(ReadCode.Unreadable, PlainText.Read([0, 1, 2, 0, 0, 5]).Code);   // not text at all
    }

    [Fact]
    public void Vtt_ToText_DropsTimingAndRepeats()
    {
        const string vtt = """
            WEBVTT
            Kind: captions
            Language: ar

            NOTE a note

            00:00:01.000 --> 00:00:03.000 align:start position:0%
            مرحبا<00:00:01.500><c> فيكم</c>

            00:00:03.000 --> 00:00:05.000
            مرحبا فيكم
            اليوم منحكي عن القهوة

            00:01:10.000 --> 00:01:12.000
            وهون &amp; بعد دقيقة
            """;
        var r = VttText.Read(vtt);
        Assert.Equal(ReadCode.Ok, r.Code);
        Assert.Equal("مرحبا فيكم\nاليوم منحكي عن القهوة", r.Pieces[0].Text);
        Assert.Equal("00:01", r.Pieces[0].Place);
        Assert.Equal("وهون & بعد دقيقة", r.Pieces[1].Text);
        Assert.Equal("01:10", r.Pieces[1].Place);
        Assert.Equal(ReadCode.Empty, VttText.Read("WEBVTT\n").Code);
    }

    [Theory]
    [InlineData("a.PDF", SourceKind.Pdf)]
    [InlineData("a.docx", SourceKind.Word)]
    [InlineData("a.md", SourceKind.Text)]
    [InlineData("a.mp4", SourceKind.Audio)]
    [InlineData("a.png", SourceKind.Picture)]
    [InlineData("a.exe", null)]
    [InlineData("a", null)]
    public void Kind_OfAFile(string name, string? kind) => Assert.Equal(kind, SourceKinds.OfFile(name));

    [Theory]
    [InlineData("https://example.com/a", SourceKind.Web)]
    [InlineData("https://www.youtube.com/watch?v=abc", SourceKind.YouTube)]
    [InlineData("https://youtu.be/abc", SourceKind.YouTube)]
    [InlineData("https://notyoutube.com/watch", SourceKind.Web)]
    [InlineData("http://example.com", null)]
    [InlineData("file:///c:/x", null)]
    [InlineData("كلام", null)]
    public void Kind_OfALink(string link, string? kind) => Assert.Equal(kind, SourceKinds.OfLink(link));

    [Fact]
    public void Reader_NoLogText()
    {
        // The readers take no logger and write no line anywhere.
        var d = new DirectoryInfo(AppContext.BaseDirectory);
        while (d is not null && !File.Exists(Path.Combine(d.FullName, "global.json"))) d = d.Parent;
        foreach (var f in Directory.EnumerateFiles(Path.Combine(d!.FullName, "src", "Sahar.Core", "Mind", "Learn", "Readers"), "*.cs"))
            Assert.DoesNotMatch(@"\blog\(|Log\.Write|Console\.", File.ReadAllText(f));
    }
}
