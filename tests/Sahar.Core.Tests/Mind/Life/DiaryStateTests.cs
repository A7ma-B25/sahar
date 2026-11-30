using Sahar.Core.Mind.Life;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Tests.Mind.Life;

/// <summary>0.26: the engine's diary schedule (dates and counts only), kept in her life box across restarts.</summary>
public sealed class DiaryStateTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-diarystate-").FullName;
    private static readonly DateOnly D = new(2026, 12, 10);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private SecretBox Box() => new(_dir, new TestKeyWrap());

    [Fact]
    public void DiaryState_RoundTrip_AndDefaults()
    {
        Assert.Equal(DiaryState.Empty, DiaryState.Load(Box()));
        var s = DiaryState.Empty with { LastJournalDay = D, NotesDay = D, NotesToday = 2, LastNoteFamily = "warm", TriesDay = D, Tries = 1 };
        Assert.True(DiaryState.Save(Box(), s));
        Assert.Equal(s, DiaryState.Load(Box()));
    }

    [Fact]
    public void DiaryState_CountsBelongToTheirDay()
    {
        var s = DiaryState.Empty with { NotesDay = D, NotesToday = 3, LastNoteFamily = "heat", TriesDay = D, Tries = 2 };
        Assert.Equal(3, s.NotesOn(D));
        Assert.Equal(0, s.NotesOn(D.AddDays(1)));
        Assert.Null(s.FamilyOn(D.AddDays(1)));
        Assert.Equal("heat", s.FamilyOn(D));
        Assert.False(s.MayTry(D));
        Assert.True(s.MayTry(D.AddDays(1)));
        var n = s.Noted(D.AddDays(1), "warm");
        Assert.Equal((1, "warm"), (n.NotesOn(D.AddDays(1)), n.FamilyOn(D.AddDays(1))));
        Assert.Equal(1, DiaryState.Empty.Tried(D).Tries);
        Assert.Equal(2, DiaryState.Empty.Tried(D).Tried(D).Tries);
        Assert.False(DiaryState.Empty.GaveUp(D).MayTry(D));
    }
}
