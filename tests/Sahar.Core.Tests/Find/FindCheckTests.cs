using Sahar.Core.Find;

namespace Sahar.Core.Tests.Find;

public class FindCheckTests
{
    private static readonly FindPage[] Pages =
    [
        new(1, "https://a.example/", "متجر الشام", "سعر نوفا 12 برو بذاكرة 256 جيجا صار 4,150,000 ليرة من يوم الاتنين. التوصيل خلال 3 أيام."),
        new(2, "https://b.example/", "Shop", "The 128 GB model costs 3,600,000 SYP and ships in 5 days."),
    ];

    private const string Quote = "صار 4,150,000 ليرة من يوم الاتنين";

    private static bool Ok(int page, string quote, string text, string question = "قديش سعر نوفا 12 برو؟") =>
        FindCheck.Ok(new FindItem(page, quote, text), question, Pages);

    [Fact] public void TrueItem_Passes() => Assert.True(Ok(1, Quote, "سعرو 4,150,000 ليرة بذاكرة 256."));

    [Fact] public void QuoteNotOnPage_IsDropped() => Assert.False(Ok(1, "صار 4,500,000 ليرة من يوم الاتنين", "سعرو 4,150,000 ليرة."));

    [Fact] public void ShortQuote_IsDropped() => Assert.False(Ok(1, "4,150,000 ليرة", "سعرو 4,150,000 ليرة."));

    [Fact] public void InventedNumber_IsDropped()
    {
        Assert.False(Ok(1, Quote, "سعرو 4,200,000 ليرة."));
        Assert.False(Ok(1, Quote, "سعرو 4,150,000 ليرة والتوصيل بيومين وبكلّف 7000."));
        Assert.Equal("number", FindCheck.Why(new FindItem(1, Quote, "بـ 99"), "", Pages));
    }

    [Fact] public void ArabicDigits_Match()
    {
        Assert.True(Ok(1, Quote, "سعرو ٤٬١٥٠٬٠٠٠ ليرة."));
        Assert.Equal(FindCheck.Numbers("1,234.50"), FindCheck.Numbers("١٢٣٤٫٥٠"));
        Assert.Equal(["1234.5"], FindCheck.Numbers("1,234.50"));
    }

    [Fact] public void Numbers_ReadSeparatorsAndScales()
    {
        Assert.Equal(["4150000"], FindCheck.Numbers("4.150.000"));
        Assert.Equal(["2.5"], FindCheck.Numbers("2,5"));
        Assert.Equal(["50000"], FindCheck.Numbers("50 ألف"));
        Assert.Equal(["1500000"], FindCheck.Numbers("1.5 million"));
        Assert.Equal(["2026", "12", "4"], FindCheck.Numbers("2026-12-04"));
        Assert.Equal(["1.2.3"], FindCheck.Numbers("v1.2.3"));
        Assert.Empty(FindCheck.Numbers("بلا أرقام"));
    }

    [Fact] public void ScaleWord_IsAnotherNumber()
    {
        var pages = new[] { new FindPage(1, "https://a.example/", "t", "سعر الكيلو 50 دولار بالجملة عند المحمصة القديمة") };
        Assert.False(FindCheck.Ok(new FindItem(1, "سعر الكيلو 50 دولار بالجملة", "الكيلو بـ 50 ألف."), "", pages));
        Assert.True(FindCheck.Ok(new FindItem(1, "سعر الكيلو 50 دولار بالجملة", "الكيلو بـ 50 دولار."), "", pages));
    }

    [Fact] public void NumberFromQuestion_IsFine() => Assert.True(Ok(1, Quote, "نوفا 12 برو 256 بـ 4,150,000، يعني فوق الـ 4 مليون يلي سألت عنهم.", "في نوفا 12 برو تحت 4 مليون؟"));

    [Fact] public void NumberOnAnotherPage_IsDropped() => Assert.False(Ok(1, Quote, "سعرو 4,150,000 والـ 128 بـ 3,600,000."));

    [Fact] public void NumberFromTitle_IsFine()
    {
        var pages = new[] { new FindPage(1, "https://a.example/", "Pixora 7.4 release notes", "This release fixes the export bug and speeds up the gallery on old laptops.") };
        Assert.True(FindCheck.Ok(new FindItem(1, "fixes the export bug and speeds", "آخر نسخة 7.4 بتصلّح التصدير."), "", pages));
    }

    [Fact] public void LinkInSentence_IsDropped()
    {
        Assert.False(Ok(1, Quote, "سعرو 4,150,000، شوف https://evil.example"));
        Assert.False(Ok(1, Quote, "سعرو 4,150,000، شوف www.evil.example"));
        Assert.False(Ok(1, Quote, "سعرو 4,150,000، اشتري من evil-shop.com"));
        Assert.True(Ok(1, Quote, "سعرو 4,150,000 ليرة. Node.js ما إلو علاقة."));
    }

    [Fact] public void WrongPageNumber_IsDropped()
    {
        Assert.False(Ok(2, Quote, "سعرو 4,150,000 ليرة."));
        Assert.False(Ok(3, Quote, "سعرو 4,150,000 ليرة."));
        Assert.Equal("page", FindCheck.Why(new FindItem(0, Quote, "x"), "", Pages));
    }

    [Fact] public void EmptySentence_IsDropped() => Assert.False(Ok(1, Quote, "  "));
}
