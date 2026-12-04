using System.Text.Json;
using Sahar.Core.Find;

namespace Sahar.Core.Tests.Find;

/// <summary>0.32.1 B4: only checked sentences ever leave the answer stream.</summary>
public class FindStreamTests
{
    private static readonly FindPage[] Pages =
    [
        new(1, "https://a.example/bn", "بن الشام", string.Concat(Enumerable.Range(1, 6).Select(n => $"الجملة رقم {n} فيها كلام مفيد عن البن. ")) + "سعر الكيلو صار 25000 ليرة {مع} العلبة.", "2026-12-01"),
        new(2, "https://b.example/", "Shop", "The small bag costs 9 dollars at the old market."),
    ];

    private const string Q = "قديش سعر البن؟";

    private static string Item(int p, string q, string t) => JsonSerializer.Serialize(new { p, q, t }, new JsonSerializerOptions { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    private static string Good(int n) => Item(1, $"الجملة رقم {n} فيها كلام مفيد", $"هي الجملة {n}");

    private static FindStream New(bool tolerant = false) => new(Q, Pages) { Tolerant = tolerant };

    [Fact]
    public void NothingIsSentBeforeTheCheck()
    {
        var s = New();
        var json = """{"a":[""" + Item(1, "الجملة رقم 1 فيها كلام مفيد", "الكيلو بـ 31000 ليرة") + "," + Good(2);
        var sent = new List<string>();
        foreach (var c in json) if (s.Push(c.ToString()) is { } t) sent.Add(t);
        var only = Assert.Single(sent);   // the invented number never left, and the good item only once it was whole
        Assert.Equal("هي الجملة 2. ", only);
        Assert.DoesNotContain("31000", only);
    }

    [Fact]
    public void FirstItem_IsSentEarly() => Assert.Equal("هي الجملة 1. ", New().Push("""{"a":[""" + Good(1) + ","));

    [Fact]
    public void Braces_InsideStrings_DoNotCut()
    {
        var json = """{"a":[""" + Item(1, "سعر الكيلو صار 25000 ليرة {مع}", "الكيلو بـ 25000 {تقريباً} \"بالعلبة\"");
        int cut = json.IndexOf('}') + 1;   // right after a «}» inside the quote
        var s = New();
        Assert.Null(s.Push(json[..cut]));
        Assert.Equal("الكيلو بـ 25000 {تقريباً} \"بالعلبة\". ", s.Push(json[cut..]));
    }

    [Fact]
    public void CumulativeTextNeverShrinks()
    {
        var s = New();
        var first = s.Push("""{"a":[""" + Good(1));
        Assert.Null(s.Push(","));
        var second = s.Push(Good(2) + "]}");
        Assert.Equal("هي الجملة 1. ", first);
        Assert.Equal("هي الجملة 1. هي الجملة 2. ", second);
        Assert.StartsWith(first!, second);
    }

    [Fact]
    public void FailedItem_IsSkipped()
    {
        var s = New();
        s.Push("""{"a":[""" + Item(1, "جملة مو موجودة بالصفحة أبداً", "هي") + "," + Good(3) + "]}");
        var a = s.End(FindCode.Ok);
        Assert.Equal(FindCode.Ok, a.Code);
        Assert.Equal("هي الجملة 3", Assert.Single(a.Items).Text);
        Assert.Equal(new FindSource("https://a.example/bn", "بن الشام", "2026-12-01"), Assert.Single(a.Sources));
        Assert.False(a.Partial);
    }

    [Fact]
    public void Tolerant_ReadsFencedJson()
    {
        var reply = "هي الجواب:\n```json\n" + """{"a":[""" + Good(1) + "]}\n```";
        var t = New(tolerant: true);
        Assert.Equal("هي الجملة 1. ", t.Push(reply));
        var strict = New();
        Assert.Null(strict.Push(reply));
        Assert.Equal(FindCode.Nothing, strict.End(FindCode.Ok).Code);
    }

    [Fact]
    public void CutJson_KeepsFinishedItems()
    {
        var s = New();
        s.Push("""{"a":[""" + Good(1) + "," + Good(2)[..20]);
        var a = s.End(FindCode.Time);
        Assert.Equal(FindCode.Time, a.Code);
        Assert.Single(a.Items);
        Assert.True(a.Partial);
    }

    [Fact]
    public void MoreThanFour_AreIgnored()
    {
        var s = New();
        s.Push("""{"a":[""" + string.Join(',', Enumerable.Range(1, 6).Select(Good)) + "]}");
        Assert.Equal(FindLimits.Items, s.End(FindCode.Ok).Items.Count);
    }

    [Fact]
    public void Duplicate_IsDropped()
    {
        var s = New();
        Assert.NotNull(s.Push("""{"a":[""" + Good(1)));
        Assert.Null(s.Push("," + Good(1)));
        Assert.Null(s.Push("," + Item(1, "الجملة رقم 2 فيها كلام مفيد", "هي الجملة 1.")));   // the same sentence from another quote
        Assert.Single(s.End(FindCode.Ok).Items);
    }

    /// <summary>UI find round 4: the UI stage's scripted brain answers both calls with one line ({"a"…,"q"…}). Her grammar's
    /// shape is {"a":[…]} only, so the list read is the first one: with "q" first (a PowerShell hashtable's order changes per
    /// run) nothing is read and the find ends «nothing»; with "a" first the items pass and the queries are still read.</summary>
    [Fact]
    public void ScriptLine_ItsAnswerListComesFirst()
    {
        var a = "\"a\":[" + Good(1) + "]";
        const string q = "\"q\":[\"سعر البن\"]";
        var first = New();
        first.Push("{" + a + "," + q + "}");
        Assert.Equal(FindCode.Ok, first.End(FindCode.Ok).Code);
        Assert.Equal(["سعر البن"], FindQuery.FromModel("{" + a + "," + q + "}", Q));
        var second = New();
        second.Push("{" + q + "," + a + "}");
        Assert.Equal(FindCode.Nothing, second.End(FindCode.Ok).Code);   // the CI failure, every find of the stage
    }

    [Fact]
    public void NoItem_IsNothing_TwoPagesCited_TwoSources()
    {
        Assert.Equal(FindCode.Nothing, New().End(FindCode.Ok).Code);
        var s = New();
        s.Push("""{"a":[""" + Good(1) + "," + Item(2, "The small bag costs 9 dollars", "الكيس الصغير بـ 9 دولار") + "," + Good(2) + "]}");
        Assert.Equal(["https://a.example/bn", "https://b.example/"], s.End(FindCode.Ok).Sources.Select(x => x.Url));
    }

    [Fact]
    public void ItemPage_IsItsSourceNumber()
    {
        // the card reads FindItem.Page as the 1-based place of its source in Sources
        var s = New();
        s.Push("""{"a":[""" + Item(2, "The small bag costs 9 dollars", "الكيس الصغير بـ 9 دولار") + "," + Good(1) + "," + Good(2) + "]}");
        var a = s.End(FindCode.Ok);
        Assert.Equal(["https://b.example/", "https://a.example/bn"], a.Sources.Select(x => x.Url));
        Assert.Equal([1, 2, 2], a.Items.Select(i => i.Page));
        Assert.All(a.Items, i => Assert.InRange(i.Page, 1, a.Sources.Count));
    }
}
