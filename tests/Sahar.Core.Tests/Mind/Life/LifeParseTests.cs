using System.Text.Json;
using Sahar.Core.Mind.Life;

namespace Sahar.Core.Tests.Mind.Life;

/// <summary>0.26 (Review Focus 2): bad model output is refused whole — nothing half-kept.</summary>
public class LifeParseTests
{
    private static string Words(int n, string word) => string.Join(' ', Enumerable.Repeat(word, n));
    private static string J(object o) => JsonSerializer.Serialize(o);

    [Fact]
    public void Parse_AcceptsGood()
    {
        var entry = Words(200, "اليوم");
        var o = LifeParse.Journal(J(new { entry }), english: false);
        Assert.NotNull(o);
        Assert.Equal(entry, o!.Entry);
        var r = LifeParse.Review(J(new { summary = "نهار هادي. حكينا شوي.", ideas = new[] { "اسألو عن الامتحان", "غنية جديدة" } }), english: false);
        Assert.NotNull(r);
        Assert.Equal("نهار هادي. حكينا شوي.", r!.Summary);
        Assert.Equal(2, r.Ideas.Count);
        var en = LifeParse.Journal(J(new { entry = Words(150, "today") }), english: true);
        Assert.NotNull(en);
    }

    /// <summary>Bug 8 (owner 08/12, «الغي الحد تبع الاحرف والكلمات»): no word limits on her page, short or long.</summary>
    [Fact]
    public void Parse_NoWordLimits()
    {
        Assert.NotNull(LifeParse.Journal(J(new { entry = Words(5, "اليوم") }), false));
        Assert.NotNull(LifeParse.Journal(J(new { entry = Words(2000, "اليوم") }), false));
    }

    [Fact]
    public void Parse_RejectsBrokenOrOversized()
    {
        Assert.Null(LifeParse.Journal("not json at all", false));
        Assert.Null(LifeParse.Journal("{\"entry\":", false));
        Assert.Null(LifeParse.Journal(J(new { entry = "   " }), false));
        Assert.Null(LifeParse.Journal(J(new { entry = Words(200, "today") }), english: false));
        Assert.Null(LifeParse.Journal(J(new { entry = Words(200, "اليوم") }), english: true));
        Assert.Null(LifeParse.Journal(J(new { other = Words(200, "اليوم") }), false));
        Assert.Null(LifeParse.Review("[]", false));
        Assert.Null(LifeParse.Review(J(new { summary = "", ideas = Array.Empty<string>() }), false));
        Assert.Null(LifeParse.Review(J(new { summary = "a quiet day today", ideas = Array.Empty<string>() }), english: false));
    }

    [Fact]
    public void Parse_TrimsIdeas()
    {
        var longIdea = Words(40, "فكرة");   // 199 chars
        var r = LifeParse.Review(J(new { summary = "نهار هادي", ideas = new[] { "واحد", "تنين", longIdea, "أربعة", "خمسة" } }), false);
        Assert.NotNull(r);
        Assert.Equal(3, r!.Ideas.Count);
        Assert.All(r.Ideas, i => Assert.True(i.Length <= LifeParse.IdeaMax));
        Assert.EndsWith("فكرة", r.Ideas[2]);   // cut at a word boundary, never mid-word
        Assert.Empty(LifeParse.Review(J(new { summary = "نهار هادي" }), false)!.Ideas);
    }

    [Fact]
    public void Parse_Note()
    {
        Assert.Equal("فرحت كتير لما خلص الشغل.", LifeParse.Note("  \"فرحت كتير لما خلص الشغل.\"  ", false));
        Assert.Equal("انبسطت كتير.", LifeParse.Note("انبسطت كتير. وبعدين لما", false));   // 1ج: cut short, whole sentences only
        Assert.Null(LifeParse.Note("", false));
        Assert.Null(LifeParse.Note("I was so happy today.", false));
        Assert.Null(LifeParse.Note(Words(120, "فرحت"), false));
        Assert.NotNull(LifeParse.Note("I was so happy today.", true));
    }

    [Fact]
    public void Repeats_SentenceFromLast7_True()
    {
        string[] last7 = ["اليوم كنت مبسوطة كتير لأنو حكينا سوا عن الموسيقا. وبعدين نمت."];
        Assert.True(LifeParse.Repeats("صباح الخير. اليوم كنت مبسوطة كتير لأنو حكينا سوا عن الموسيقا! شي جديد", last7));
        Assert.True(LifeParse.Repeats("اليومَ كنتُ مبسوطه كتير لانو حكينا سوا عن الموسيقا", last7));   // folded: tashkeel and hamza
    }

    [Fact]
    public void Repeats_NewText_False()
    {
        string[] last7 = ["اليوم كنت مبسوطة كتير لأنو حكينا سوا عن الموسيقا. وبعدين نمت."];
        Assert.False(LifeParse.Repeats("اليوم تعبت شوي بس خلصنا الشغل. وبعدين نمت.", last7));   // short shared sentence: under 6 words
        Assert.False(LifeParse.Repeats("اليوم كنت مبسوطة كتير", last7));   // 4 words
        Assert.False(LifeParse.Repeats("اليوم كنت مبسوطة كتير لأنو حكينا سوا عن الموسيقا.", []));
    }

    /// <summary>1ج: a text that stops mid-sentence (the model closed its string at a quote mark, or ran out).</summary>
    [Theory]
    [InlineData("رجع لعندي.", true)]
    [InlineData("رجع لعندي!", true)]
    [InlineData("شو بدي احكي؟", true)]
    [InlineData("رجع لعندي…", true)]
    [InlineData("قلي «حلو»", true)]
    [InlineData("كنت مبسوطة 😊", true)]
    [InlineData("كنت مبسوطة ❤\uFE0F ", true)]
    [InlineData("رجع لعندي", false)]
    [InlineData("كنت مبسوطة جداً", false)]
    [InlineData("رجع لعندي،", false)]
    [InlineData("قلي:", false)]
    [InlineData("قلي «", false)]
    [InlineData("حسّيت بـ -", false)]
    public void Finished(string text, bool finished) => Assert.Equal(finished, LifeParse.Finished(text));

    [Theory]
    [InlineData("أول جملة. تاني جملة", "أول جملة.")]
    [InlineData("أول جملة.\n\nتاني جملة", "أول جملة.")]
    [InlineData("كاملة. وكاملة.", "كاملة. وكاملة.")]
    [InlineData("يوم حلو! وبعد\nفقرة بلا نقطة بالآخر\nوبعدين لما", "يوم حلو! وبعد\nفقرة بلا نقطة بالآخر")]
    [InlineData("بلا نقطة أبداً", "بلا نقطة أبداً")]
    [InlineData("أول جملة. قلي «شو؟» وأنا", "أول جملة.")]
    [InlineData("الساعة 10.30 رجع", "الساعة 10.30 رجع")]
    public void Whole(string text, string kept) => Assert.Equal(kept, LifeParse.Whole(text));
}
