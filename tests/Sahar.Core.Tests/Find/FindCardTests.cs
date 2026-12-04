using System.Text.Json;
using Sahar.Core.Chat;
using Sahar.Core.Find;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Surfaces;

namespace Sahar.Core.Tests.Find;

/// <summary>0.32.1 F1: the web answer card as the chat keeps it and shows it.</summary>
public class FindCardTests
{
    private sealed class Box : ISecretBox
    {
        public readonly Dictionary<string, byte[]> Files = [];
        public byte[]? Read(string name) => Files.TryGetValue(name, out var b) ? b : null;
        public void Write(string name, ReadOnlySpan<byte> data) => Files[name] = data.ToArray();
        public void Delete(string name) => Files.Remove(name);
    }

    private static readonly DateTimeOffset Now = new(2026, 12, 4, 10, 0, 0, TimeSpan.FromHours(3));

    private static FindCardData Card(bool partial = false) => new("f1", FindCode.Ok,
        [new FindItem(1, "the kilo is 50 dollars", "الكيلو بـ 50 دولار."), new FindItem(2, "open from 9", "بيفتح من الساعة 9.")],
        [new FindSource("https://a.example/price", "Prices <b>", "2026-11-30"), new FindSource("https://b.example/hours", "Hours", null)], partial);

    /// <summary>Review M7: «ادخلي أعمق» on a card digs that card's own question, also after a restart or on an older card.</summary>
    [Fact]
    public void Deeper_UsesTheCardsOwnQuestion()
    {
        var kept = FindCardView.CardFrom(FindCardView.Card(Card() with { Question = "قديش سعر الكيلو؟" }))!;
        Assert.Equal(new FindRequest(FindKind.Deeper, "قديش سعر الكيلو؟"), FindCardView.DeeperAsk(kept));
        Assert.Null(FindCardView.DeeperAsk(Card()));   // a card with no question: nothing to dig
    }

    [Fact]
    public void Card_RoundTrips()
    {
        var back = FindCardView.CardFrom(FindCardView.Card(Card(partial: true)))!;
        Assert.Equal(("f1", "ok", true), (back.Id, back.Code, back.Partial));
        Assert.Equal(Card().Items, back.Items);
        Assert.Equal(Card().Sources, back.Sources);
        Assert.Null(FindCardView.CardFrom(null));
        Assert.Null(FindCardView.CardFrom("not json"));
    }

    [Fact]
    public void Card_KeepsAQuoteOf160LettersAtMost()
    {
        var d = Card() with { Items = [new FindItem(1, new string('x', 500), "t")] };
        Assert.Equal(160, FindCardView.CardFrom(FindCardView.Card(d))!.Items[0].Quote.Length);
    }

    [Fact]
    public void SourceUrl_OnlyItsOwn()
    {
        Assert.Equal("https://a.example/price", FindCardView.SourceUrl(Card(), "0"));
        Assert.Equal("https://b.example/hours", FindCardView.SourceUrl(Card(), "1"));
        var bad = Card() with { Sources = [new FindSource("http://a.example/", "t", null), new FindSource("https://192.168.1.1/", "t", null),
            new FindSource("https://localhost/", "t", null), new FindSource("javascript:alert(1)", "t", null)] };
        for (int i = 0; i < 4; i++) Assert.Null(FindCardView.SourceUrl(bad, i.ToString(System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("2")]
    [InlineData("-1")]
    [InlineData("+1")]
    [InlineData("0:1")]
    [InlineData("x")]
    public void BadIndex_IsNull(string? index) => Assert.Null(FindCardView.SourceUrl(Card(), index));

    [Fact]
    public void Chrome_IsSavedLikeAnyAnswer()
    {
        // Owner change 5: an answer read from his Chrome is kept in the chat (encrypted) like any answer.
        var box = new Box();
        var store = new ChatStore(box, () => Now);
        var id = store.Append(null, new ChatEntry(Now, ChatWho.Me, ChatLine.Text, "شو مكتوب بهالصفحة؟"));
        store.Append(id, new ChatEntry(Now, ChatWho.Her, ChatLine.Find, FindCardView.Head(Card())) { Data = FindCardView.Card(Card()) });
        var back = new ChatStore(box, () => Now).Load(id);
        Assert.Equal([ChatLine.Text, ChatLine.Find], back.Select(m => m.Kind));
        Assert.Equal(Card().Items, FindCardView.CardFrom(back[1].Data)!.Items);
    }

    [Fact]
    public void OldChats_StillRead()
    {
        // A chat written before 0.32.1 (no Find line), and a Find line whose data cannot be read (shown as its head line).
        var box = new Box();
        var store = new ChatStore(box, () => Now);
        var id = store.Append(null, new ChatEntry(Now, ChatWho.Me, ChatLine.Text, "مرحبا"));
        store.Append(id, new ChatEntry(Now, ChatWho.Her, ChatLine.Research, "خلصت وتأكدت") { Data = "{}" });
        store.Append(id, new ChatEntry(Now, ChatWho.Her, ChatLine.Find, "جواب من النت") { Data = "{broken" });
        var back = new ChatStore(box, () => Now).Load(id);
        Assert.Equal([ChatLine.Text, ChatLine.Research, ChatLine.Find], back.Select(m => m.Kind));
        Assert.Null(FindCardView.CardFrom(back[2].Data));
    }

    [Fact]
    public void Write_ShowsHostsNeverLinks()
    {
        var json = FindCardView.Write(JModel.Of("x"), Card(), "m3").ToString();
        using var doc = JsonDocument.Parse(json);
        var f = doc.RootElement.GetProperty("find");
        Assert.Equal("m3", f.GetProperty("msg").GetString());
        Assert.Equal("جواب من النت", f.GetProperty("head").GetString());
        Assert.Equal(["a.example", "b.example"], f.GetProperty("sources").EnumerateArray().Select(s => s.GetProperty("host").GetString()));
        Assert.Equal(["0", "1"], f.GetProperty("sources").EnumerateArray().Select(s => s.GetProperty("ref").GetString()));
        Assert.Equal(["2026-11-30", "بلا تاريخ"], f.GetProperty("sources").EnumerateArray().Select(s => s.GetProperty("date").GetString()));
        Assert.Equal(["1", "2"], f.GetProperty("items").EnumerateArray().Select(s => s.GetProperty("n").GetString()));
        Assert.DoesNotContain("https://", json);
        Assert.Equal("مو كامل: الوقت خلص", FindCardView.Head(Card(partial: true)));
    }

    [Fact]
    public void Labels_HaveEnglishTwins()
    {
        Assert.Equal(["جواب من النت", "مو كامل: الوقت خلص", "من وين", "افتح المصدر", "ادخلي أعمق", "بلا تاريخ"], FindCardView.Labels(english: false));
        Assert.Equal(["Answer from the web", "Not complete: time ran out", "Sources", "Open source", "Go deeper", "No date"], FindCardView.Labels(english: true));
        using var doc = JsonDocument.Parse(FindCardView.Write(JModel.Of("x"), Card(), "m3", english: true).ToString());
        Assert.Equal("Answer from the web", doc.RootElement.GetProperty("find").GetProperty("head").GetString());
        Assert.Equal("No date", doc.RootElement.GetProperty("find").GetProperty("sources")[1].GetProperty("date").GetString());
    }
}
