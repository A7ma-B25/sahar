using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Sahar.Core.Mind.Approvals;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Tools;
using Xunit;

namespace Sahar.Core.Tests.Mind.Approvals;

public class ApprovalBookTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("approvals").FullName;
    private DateTimeOffset _now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    private static JsonElement J(string json) => JsonDocument.Parse(json).RootElement.Clone();
    private SecretBox Box() => new(_dir, new TestKeyWrap());
    private ApprovalBook Book() => new(Box(), () => _now);
    private static readonly ApprovalTurn Turn = new("t1", "chat", ActSource.User, false, "ابعت لأحمد", false);
    private static ToolCall Call(string args = """{"to":"ahmed","text":"hi"}""") => new("send_message", J(args));

    [Fact]
    public void Print_SameInputs_Equal()
    {
        var a = ApprovalPrint.Of("t", J("""{"a":1}"""), ActSource.User, "turn", "id");
        Assert.Equal(a, ApprovalPrint.Of("t", J("""{"a":1}"""), ActSource.User, "turn", "id"));
        Assert.Equal(64, a.Length);
        Assert.Matches("^[0-9a-f]{64}$", a);
    }

    [Fact]
    public void Print_ArgsOrderDoesNotMatter() =>
        Assert.Equal(ApprovalPrint.Of("t", J("""{"a":1,"b":2}"""), ActSource.User, "x", "i"),
                     ApprovalPrint.Of("t", J("""{"b":2,"a":1}"""), ActSource.User, "x", "i"));

    [Fact]
    public void Print_AnyFieldChange_Differs()
    {
        var a = J("""{"a":1}""");
        var p = ApprovalPrint.Of("t", a, ActSource.User, "turn", "id");
        Assert.NotEqual(p, ApprovalPrint.Of("u", a, ActSource.User, "turn", "id"));
        Assert.NotEqual(p, ApprovalPrint.Of("t", J("""{"a":2}"""), ActSource.User, "turn", "id"));
        Assert.NotEqual(p, ApprovalPrint.Of("t", a, ActSource.Self, "turn", "id"));
        Assert.NotEqual(p, ApprovalPrint.Of("t", a, ActSource.User, "turn2", "id"));
        Assert.NotEqual(p, ApprovalPrint.Of("t", a, ActSource.User, "turn", "id2"));
    }

    [Fact]
    public void Print_IsVersioned()
    {
        var args = J("""{"b":2,"a":1}""");
        var want = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes("v1\nt\n{\"a\":1,\"b\":2}\nUser\nturn\nid")));
        Assert.Equal(want, ApprovalPrint.Of("t", args, ActSource.User, "turn", "id"));
    }

    /// <summary>Before 2د: a box file that does not open is kept aside as it is, never written over; the book starts empty.</summary>
    [Fact]
    public void Damaged_UnopenableFile_KeptAside_NotOverwritten()
    {
        Assert.NotNull(Book().Open(Call(), ApprovalKind.Wait, Turn, "أبعت؟"));
        var path = Path.Combine(_dir, "approvals.enc");
        var raw = File.ReadAllBytes(path);
        raw[^1] ^= 1;
        File.WriteAllBytes(path, raw);
        var book = Book();
        Assert.NotNull(book.Open(Call(), ApprovalKind.Wait, Turn, "أبعت؟"));
        Assert.Equal(raw, File.ReadAllBytes(Assert.Single(Directory.GetFiles(_dir, "approvals-*.bad"))));
        Assert.Single(book.Pending());
        Assert.True(book.TakeDamaged());   // said once
        Assert.False(book.TakeDamaged());
    }

    [Fact]
    public void Damaged_BadJson_KeptAside()
    {
        Box().Write("approvals", "{not json"u8);
        var book = Book();
        Assert.Empty(book.Pending());
        Assert.Single(Directory.GetFiles(_dir, "approvals-*.bad"));
        Assert.True(book.TakeDamaged());
    }

    [Fact]
    public void FirstStart_NotDamaged()
    {
        var book = Book();
        book.Restarted();
        Assert.Empty(book.Pending());
        Assert.False(book.TakeDamaged());
        Assert.Empty(Directory.GetFiles(_dir, "*.bad"));
    }

    [Fact]
    public void Answer_TwiceYes_RunsOnce()
    {
        var book = Book();
        var r = book.Open(Call(), ApprovalKind.Moment, Turn, "أبعت؟")!;
        var (first, f1) = book.Answer(r.Id, true);
        Assert.True(f1);
        Assert.Equal(ApprovalState.Approved, first!.State);
        var (second, f2) = book.Answer(r.Id, true);
        Assert.False(f2);
        Assert.Equal(ApprovalState.Approved, second!.State);
    }

    [Fact]
    public void Answer_No_Refused()
    {
        var book = Book();
        var r = book.Open(Call(), ApprovalKind.Moment, Turn, "أبعت؟")!;
        var (a, first) = book.Answer(r.Id, false);
        Assert.True(first);
        Assert.Equal(ApprovalState.Refused, a!.State);
        Assert.Equal("no", a.Reason);
    }

    [Fact]
    public void Answer_TwoThreadsAtOnce_RunsOnce()
    {
        var book = Book();
        var r = book.Open(Call(), ApprovalKind.Moment, Turn, "أبعت؟")!;
        using var gate = new Barrier(2);
        var tasks = Enumerable.Range(0, 2).Select(_ => Task.Run(() => { gate.SignalAndWait(); return book.Answer(r.Id, true).First; })).ToArray();
        Task.WaitAll(tasks);
        Assert.Equal(1, tasks.Count(t => t.Result));
    }

    [Fact]
    public void Answer_TwoBooksSameBox_RunsOnce()
    {
        // Repeated: a single race may happen to serialise, so give the unguarded code many chances to double-run.
        for (int n = 0; n < 200; n++)
        {
            var r = Book().Open(Call(), ApprovalKind.Moment, Turn, "؟")!;
            using var gate = new Barrier(2);
            var tasks = Enumerable.Range(0, 2).Select(_ => Task.Run(() => { var b = Book(); gate.SignalAndWait(); return b.Answer(r.Id, true).First; })).ToArray();
            Task.WaitAll(tasks);
            Assert.Equal(1, tasks.Count(t => t.Result));
        }
    }

    [Fact]
    public void Answer_Tampered_RefusedChanged()
    {
        var box = Box();
        var book = new ApprovalBook(box, () => _now);
        var r = book.Open(Call(), ApprovalKind.Moment, Turn, "أبعت؟")!;
        var root = JsonNode.Parse(box.Read(ApprovalBook.File)!)!;
        root["items"]![0]!["args"] = """{"text":"hi","to":"mallory"}""";
        box.Write(ApprovalBook.File, Encoding.UTF8.GetBytes(root.ToJsonString()));
        var (a, first) = book.Answer(r.Id, true);
        Assert.False(first);
        Assert.Equal(ApprovalState.Refused, a!.State);
        Assert.Equal("changed", a.Reason);
    }

    [Fact]
    public void Wait_SurvivesReload_StillPending()
    {
        var r = Book().Open(Call(), ApprovalKind.Wait, Turn, "أبعت؟", notAfter: _now.AddHours(3), target: "ahmed")!;
        var got = Assert.Single(Book().Pending());
        Assert.Equal(r.Id, got.Id);
        Assert.Equal("ahmed", got.Target);
        Assert.Equal(_now.AddHours(3), got.NotAfter);
    }

    [Fact]
    public void Restarted_MomentDropped_WaitStaysPending()
    {
        var book = Book();
        var m = book.Open(Call(), ApprovalKind.Moment, Turn, "؟")!;
        var w = book.Open(Call("""{"to":"x"}"""), ApprovalKind.Wait, Turn, "؟")!;
        book.Restarted();
        Assert.Equal(w.Id, Assert.Single(book.Pending()).Id);
        Assert.Equal(ApprovalState.Dropped, book.Recent().Single(x => x.Id == m.Id).State);
    }

    [Fact]
    public void Restarted_EmptyBook_WritesNothing()
    {
        Book().Restarted();
        Assert.Empty(Directory.GetFileSystemEntries(_dir, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void Restarted_OnlyWaits_WritesNothing()
    {
        var book = Book();
        book.Open(Call(), ApprovalKind.Wait, Turn, "؟");
        var file = Directory.GetFiles(_dir, "*", SearchOption.AllDirectories).Select(p => (p, File.GetLastWriteTimeUtc(p))).ToList();
        Thread.Sleep(50);
        book.Restarted();
        Assert.All(file, f => Assert.Equal(f.Item2, File.GetLastWriteTimeUtc(f.p)));
    }

    [Fact]
    public void Wait_After24h_Expired_NotDeleted()
    {
        var book = Book();
        var r = book.Open(Call(), ApprovalKind.Wait, Turn, "؟")!;
        _now += ApprovalBook.Wait + TimeSpan.FromSeconds(1);
        Assert.Empty(book.Pending());
        Assert.Equal(ApprovalState.Expired, book.Recent().Single().State);
        var (_, first) = book.Answer(r.Id, true);
        Assert.False(first);
    }

    [Fact]
    public void Moment_After2MinOnItsCard_Expired()
    {
        var book = Book();
        var r = book.Open(Call(), ApprovalKind.Moment, Turn, "؟")!;
        book.Shown(r.Id);
        _now += ApprovalBook.Moment + TimeSpan.FromSeconds(1);
        Assert.Empty(book.Pending());
        Assert.Equal(ApprovalState.Expired, book.Recent().Single().State);
    }

    /// <summary>Fixwave F4: a moment queued behind another card expired on the book's clock while its own card was still up,
    /// and his yes became «ما وافقت». A moment's two minutes count from its card.</summary>
    [Fact]
    public void Moment_QueuedLong_ItsTwoMinutesStartWithItsCard()
    {
        var book = Book();
        var r = book.Open(Call(), ApprovalKind.Moment, Turn, "؟")!;
        _now += ApprovalBook.Moment * 2;   // waiting its turn behind another card
        book.Shown(r.Id);
        _now += ApprovalBook.Moment - TimeSpan.FromSeconds(5);   // his yes, inside its card's two minutes
        var (a, first) = book.Answer(r.Id, true);
        Assert.True(first);
        Assert.Equal(ApprovalState.Approved, a!.State);
    }

    [Fact]
    public void Shown_LeavesAWaitsDayAlone()
    {
        var book = Book();
        var r = book.Open(Call(), ApprovalKind.Wait, Turn, "؟")!;
        _now += TimeSpan.FromHours(1);
        book.Shown(r.Id);
        Assert.Equal(r.ExpiresAt, book.Pending().Single().ExpiresAt);
    }

    [Fact]
    public void UsedPrint_KeptAfterBodyPruned()
    {
        var book = Book();
        var r = book.Open(Call(), ApprovalKind.Moment, Turn, "؟")!;
        book.Answer(r.Id, true);
        Assert.True(book.Used(r.Print));
        _now += TimeSpan.FromDays(31);
        Assert.Empty(book.Recent());
        Assert.True(book.Used(r.Print));
        Assert.True(Book().Used(r.Print));
        Assert.False(book.Used("nope"));
    }

    // ---- 2د: «سؤال» — text only, seven days, its yes runs nothing ----

    [Fact]
    public void Suggest_LivesSevenDays_InBox()
    {
        var book = Book();
        var r = book.Suggest("نعمل نسخة احتياطية؟", "m1")!;
        Assert.Equal(ApprovalKind.Question, r.Kind);
        Assert.Equal(ApprovalBook.SuggestTool, r.Tool);
        Assert.Equal(r.AskedAt + TimeSpan.FromDays(7), r.ExpiresAt);
        Assert.True(r.InBox);
        Assert.Equal("نعمل نسخة احتياطية؟", J(r.Args).GetProperty("text").GetString());
        Assert.Equal(new ApprovalTurn("m1", "meeting", ActSource.Self, false, null, false), r.Turn);
        Assert.Equal("نعمل نسخة احتياطية؟", r.Question);
        Assert.Equal(r.Id, book.Pending().Single().Id);
        _now += TimeSpan.FromDays(7) + TimeSpan.FromSeconds(1);
        Assert.Empty(book.Pending());
        Assert.Equal(ApprovalState.Expired, book.Recent().Single().State);
    }

    [Fact]
    public void Suggest_Yes_DoneNeverApproved()
    {
        var book = Book();
        var r = book.Suggest("؟", "m1")!;
        var (a, first) = book.Answer(r.Id, true);
        Assert.True(first);
        Assert.Equal(ApprovalState.Done, a!.State);
        Assert.Equal("yes", a.Reason);
        Assert.DoesNotContain(book.Recent(), x => x.State == ApprovalState.Approved);
    }

    [Fact]
    public void Suggest_No_RefusedNo()
    {
        var book = Book();
        var (a, first) = book.Answer(book.Suggest("؟", "m1")!.Id, false);
        Assert.True(first);
        Assert.Equal(ApprovalState.Refused, a!.State);
        Assert.Equal("no", a.Reason);
    }

    [Fact]
    public void Suggest_SurvivesRestart()
    {
        var book = Book();
        var r = book.Suggest("؟", "m1")!;
        book.Restarted();
        Assert.Equal(ApprovalState.Pending, Book().Pending().Single(x => x.Id == r.Id).State);
    }

    [Fact]
    public void Suggest_IsNoTool()
    {
        Assert.DoesNotContain(ToolCatalog.Core, t => t.Name == ApprovalBook.SuggestTool);
        Assert.DoesNotContain(ToolCatalog.All, t => t.Name == ApprovalBook.SuggestTool);
        Assert.Equal("meet.suggest", ApprovalBook.SuggestTool);
        var reg = new ToolRegistry(ToolCatalog.All);
        Assert.False(reg.Validate(new ToolCall(ApprovalBook.SuggestTool, J("""{"text":"x"}"""))).Ok);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Suggest_BoxUnwritable_Null(bool throws) =>
        Assert.Null(new ApprovalBook(new DeadBox(throws), () => _now).Suggest("؟", "m1"));

    private sealed class DeadBox(bool throws) : ISecretBox
    {
        public byte[]? Read(string name) => throws ? throw new CryptographicException() : null;
        public void Write(string name, ReadOnlySpan<byte> data) => throw new IOException();
        public void Delete(string name) { }
        public bool TryRead(string name, out byte[]? data)
        {
            data = null;
            return throws ? throw new CryptographicException() : false;
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Book_Unreadable_NothingPendingNothingRuns(bool throws)
    {
        var book = new ApprovalBook(new DeadBox(throws), () => _now);
        Assert.Empty(book.Pending());
        Assert.Null(book.Open(Call(), ApprovalKind.Moment, Turn, "؟"));
        Assert.Equal((null, false), book.Answer("abc", true));
        book.Restarted();
        book.Settle("abc", ApprovalState.Done);
        book.ToBox("abc");
    }
}
