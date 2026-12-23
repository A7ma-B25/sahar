using Sahar.Core.Find;

namespace Sahar.Core.Tests.Find;

/// <summary>0.32.1 B3: which lines start a find, and the queries written for it.</summary>
public class FindAskTests
{
    [Theory]
    [InlineData("دوّري على سعر الذهب اليوم", "سعر الذهب اليوم")]
    [InlineData("دوري عن مطعم شاورما بالمزة", "مطعم شاورما بالمزة")]
    [InlineData("دوريلي ع عروض اللابتوبات", "عروض اللابتوبات")]
    [InlineData("يا سحر دوريلي على سعر الدولار لو سمحتي", "سعر الدولار")]
    [InlineData("فتشيلي عن طريقة تنظيف الفرن؟", "طريقة تنظيف الفرن")]
    [InlineData("search for cheap flights to Dubai", "cheap flights to Dubai")]
    [InlineData("look up the weather API docs", "the weather API docs")]
    public void Dawwiri_IsHers(string line, string question) =>
        Assert.Equal(new FindRequest(FindKind.Hers, question), FindAsk.Parse(line, afterFind: false));

    [Theory]
    [InlineData("دوريلي على سعر الذهب بكرومي", "سعر الذهب")]
    [InlineData("دوري بكروم عن عروض الموبايلات", "عروض الموبايلات")]
    [InlineData("search for cheap flights in my chrome", "cheap flights")]
    public void InMyChrome_IsChrome(string line, string question) =>
        Assert.Equal(new FindRequest(FindKind.Chrome, question), FindAsk.Parse(line, afterFind: false));

    [Theory]
    [InlineData("شو مكتوب بهالصفحة؟")]
    [InlineData("اقريلي هالصفحة")]
    [InlineData("what does this page say?")]
    [InlineData("شو هالصفحة يا سحر؟")]
    [InlineData("شو في بالصفحة هون هلق لو سمحتي؟")]
    public void ThisPage(string line) => Assert.Equal(FindKind.ThisPage, FindAsk.Parse(line, false)?.Kind);

    [Theory]
    [InlineData("دوريلي شو الموقع الأحسن للسفر")]
    [InlineData("دوري عصفحة عن الطقس")]
    [InlineData("شو الموقع الرسمي لفيروز")]          // 1ج #36: «الموقع» is asked for, not the page before him
    [InlineData("شو الموقع الرسمي لوزارة الصحة؟")]
    [InlineData("شو الصفحة الرسمية للمنتخب")]
    public void SearchAskMentioningPage_IsNotThisPage(string line) => Assert.NotEqual(FindKind.ThisPage, FindAsk.Parse(line, false)?.Kind);

    [Theory]
    [InlineData("شو هالصفحة؟", true)]
    [InlineData("شو بهالصفحة", true)]
    [InlineData("شو مكتوب هون بالصفحة", true)]
    [InlineData("لخصيلي هالصفحة", true)]
    [InlineData("اقريلي الموقع", true)]
    [InlineData("شو في بهالصفحة يا سحر", true)]
    [InlineData("افتحيلي صفحة جديدة", false)]
    [InlineData("شو رأيك بالصفحة الجديدة", false)]
    [InlineData("شو صار بالصفحة الأولى من الرواية", false)]
    [InlineData("شو رأيك بصفحتي عالفيسبوك", false)]
    [InlineData("الصفحة الأولى من الكتاب حلوة", false)]
    [InlineData("سكري الصفحة", false)]
    [InlineData("شو بدي احكي مع صاحبي اليوم عن هاد الموضوع في الصفحة", false)]
    public void PageAsk_Phrasings(string line, bool expected)
    {
        Assert.Equal(expected, FindAsk.IsPageAsk(line));
        Assert.Equal(expected, FindAsk.Parse(line, false)?.Kind == FindKind.ThisPage);
    }

    [Theory]
    [InlineData("ادخلي أعمق")]
    [InlineData("كمّلي بحث")]
    [InlineData("go deeper")]
    public void Deeper_NeedsAFind(string line)
    {
        Assert.Equal(FindKind.Deeper, FindAsk.Parse(line, afterFind: true)?.Kind);
        Assert.Null(FindAsk.Parse(line, afterFind: false));
    }

    [Theory]
    [InlineData("ابحثي عن سعر الذهب")]
    [InlineData("ابحثيلي عروض اللابتوبات")]
    public void Ibhathi_IsAlwaysTheQuickSearch(string line) =>
        Assert.Equal(FindKind.Hers, FindAsk.Parse(line, afterFind: false)?.Kind);   // review I5, spec §12

    [Theory]
    [InlineData("دوريلي على ملفاتي القديمة")]
    [InlineData("دوري بالمجلد عن الصور")]
    [InlineData("فتشيلي عن تقرير على سطح المكتب")]
    [InlineData("دوري على غوغل عن الطقس")]
    [InlineData("دوريلي")]
    [InlineData("دوريلي عن")]
    [InlineData("بدي دوري على شغل")]
    [InlineData("سعر الذهب اليوم")]
    [InlineData("بدي بحث موثّق بهيرمز عن أحسن 3 مايكات USB تحت 100 دولار سنجابميك")]   // Hermes, asked in other words (UI jarvis stage)
    public void FilesAreNotWeb_AndOtherLinesAreNull(string line) => Assert.Null(FindAsk.Parse(line, false));

    [Theory]
    [InlineData("وقّفي", true)]
    [InlineData("وقفي!", true)]
    [InlineData("وقف", true)]
    [InlineData("خلص", true)]
    [InlineData("stop", true)]
    [InlineData("يا سحر وقفي", true)]
    [InlineData("وقفي الموسيقى", false)]
    [InlineData("خلص الوقت؟", false)]
    [InlineData("دوري على stop", false)]
    public void BareStop_OnlyWhenAlone(string line, bool stop) => Assert.Equal(stop, FindAsk.Stop(line));

    [Fact]
    public void FromWords_DropsCourtesies_AndKeeps12Words()
    {
        Assert.Equal(["سعر الدولار بدمشق"], FindQuery.FromWords("سعر الدولار بدمشق هلق لو سمحتي"));
        var long1 = string.Join(' ', Enumerable.Range(1, 20).Select(i => "كلمة" + i));
        Assert.Equal(12, Assert.Single(FindQuery.FromWords(long1)).Split(' ').Length);
        Assert.Empty(FindQuery.FromWords("لو سمحتي"));
    }

    [Fact]
    public void ModelQuery_NoSharedWord_IsDropped()
    {
        var q = "سعر الذهب عيار 21 بدمشق";
        Assert.Equal(["سعر الذهب عيار 21"], FindQuery.FromModel("""{"q":["طقس حلب بكرا","سعر الذهب عيار 21"]}""", q));
        // the second may be a translation: another script, no shared word
        Assert.Equal(["سعر الذهب بدمشق", "gold price Damascus"], FindQuery.FromModel("""{"q":["سعر الذهب بدمشق","gold price Damascus"]}""", q));
        // a translation alone is not his question
        Assert.Equal(FindQuery.FromWords(q), FindQuery.FromModel("""{"q":["gold price Damascus"]}""", q));
    }

    [Fact]
    public void ModelQuery_AtMostTwo_12WordsEach()
    {
        var many = string.Join(' ', Enumerable.Repeat("الذهب", 20));
        var got = FindQuery.FromModel($$"""{"q":["سعر الذهب","{{many}}","الذهب اليوم"]}""", "سعر الذهب");
        Assert.Equal(2, got.Count);
        Assert.All(got, x => Assert.True(x.Split(' ').Length <= 12));
    }

    [Theory]
    [InlineData("")]
    [InlineData("مو JSON")]
    [InlineData("""{"q":"سعر الذهب"}""")]
    [InlineData("""{"q":[]}""")]
    [InlineData("""{"q":["سعر الذهب",""")]
    public void BadJson_UsesHisWords(string json) => Assert.Equal(FindQuery.FromWords("سعر الذهب اليوم"), FindQuery.FromModel(json, "سعر الذهب اليوم"));

    [Fact]
    public void Ask_IsSmall_WithASchema_AndHisQuestionQuoted()
    {
        var r = FindQuery.Ask("شو <<سعر>> الذهب؟");
        Assert.NotNull(r.JsonSchema);
        Assert.Equal(2, r.Messages.Count);
        Assert.Contains("«سعر»", r.Messages[1].Content);
        Assert.True(r.Sampling!.MaxTokens <= 100);
    }
}
