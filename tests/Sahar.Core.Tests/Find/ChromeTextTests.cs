using Sahar.Core.Find;

namespace Sahar.Core.Tests.Find;

public class ChromeTextTests
{
    private const string Menu = "الرئيسية | الأخبار | الرياضة | اتصل بنا";

    [Fact] public void Clean_DropsRepeats()
    {
        var text = ChromeText.Clean($"{Menu}\nسعر الدولار اليوم 13,000 ليرة\n{Menu}\nآخر تحديث الساعة 9");
        Assert.Equal($"{Menu}\nسعر الدولار اليوم 13,000 ليرة\nآخر تحديث الساعة 9", text);
    }

    [Fact] public void Clean_KeepsNumbersAndOrder()
    {
        // A table: short cells repeat (10 and 10) and stay, in the page's order. Marks and extra spaces go.
        var text = ChromeText.Clean("المادة\u200F\nالسعر\n\nخبز   \u202B10\u202C\nرز\n10\n\n\n\nسكر\n4,500");
        Assert.Equal("المادة\nالسعر\n\nخبز 10\nرز\n10\n\nسكر\n4,500", text);
    }

    [Fact] public void Huge_IsCut()
    {
        var text = ChromeText.Clean(new string('ب', 70_000) + " النهاية");
        Assert.Equal(ChromeText.Max, text.Length);
        Assert.DoesNotContain("النهاية", text);
        Assert.Equal("", ChromeText.Clean(null));
    }

    [Fact] public void Choose_IsTheWalk_UnlessItHasUnder95PercentOfTheWords()
    {
        var walk = string.Join(' ', Enumerable.Range(1, 95).Select(i => "كلمة" + i));
        var pattern = string.Join(' ', Enumerable.Range(1, 100).Select(i => "كلمة" + i));
        Assert.Equal(walk, ChromeText.Choose(pattern, walk));
        Assert.Equal(pattern, ChromeText.Choose(pattern, string.Join(' ', walk.Split(' ').Skip(1))));
    }

    [Fact] public void Results_OnlyPublicHttps()
    {
        var hits = ChromeText.Results(
        [
            ("سعر الدولار", "https://news.example/usd"),
            ("again", "https://news.example/usd"),
            ("plain http", "http://old.example/a"),
            ("router", "https://192.168.1.1/"),
            ("local", "https://printer.local/"),
            ("user", "https://me:pw@site.example/"),
            ("script", "javascript:alert(1)"),
            ("empty", null),
            ("Google's own", "https://www.google.com/search?q=next"),
            ("Google account", "https://accounts.google.com/"),
            ("فيديو", "https://www.youtube.com/watch?v=1"),
        ]);
        Assert.Equal(["https://news.example/usd", "https://www.youtube.com/watch?v=1"], hits.Select(h => h.Url));
        Assert.Equal("سعر الدولار", hits[0].Title);
    }

    [Fact] public void Results_UnwrapsGoogleLinks()
    {
        var hits = ChromeText.Results(
        [
            ("A", "https://www.google.com/url?sa=t&url=https%3A%2F%2Fa.example%2Fx%3Fy%3D1&ved=2"),
            ("B", "https://www.google.com.sa/url?q=https://b.example/&sa=U"),
            ("C", "https://www.google.com/url?q=http://c.example/"),
        ]);
        Assert.Equal(["https://a.example/x?y=1", "https://b.example/"], hits.Select(h => h.Url));
    }

    [Fact] public void Results_AtMostTen() =>
        Assert.Equal(FindLimits.Links, ChromeText.Results([.. Enumerable.Range(1, 30).Select(i => ((string?)"r", (string?)$"https://s{i}.example/"))]).Count);
}
