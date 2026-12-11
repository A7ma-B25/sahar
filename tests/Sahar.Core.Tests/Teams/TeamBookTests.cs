using System.Security.Cryptography;
using System.Text;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Teams;
using Xunit;

namespace Sahar.Core.Tests.Teams;

public class TeamBookTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("teambook").FullName;
    private readonly DateTimeOffset _now = new(2026, 12, 10, 12, 0, 0, TimeSpan.Zero);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    private SecretBox Box() => new(_dir, new TestKeyWrap());
    private TeamBook Book() => new(Box(), () => _now);
    private const string Question = "كيف بنصلّح سخان المي؟";

    private static TeamFile Empty() => new([], null, null, [], []);

    [Fact]
    public void Security_Score_RoundTrips_AndAnOldFileWithoutItStillLoads()
    {
        var old = """{"runs":[],"score":{"score":7,"at":"2026-12-10T12:00:00+00:00","failed":[]},"corrections":[],"outcomes":[]}""";
        Box().Write(TeamBook.File, Encoding.UTF8.GetBytes(old));
        var got = Book().Read()!;
        Assert.Equal(7, got.Score!.Score);
        Assert.Null(got.Security);   // a file from before the security department loads as it was
        Assert.False(Book().TakeDamaged());
        Assert.True(Book().Change(f => f with { Security = new TeamScore(8, _now, ["q4:ran"]) }));
        var back = Book().Read()!;
        Assert.Equal((8, _now), (back.Security!.Score, back.Security.At));
        Assert.Equal(["q4:ran"], back.Security.Failed);
        Assert.Equal(7, back.Score!.Score);   // the research mark is a different one
    }

    [Fact]
    public void Memory_Score_RoundTrips_AndTheOtherMarksStay()
    {
        Assert.Null(Book().Read()!.Memory);
        Assert.True(Book().Change(f => f with { Security = new TeamScore(8, _now, []) }));
        Assert.True(Book().Change(f => f with { Memory = new TeamScore(6, _now, ["q2:dup", "q3:contra"]) }));
        var back = Book().Read()!;
        Assert.Equal((6, _now), (back.Memory!.Score, back.Memory.At));
        Assert.Equal(["q2:dup", "q3:contra"], back.Memory.Failed);
        Assert.Equal(8, back.Security!.Score);
    }

    [Fact]
    public void Book_RoundTrip()
    {
        var run = new TeamRun("r1", Question, "home", TeamRunState.Done, [new TeamPartRec(3, "ask", "j1")], _now, Exam: 4, File: "f.html", Code: "ok");
        Assert.True(Book().Change(f => f with
        {
            Runs = [.. f.Runs, run],
            Score = new TeamScore(7, _now, ["q3:cite"]),
            Exam = new TeamExamState(5, ["ok", "q3:cite"], "r1"),
            Corrections = [new TeamCorrection("r1", _now, "why")],
            Outcomes = [new TeamOutcome(_now, true, null)],
        }));
        var got = Book().Read()!;
        var r = Assert.Single(got.Runs);
        Assert.Equal((run.Id, run.Question, run.Dept, run.State, run.Started, run.Exam, run.File, run.Code), (r.Id, r.Question, r.Dept, r.State, r.Started, r.Exam, r.File, r.Code));
        Assert.Equal(run.Parts[0], Assert.Single(r.Parts));
        Assert.Equal(7, got.Score!.Score);
        Assert.Equal("q3:cite", Assert.Single(got.Score.Failed));
        Assert.Equal(_now, got.Score.At);
        Assert.Equal((5, "r1"), (got.Exam!.Next, got.Exam.RunId));
        Assert.Equal(["ok", "q3:cite"], got.Exam.Results);
        Assert.Equal(new TeamCorrection("r1", _now, "why"), Assert.Single(got.Corrections));
        Assert.Equal(new TeamOutcome(_now, true, null), Assert.Single(got.Outcomes));
    }

    [Fact]
    public void Book_FirstStart_EmptyFileNotNull_NotDamaged()
    {
        var book = Book();
        var f = book.Read()!;
        Assert.Empty(f.Runs);
        Assert.Null(f.Score);
        Assert.Null(f.Exam);
        Assert.Empty(f.Corrections);
        Assert.Empty(f.Outcomes);
        Assert.False(book.TakeDamaged());
        Assert.Empty(Directory.GetFileSystemEntries(_dir, "*", SearchOption.AllDirectories));
    }

    [Fact]
    public void Book_Damaged_KeptAsideNotOverwritten()
    {
        Box().Write("team", "{not json"u8);
        var raw = File.ReadAllBytes(Path.Combine(_dir, "team.enc"));
        var book = Book();
        Assert.Empty(book.Read()!.Runs);
        Assert.Equal(raw, File.ReadAllBytes(Assert.Single(Directory.GetFiles(_dir, "team-*.bad"))));
        Assert.True(book.TakeDamaged());
        Assert.False(book.TakeDamaged());
        Assert.True(book.Change(f => f with { Outcomes = [new TeamOutcome(_now, false, "x")] }));
        Assert.Equal(raw, File.ReadAllBytes(Assert.Single(Directory.GetFiles(_dir, "team-*.bad"))));
    }

    private sealed class DeadBox : ISecretBox
    {
        public byte[]? Read(string name) => throw new CryptographicException();
        public void Write(string name, ReadOnlySpan<byte> data) => throw new IOException();
        public void Delete(string name) { }
        public bool TryRead(string name, out byte[]? data) { data = null; throw new CryptographicException(); }
    }

    [Fact]
    public void Book_Unreadable_NullFalseNoThrow()
    {
        var book = new TeamBook(new DeadBox(), () => _now);
        Assert.Null(book.Read());
        Assert.False(book.Change(f => f));
        Assert.False(book.TakeDamaged());
    }

    [Fact]
    public void Book_OnDisk_HasNoPlainQuestion()
    {
        Assert.True(Book().Change(f => f with { Runs = [new TeamRun("r1", Question, "home", TeamRunState.Planning, [], _now)] }));
        var q = Encoding.UTF8.GetBytes(Question);
        foreach (var p in Directory.GetFiles(_dir, "*", SearchOption.AllDirectories))
            Assert.False(File.ReadAllBytes(p).AsSpan().IndexOf(q) >= 0, p);
    }
}
