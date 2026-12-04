using Sahar.Core.Mind.Learn;
using Sahar.Core.Mind.Learn.Readers;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Tests.Mind.Learn;

/// <summary>0.28 Task 2: what she read, in pieces she can find by meaning.</summary>
public sealed class LibraryTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-lib-").FullName;
    private static readonly DateTimeOffset Now = new(2026, 12, 10, 11, 0, 0, TimeSpan.FromHours(3));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private SecretBox Hers => new(Path.Combine(_dir, "learn"), new TestKeyWrap());
    private SecretBox His => new(Path.Combine(_dir, "learn", "his"), new TestKeyWrap());
    private Library Lib() => new(Hers, His);

    private static string Words(int n) => string.Join(' ', Enumerable.Range(0, n).Select(i => $"كلمة{i:0000}"));

    [Fact]
    public void Chunker_Overlaps()
    {
        var chunks = Chunker.Split(Words(1000));   // 9 999 characters
        Assert.True(chunks.Count > 4);
        Assert.All(chunks, c => Assert.InRange(c.Length, 1, Chunker.Size));
        for (int i = 1; i < chunks.Count; i++)
        {
            var first = chunks[i].Split(' ')[0];
            Assert.Contains(first, chunks[i - 1]);   // what starts a piece was already in the one before
        }
        Assert.Contains("كلمة0000", chunks[0]);
        Assert.Contains("كلمة0999", chunks[^1]);
    }

    [Fact]
    public void Chunker_ArabicWordsIntact()
    {
        var text = Words(1000);
        var known = text.Split(' ').ToHashSet();
        Assert.All(Chunker.Split(text).SelectMany(c => c.Split(' ')), w => Assert.Contains(w, known));
    }

    [Fact]
    public void Chunker_PrefersParagraphEnds()
    {
        var first = Words(160);   // ~1 600 characters
        var chunks = Chunker.Split(first + "\n\n" + Words(160));
        Assert.Equal(first, chunks[0]);
    }

    [Fact]
    public void Chunker_AWordWithNoSpaces_IsCut_NeverLoops()
    {
        var chunks = Chunker.Split(new string('م', 10_000));
        Assert.True(chunks.Count is > 4 and < 20);
        Assert.All(chunks, c => Assert.InRange(c.Length, 1, Chunker.Size));
    }

    [Fact]
    public void Chunker_NeverSplitsASurrogatePair()
    {
        foreach (var c in Chunker.Split(string.Concat(Enumerable.Repeat("😀", 3000))))
            Assert.Equal(c, System.Text.Encoding.UTF8.GetString(System.Text.Encoding.UTF8.GetBytes(c)));
    }

    [Fact]
    public void Chunker_Empty() => Assert.Empty(Chunker.Split(" \n "));

    [Fact]
    public void Chunker_KeepsThePlaceOfEachPiece()
    {
        var pieces = Chunker.Split([new Piece(Words(150), "صفحة 1"), new Piece(Words(150), "صفحة 2"), new Piece("آخر سطر", "صفحة 3")]);
        Assert.Equal("صفحة 1", pieces[0].Place);
        Assert.Contains(pieces, p => p.Place == "صفحة 2");
        Assert.Contains("آخر سطر", pieces[^1].Text);
    }

    private static float[] V(params float[] v) => v;

    [Fact]
    public void Index_CosineOrder()
    {
        var ix = new VectorIndex();
        ix.Add("a", 0, V(1, 0, 0));
        ix.Add("a", 1, V(0.9f, 0.1f, 0));
        ix.Add("b", 0, V(0, 1, 0));
        var top = ix.Top(V(1, 0, 0), 2, 0f);
        Assert.Equal([("a", 0), ("a", 1)], top.Select(t => (t.SourceId, t.ChunkNo)));
        Assert.True(top[0].Score > top[1].Score);
    }

    [Fact]
    public void Index_Threshold()
    {
        var ix = new VectorIndex();
        ix.Add("a", 0, V(1, 0, 0));
        ix.Add("b", 0, V(0, 1, 0));
        Assert.Single(ix.Top(V(1, 0, 0), 4, 0.45f));
        Assert.Empty(ix.Top(V(0, 0, 1), 4, 0.45f));
    }

    [Fact]
    public void Index_Normalizes()
    {
        var ix = new VectorIndex();
        ix.Add("a", 0, V(50, 0, 0));
        Assert.Equal(1f, ix.Top(V(0.01f, 0, 0), 1, 0)[0].Score, 2);
    }

    [Fact]
    public void Index_BadVectors_AreRefused()
    {
        var ix = new VectorIndex();
        Assert.False(ix.Add("a", 0, V(0, 0, 0)));
        Assert.False(ix.Add("a", 0, V(float.NaN, 1, 0)));
        Assert.True(ix.Add("a", 0, V(1, 0, 0)));
        Assert.False(ix.Add("a", 1, V(1, 0)));        // another size
        Assert.Empty(ix.Top(V(1, 0), 1, 0));
        Assert.Equal(1, ix.Count);
    }

    [Fact]
    public void Index_RoundTrip()
    {
        var ix = new VectorIndex();
        ix.Add("a", 3, V(0.6f, 0.8f, 0));
        var back = VectorIndex.Read(ix.Write())!;
        var hit = Assert.Single(back.Top(V(0.6f, 0.8f, 0), 1, 0.9f));
        Assert.Equal(("a", 3), (hit.SourceId, hit.ChunkNo));
        Assert.Null(VectorIndex.Read([1, 2, 3]));
    }

    private static Source Src(string label, bool his) => Source.New(SourceKind.Web, label, "https://example.com/" + label, his, Now);

    [Fact]
    public void Library_HisFilesInHisBox()
    {
        var pub = Src("صفحة", false);
        var mine = Src("ملفّو", true);
        Assert.True(Lib().Add(pub));
        Assert.True(Lib().Add(mine));
        Assert.True(Lib().SetPieces(mine.Id, [new Piece("نص خاص", null)]));
        Assert.True(Lib().SetNote(mine.Id, 0, "ملاحظة", [1f, 0f]));
        Assert.All(Hers.Names(), n => Assert.Contains(pub.Id, n));
        Assert.All(His.Names(), n => Assert.Contains(mine.Id, n));
        Assert.Equal(2, Lib().All().Count);
    }

    [Fact]
    public void Library_NotesAndCheckpoint_SurviveANewStore()
    {
        var s = Src("ص", false);
        Lib().Add(s);
        Lib().SetPieces(s.Id, [new Piece("أول", "صفحة 1"), new Piece("تاني", "صفحة 2")]);
        Assert.Equal((2, 0), (Lib().Find(s.Id)!.Chunks, Lib().Find(s.Id)!.Done));
        Assert.True(Lib().SetNote(s.Id, 0, "ملاحظة أولى", [1f, 0f]));
        var back = Lib().Find(s.Id)!;
        Assert.Equal(1, back.Done);
        Assert.Equal(["ملاحظة أولى", null], Lib().Notes(s.Id));
        Assert.Equal("صفحة 2", Lib().Pieces(s.Id)[1].Place);
        Assert.Equal(1, Lib().Index().Count);
        Assert.True(Lib().SetNote(s.Id, 1, null, [0f, 1f]));     // her note could not be written: the piece is still found by meaning
        Assert.Equal(2, Lib().Find(s.Id)!.Done);
        Assert.Equal(2, Lib().Index().Count);
    }

    [Fact]
    public void Library_NoVectorYet_IsKeptToIndexLater()
    {
        var s = Src("ص", false);
        Lib().Add(s);
        Lib().SetPieces(s.Id, [new Piece("أول", null), new Piece("تاني", null)]);
        Lib().SetNote(s.Id, 0, "ملاحظة", null);
        Assert.Equal(1, Lib().Find(s.Id)!.Done);
        Assert.Equal([0], Lib().Unindexed(s.Id));
        Assert.True(Lib().SetVector(s.Id, 0, [1f, 0f]));
        Assert.Empty(Lib().Unindexed(s.Id));
    }

    [Fact]
    public void Library_Delete_TakesEverythingOfIt()
    {
        var s = Src("ص", false);
        var other = Src("غيرها", false);
        Lib().Add(s);
        Lib().Add(other);
        Lib().SetPieces(s.Id, [new Piece("أول", null)]);
        Lib().SetNote(s.Id, 0, "م", [1f, 0f]);
        Assert.True(Lib().Delete(s.Id));
        Assert.Equal([other.Id], Lib().All().Select(x => x.Id));
        Assert.DoesNotContain(Hers.Names(), n => n.Contains(s.Id));
        Assert.False(Lib().Delete(s.Id));
    }

    /// <summary>Review I6: what a write left behind after the delete goes with the next one, from both boxes.</summary>
    [Fact]
    public void Library_DeleteAgain_TakesWhatWasWrittenAfter()
    {
        var s = Src("ص", true);
        Lib().Add(s);
        Assert.True(Lib().Delete(s.Id));
        His.Write("lib-" + s.Id + "-notes", [1]);
        Assert.False(Lib().Gone(s.Id));
        Assert.True(Lib().Delete(s.Id));
        Assert.True(Lib().Gone(s.Id));
        Assert.DoesNotContain(His.Names(), n => n.Contains(s.Id));
    }

    [Fact]
    public void Library_Delete_SaysSo_WhenAFileStays()
    {
        var s = Src("ص", false);
        Lib().Add(s);
        Lib().SetPieces(s.Id, [new Piece("أول", null)]);
        using var held = new FileStream(Path.Combine(_dir, "learn", "lib-" + s.Id + "-pieces.enc"), FileMode.Open, FileAccess.Read, FileShare.Read);
        if (OperatingSystem.IsWindows()) Assert.False(Lib().Delete(s.Id));
    }

    [Fact]
    public void Library_Sweep_TakesOrphansOnly()
    {
        var s = Src("ص", false);
        Lib().Add(s);
        Lib().SetPieces(s.Id, [new Piece("أول", null)]);
        Hers.Write("lib-0123456789ab-notes", [1]);
        His.Write("lib-0123456789ac-pieces", [1]);
        Hers.Write("skill-0123456789ab", [1]);
        // a source whose own file is there but cannot be opened right now is not an orphan
        Hers.Write("lib-0123456789ad", [1]);
        Hers.Write("lib-0123456789ad-notes", [1]);
        Assert.Equal(2, Lib().Sweep());
        Assert.DoesNotContain(Hers.Names().Concat(His.Names()), n => n.Contains("0123456789ab") && n.StartsWith("lib-") || n.Contains("0123456789ac"));
        Assert.Contains("skill-0123456789ab", Hers.Names());
        Assert.Contains("lib-0123456789ad-notes", Hers.Names());
        Assert.Single(Lib().Pieces(s.Id));
    }

    /// <summary>Review I2: a long reading (a recording, a scan) goes on where it stopped, and shows how far it is.</summary>
    [Fact]
    public void Library_ReadSoFar_IsKept_ThenGoes()
    {
        var s = Src("ص", true);
        Lib().Add(s);
        Assert.Empty(Lib().ReadSoFar(s.Id).Parts);
        Assert.True(Lib().SetReadSoFar(s.Id, new ReadParts(4, ["أول", null])));
        Assert.Equal((4, 2), (Lib().ReadSoFar(s.Id).Total, Lib().ReadSoFar(s.Id).Parts.Count));
        Assert.Contains(His.Names(), n => n.EndsWith("-read"));
        Assert.True(Lib().SetPieces(s.Id, [new Piece("أول", null)]));
        Assert.Empty(Lib().ReadSoFar(s.Id).Parts);
        Assert.True(Lib().SetReadSoFar(s.Id, new ReadParts(4, ["أول"])));
        Assert.True(Lib().Delete(s.Id));
        Assert.Empty(His.Names());
        Assert.False(Lib().SetReadSoFar(s.Id, new ReadParts(4, ["أول"])));   // never after the delete
    }

    [Theory]
    [InlineData(3, "ok")]
    [InlineData(4, "not-failed")]
    public void Retry_AFailedTest_IsAskedAgain(int quiz, string code)
    {
        var s = Src("ص", false);
        Lib().Add(s);
        Lib().Update(s.Id, x => x with { State = SourceState.Ready, Quiz = quiz });
        Assert.Equal(code, Lib().Retry(s.Id));
    }

    [Fact]
    public async Task Library_ManyWritersAtOnce_LoseNothing()
    {
        var s = Src("ص", false);
        var lib = Lib();
        lib.Add(s);
        lib.SetPieces(s.Id, [.. Enumerable.Range(0, 24).Select(i => new Piece("مقطع " + i, null))]);
        await Task.WhenAll(Enumerable.Range(0, 24).Select(i => Task.Run(() => Assert.True(i % 2 == 0 ? lib.SetNote(s.Id, i, "م" + i, [1f, i]) : lib.SetVector(s.Id, i, [1f, i])))));
        Assert.Equal(24, lib.Index().Count);
        Assert.Equal(12, lib.Notes(s.Id).Count(n => n is not null));
    }

    [Fact]
    public void Library_BadIdsAreNothing()
    {
        Assert.Null(Lib().Find("../x"));
        Assert.False(Lib().Delete(""));
        Assert.Empty(Lib().Pieces("zzz"));
        Assert.False(Lib().SetNote("0123456789ab", 0, "x", null));
    }

    [Fact]
    public void Library_Update_KeepsTheRest()
    {
        var s = Src("ص", false);
        Lib().Add(s);
        Assert.True(Lib().Update(s.Id, x => x with { Summary = "سطر", State = SourceState.Ready }));
        var b = Lib().Find(s.Id)!;
        Assert.Equal(("سطر", SourceState.Ready, s.Label), (b.Summary, b.State, b.Label));
    }

    // ---- 0.32.0: a file that kills her Mind is tried twice (the count is on disk before the file is opened) ----

    [Fact]
    public void BeginRead_TwoCrashes_ThenRefused()
    {
        var s = Source.New(SourceKind.Pdf, "x", @"C:\x.pdf", his: true, Now);
        Assert.True(Lib().Add(s));
        Assert.Equal(ReadStart.Go, Lib().BeginRead(s.Id));        // then a crash: no EndRead
        Assert.Equal((1, SourceState.Studying), (Lib().Find(s.Id)!.Tries, Lib().Find(s.Id)!.State));   // on disk before the read
        Assert.Equal(ReadStart.Go, Lib().BeginRead(s.Id));
        Assert.Equal(ReadStart.TooMany, Lib().BeginRead(s.Id));
        Assert.Equal(Library.MaxTries, Lib().Find(s.Id)!.Tries);
        Assert.Equal(ReadStart.Busy, Lib().BeginRead("0123456789ab"));   // not there
    }

    [Theory]
    [InlineData("end")]
    [InlineData("progress")]
    [InlineData("pieces")]
    [InlineData("retry")]
    public void EndRead_Progress_AndRetry_StartOver(string how)
    {
        var s = Source.New(SourceKind.Pdf, "x", @"C:\x.pdf", his: true, Now);
        Assert.True(Lib().Add(s));
        Lib().BeginRead(s.Id);
        Lib().BeginRead(s.Id);
        Assert.Equal(2, Lib().Find(s.Id)!.Tries);
        Assert.True(how switch
        {
            "end" => Lib().EndRead(s.Id),
            "progress" => Lib().SetReadSoFar(s.Id, new ReadParts(4, ["أول"])),
            "pieces" => Lib().SetPieces(s.Id, [new Piece("أول", null)]),
            _ => Lib().Update(s.Id, x => x with { State = SourceState.Failed }) && Lib().Retry(s.Id) == Library.Given,
        });
        Assert.Equal(0, Lib().Find(s.Id)!.Tries);
    }

    /// <summary>Her eyes' crash counts too: the scan is still known as a scan, so the next start does not read its text again and
    /// call that a good end.</summary>
    [Fact]
    public void BeginRead_AScanStaysAScan()
    {
        var s = Source.New(SourceKind.Pdf, "x", @"C:\x.pdf", his: true, Now) with { Problem = ReadCode.Scanned };
        Assert.True(Lib().Add(s));
        Assert.Equal(ReadStart.Go, Lib().BeginRead(s.Id));
        Assert.Equal(ReadCode.Scanned, Lib().Find(s.Id)!.Problem);
        Lib().Update(s.Id, x => x with { Problem = ReadCode.NoEyes });
        Assert.Equal(ReadStart.Go, Lib().BeginRead(s.Id));
        Assert.Null(Lib().Find(s.Id)!.Problem);
    }

    private sealed class Refusing(ISecretBox inner) : ISecretBox
    {
        public byte[]? Read(string name) => inner.Read(name);
        public void Write(string name, ReadOnlySpan<byte> data) => throw new IOException("held");
        public void Delete(string name) => inner.Delete(name);
        public IReadOnlyList<string> Names() => inner.Names();
    }

    [Fact]
    public void BeginRead_BoxRefuses_DoesNotCount()
    {
        var s = Source.New(SourceKind.Pdf, "x", @"C:\x.pdf", his: true, Now);
        Assert.True(Lib().Add(s));
        Assert.Equal(ReadStart.Busy, new Library(Hers, new Refusing(His)).BeginRead(s.Id));
        Assert.Equal((0, SourceState.Queued), (Lib().Find(s.Id)!.Tries, Lib().Find(s.Id)!.State));
    }

    [Fact]
    public void OldSource_WithoutTries_ReadsZero()
    {
        Hers.Write("lib-0123456789ab", System.Text.Encoding.UTF8.GetBytes("""{"id":"0123456789ab","kind":"pdf","label":"x","his":false,"chunks":0,"done":0,"summary":null,"ref":"x","state":"queued"}"""));
        Assert.Equal(0, Lib().Find("0123456789ab")!.Tries);
        Assert.Equal(ReadStart.Go, Lib().BeginRead("0123456789ab"));
        Assert.Equal(1, Lib().Find("0123456789ab")!.Tries);
    }
}
