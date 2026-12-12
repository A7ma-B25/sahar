using System.Text.Json;
using Sahar.Core.Mind.Initiative;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Tests.Mind.Initiative;

public sealed class WatchTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("watch").FullName;
    private DateTimeOffset _now = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);
    public void Dispose() => Directory.Delete(_dir, true);
    private ISecretBox Box() => new SecretBox(_dir, new TestKeyWrap());
    private WatchBook Book() => new(Box(), () => _now);
    private static string Page(params string[] lines) => WatchRules.Marks(string.Join('\n', lines));
    private const string A = "هاد أول سطر طويل بالصفحة", B = "وهاد سطر تاني طويل كمان", C = "خبر جديد نزل هلق عالصفحة";

    [Fact]
    public void FirstLook_IsSilent_ThenOnlyANewLongLineCounts()
    {
        var book = Book();
        Assert.Equal("ok", book.Add("https://a.example/x", "أخبار"));
        var w = Assert.Single(book.Live);
        Assert.False(book.Looked(w.Id, Page(A, B)));
        Assert.False(book.Looked(w.Id, Page(B, A, "قصير")));   // moved, or short: nothing new
        Assert.False(book.Looked(w.Id, Page(B)));               // a line that went is not news
        Assert.False(book.Looked(w.Id, Page(A, "  " + B + "  ")));   // it came back: seen before
        Assert.True(book.Looked(w.Id, Page(A, C)));
        Assert.Equal(["أخبار"], book.Unsaid().Select(x => x.Label));
    }

    [Fact]
    public void APageOfShortLinesOnly_OpenedFine_IsNeverLost()   // audit 2026-12-12: it counted as a failure, then «lost»
    {
        var book = Book();
        book.Add("https://a.example/x", "صفحة قصيرة");
        var id = book.Live[0].Id;
        for (int i = 0; i < 10; i++) book.Looked(id, Page("قصير", "كمان"));
        Assert.Equal(0, book.Live[0].Failed);
        Assert.Empty(book.Lost());
        book.Looked(id, null);
        Assert.Equal(1, book.Live[0].Failed);   // a page that did not open still counts
    }

    [Fact]
    public void ADigitIsNews_TheSameDayOnlyOnce()
    {
        var book = Book();
        book.Add("https://a.example/x", "سعر");
        var id = book.Live[0].Id;
        book.Looked(id, Page("سعر الشاشة اليوم 200 دولار"));
        Assert.True(book.Looked(id, Page("سعر الشاشة اليوم 180 دولار")));
        book.Said(book.Unsaid());
        Assert.Empty(book.Unsaid());
        Assert.False(book.Looked(id, Page("سعر الشاشة اليوم 170 دولار")));
        _now = _now.AddDays(1);
        Assert.True(book.Looked(id, Page("سعر الشاشة اليوم 160 دولار")));
    }

    [Fact]
    public void NewsFoundAfterTodaysLine_IsToldTomorrow()
    {
        var book = Book();
        book.Add("https://a.example/x", "سعر");
        var id = book.Live[0].Id;
        book.Looked(id, Page(A));
        book.Looked(id, Page(A, B));
        book.Said(book.Unsaid());
        book.Looked(id, Page(A, B, C));   // today's line was said already
        Assert.Empty(book.Unsaid());
        _now = _now.AddDays(1);
        Assert.Single(book.Unsaid());
    }

    [Fact]
    public void Due_EverySixHours_TheOldestLookFirst()
    {
        var book = Book();
        book.Add("https://a.example/1", "أ");
        book.Add("https://a.example/2", "ب");
        Assert.Equal("أ", book.Due()!.Label);
        book.Looked(book.Live[0].Id, Page(A));
        Assert.Equal("ب", book.Due()!.Label);
        book.Looked(book.Live[1].Id, Page(A));
        Assert.Null(book.Due());
        _now = _now.AddHours(6);
        Assert.Equal("أ", book.Due()!.Label);
    }

    [Fact]
    public void Unreachable_ThreeInARow_IsSaidOnce()
    {
        var book = Book();
        book.Add("https://a.example/x", "أ");
        var id = book.Live[0].Id;
        book.Looked(id, null);
        book.Looked(id, null);
        Assert.Empty(book.Lost());
        book.Looked(id, null);
        Assert.Single(book.Lost());
        book.SaidLost(book.Lost());
        Assert.Empty(book.Lost());
        book.Looked(id, null);
        Assert.Empty(book.Lost());
        book.Looked(id, Page(A));   // back
        for (int i = 0; i < 3; i++) book.Looked(id, null);
        Assert.Single(book.Lost());
    }

    [Fact]
    public void TenAtMost_NoPageTwice_StopKeepsTheRow()
    {
        var book = Book();
        for (int i = 0; i < 10; i++) Assert.Equal("ok", book.Add($"https://a.example/{i}", "ص" + i));
        Assert.Equal("full", book.Add("https://a.example/z", "ز"));
        Assert.Equal("known", book.Add("https://a.example/3", "مرة تانية"));
        Assert.Equal("ص0", book.Stop(1)!.Label);
        Assert.Null(book.Stop(10));
        Assert.Equal(9, book.Live.Count);
        Assert.Equal("ok", book.Add("https://a.example/0", "رجعت"));
        Assert.Equal(10, Book().Live.Count);   // kept
        Assert.Equal(11, JsonDocument.Parse(Box().Read(WatchBook.File)!).RootElement.GetArrayLength());   // marked, not deleted
    }

    [Fact]
    public void ABrokenFile_IsEmpty()
    {
        Box().Write(WatchBook.File, [1, 2, 3]);
        Assert.Empty(Book().Live);
    }

    /// <summary>A box that is busy now and then: like SecretBox, «busy» reads as nothing.</summary>
    internal sealed class BusyBox(ISecretBox inner) : ISecretBox
    {
        public bool Busy { get; set; }
        public byte[]? Read(string name) => Busy ? null : inner.Read(name);
        public bool TryRead(string name, out byte[]? data)
        {
            data = null;
            return !Busy && inner.TryRead(name, out data);
        }
        public void Write(string name, ReadOnlySpan<byte> data) => inner.Write(name, data);
        public void Delete(string name) => inner.Delete(name);
    }

    [Fact]   // review I5
    public void ABusyBox_IsNotAnEmptyOne_AndItsListIsNeverWrittenOver()
    {
        Assert.Equal("ok", Book().Add("https://a.example/1", "أول"));
        var box = new BusyBox(Box()) { Busy = true };
        var book = new WatchBook(box, () => _now);
        Assert.Empty(book.Live);
        Assert.Equal("locked", book.Add("https://a.example/2", "تاني"));
        box.Busy = false;
        Assert.Single(book.Live);
        Assert.Equal("ok", book.Add("https://a.example/2", "تاني"));
        Assert.Equal(["أول", "تاني"], Book().Live.Select(w => w.Label));
    }

    [Fact]
    public void Marks_AreBounded_AndHoldNoWord()
    {
        var m = WatchRules.Marks(string.Join('\n', Enumerable.Range(0, 5000).Select(i => "سطر طويل رقم " + i + " بالصفحة")));
        Assert.True(Convert.FromBase64String(m).Length <= WatchRules.MostLines * 8);
        Assert.Equal("", WatchRules.Marks("قصير\n\n  \n"));
    }

    [Fact]
    public void Lines()
    {
        var book = Book();
        book.Add("https://a.example/1", "أخبار");
        Assert.Equal("صفحة «أخبار» يلي عم راقبها نزل عليها شي جديد.", WatchRules.Line(book.Live));
        book.Add("https://a.example/2", "سعر");
        Assert.Equal("نزل شي جديد عالصفحات يلي عم راقبهن: «أخبار»، «سعر».", WatchRules.Line(book.Live));
        Assert.Equal("صفحة «أخبار» ما عم تفتح معي من كذا مرة. إذا ما بقى بدك ياها قلّي وقّفي مراقبتها.", WatchRules.LostLine(book.Live[0]));
    }

    [Theory]
    [InlineData("""{"url":"https://example.com/a","label":"أخبار"}""", true)]
    [InlineData("""{"url":"http://example.com/a","label":"أخبار"}""", false)]
    [InlineData("""{"url":"https://127.0.0.1/a","label":"أخبار"}""", false)]
    [InlineData("""{"url":"https://router.local/a","label":"أخبار"}""", false)]
    [InlineData("""{"url":"https://example.com/a","label":"  "}""", false)]
    public void Add_TakesAPublicHttpsPage(string args, bool ok)
    {
        var reg = new ToolRegistry(ToolCatalog.Core);
        Assert.Equal(ok, reg.Validate(new ToolCall("watch.add", JsonDocument.Parse(args).RootElement)).Ok);
    }
}
