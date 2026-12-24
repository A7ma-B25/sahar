using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Settings;

/// <summary>«امسح كل شي عني» (plan 0.10c Ruling 9): everything inside %AppData%\Sahar goes; the folder stays.</summary>
public sealed class DataEraserTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-erase-").FullName;

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void EraseAll_RemovesFilesAndFolders_KeepsTheFolder()
    {
        File.WriteAllText(Path.Combine(_dir, "settings.json"), "{}");
        File.WriteAllText(Path.Combine(_dir, "notes.json"), "[]");
        var sub = Directory.CreateDirectory(Path.Combine(_dir, "clipboard"));
        File.WriteAllText(Path.Combine(sub.FullName, "1.txt"), "x");
        Assert.Equal(3, DataEraser.EraseAll(_dir));
        Assert.True(Directory.Exists(_dir));
        Assert.Empty(Directory.EnumerateFileSystemEntries(_dir));
    }

    [Fact]
    public void EraseAll_MissingFolder_IsZero() => Assert.Equal(0, DataEraser.EraseAll(Path.Combine(_dir, "nope")));

    /// <summary>The clean-start marker is not her data: without it her next start would also empty the local folder
    /// (logs and the settings app's WebView2 folder, in use while the app restarts her).</summary>
    [Fact]
    public void EraseAll_KeepsWhatItIsAskedToKeep()
    {
        File.WriteAllText(Path.Combine(_dir, CleanStart.MarkerName), "2");
        File.WriteAllText(Path.Combine(_dir, "notes.json"), "[]");
        Assert.Equal(1, DataEraser.EraseAll(_dir, CleanStart.MarkerName));
        Assert.Equal([CleanStart.MarkerName], Directory.EnumerateFileSystemEntries(_dir).Select(Path.GetFileName));
    }

    /// <summary>A file in use stays: the report names it, and a pending marker finishes the job at her next start.</summary>
    [Fact]
    public void Erase_ReportsWhatIsLeft_AndMarksItPending()
    {
        File.WriteAllText(Path.Combine(_dir, "settings.json"), "{}");
        File.WriteAllText(Path.Combine(_dir, "notes.json"), "[]");
        void Delete(string p) { if (Path.GetFileName(p) == "notes.json") throw new IOException("in use"); File.Delete(p); }
        var r = DataEraser.Erase(_dir, [CleanStart.MarkerName], Delete);
        Assert.Equal(1, r.Removed);
        Assert.Equal(["notes.json"], r.Left);
        Assert.True(File.Exists(Path.Combine(_dir, DataEraser.PendingMarker)));
    }

    [Fact]
    public void ResumeIfPending_FinishesAndClearsTheMarker()
    {
        File.WriteAllText(Path.Combine(_dir, "notes.json"), "[]");
        File.WriteAllText(Path.Combine(_dir, DataEraser.PendingMarker), "");
        File.WriteAllText(Path.Combine(_dir, CleanStart.MarkerName), "2");
        var r = DataEraser.ResumeIfPending(_dir, [CleanStart.MarkerName]);
        Assert.NotNull(r);
        Assert.Empty(r!.Left);
        Assert.Equal([CleanStart.MarkerName], Directory.EnumerateFileSystemEntries(_dir).Select(Path.GetFileName));
    }

    // 1أ (5): the second folder (screen time, shelf, lyrics) is part of the same erase: what is stuck there is named too,
    // and goes at her next start.
    private string Local(params string[] names)
    {
        var local = Directory.CreateDirectory(Path.Combine(_dir, "local")).FullName;
        foreach (var n in names) File.WriteAllText(Path.Combine(Directory.CreateDirectory(Path.Combine(local, n)).FullName, "x"), "x");
        File.WriteAllText(Path.Combine(local, "engine.log"), "log");
        return local;
    }

    [Fact]
    public void Erase_WithTheLocalFolder_ErasesItToo_KeepsTheLog()
    {
        var home = Directory.CreateDirectory(Path.Combine(_dir, "home")).FullName;
        File.WriteAllText(Path.Combine(home, "notes.json"), "[]");
        var local = Local("usage", "Shelf");
        var r = DataEraser.Erase(home, [], localFolder: local);
        Assert.Equal((3, 0), (r.Removed, r.Left.Count));
        Assert.Equal(["engine.log"], Directory.EnumerateFileSystemEntries(local).Select(Path.GetFileName));
    }

    /// <summary>The power goes in the middle: everything still to go was named before the first delete.</summary>
    [Fact]
    public void Erase_NamesEverythingBeforeTheFirstDelete()
    {
        var home = Directory.CreateDirectory(Path.Combine(_dir, "home")).FullName;
        foreach (var n in new[] { "a.json", "b.json" }) File.WriteAllText(Path.Combine(home, n), "[]");
        string? named = null;
        DataEraser.Erase(home, [], e => { named ??= File.ReadAllText(Path.Combine(home, DataEraser.PendingMarker)); File.Delete(e); });
        Assert.NotNull(named);
        var names = named.Split('\n');
        Assert.Contains("a.json", names);
        Assert.Contains("b.json", names);
        Assert.Contains("usage", names);   // her second folder is only reached later
        Assert.False(File.Exists(Path.Combine(home, DataEraser.PendingMarker)));
    }

    /// <summary>The copy kept of a damaged shelf, and a half-written one, name his files too.</summary>
    [Fact]
    public void Erase_TakesTheShelfsSideCopiesToo()
    {
        var home = Directory.CreateDirectory(Path.Combine(_dir, "home")).FullName;
        var local = Local();
        foreach (var n in new[] { "shelf.json", "shelf.json.bad", "shelf.json.tmp" }) File.WriteAllText(Path.Combine(local, n), "[]");
        DataEraser.Erase(home, [], localFolder: local);
        Assert.Equal(["engine.log"], Directory.EnumerateFileSystemEntries(local).Select(Path.GetFileName));
    }

    public static bool OnWindows => OperatingSystem.IsWindows();

    [Fact(SkipUnless = nameof(OnWindows), Skip = "only Windows refuses to delete an open file")]
    public void Erase_LocalEntryInUse_IsNamed_AndFinishedAtHerNextStart()
    {
        var home = Directory.CreateDirectory(Path.Combine(_dir, "home")).FullName;
        var local = Local("usage", "Shelf");
        using (new FileStream(Path.Combine(local, "usage", "x"), FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal(["usage"], DataEraser.Erase(home, [], localFolder: local).Left);
        Assert.True(File.Exists(Path.Combine(home, DataEraser.PendingMarker)));
        Assert.Empty(DataEraser.ResumeIfPending(home, [], localFolder: local)!.Left);
        Assert.False(Directory.Exists(Path.Combine(local, "usage")));
        Assert.False(File.Exists(Path.Combine(home, DataEraser.PendingMarker)));
    }

    /// <summary>«امسح كل شي عني»: the whole trials folder goes (his voice, his screen, his days in a trial diary); in use, at her next
    /// start.</summary>
    [Fact]
    public void Erase_TakesTheTrialsFolderToo()
    {
        var home = Directory.CreateDirectory(Path.Combine(_dir, "home")).FullName;
        var local = Local(Path.Combine("diag", "ear"), Path.Combine("diag", "screen"));
        File.WriteAllText(Path.Combine(local, "diag", "note.txt"), "x");
        Assert.Equal(["diag"], DataEraser.Erase(home, [], _ => throw new IOException("in use"), local).Left);
        Assert.True(File.Exists(Path.Combine(local, "diag", "note.txt")));
        Assert.Empty(DataEraser.ResumeIfPending(home, [], localFolder: local)!.Left);
        Assert.Equal(["engine.log"], Directory.EnumerateFileSystemEntries(local).Select(Path.GetFileName));
    }

    /// <summary>The next start finishes what was named, never what he made since.</summary>
    [Fact]
    public void ResumeIfPending_TouchesOnlyWhatWasLeft()
    {
        var home = Directory.CreateDirectory(Path.Combine(_dir, "home")).FullName;
        File.WriteAllText(Path.Combine(home, DataEraser.PendingMarker), "old.json\nusage");
        File.WriteAllText(Path.Combine(home, "old.json"), "[]");
        File.WriteAllText(Path.Combine(home, "notes.json"), "[]");   // written after the erase
        var local = Local("usage", "Shelf");
        Assert.Equal(2, DataEraser.ResumeIfPending(home, [], localFolder: local)!.Removed);
        Assert.True(File.Exists(Path.Combine(home, "notes.json")));
        Assert.True(Directory.Exists(Path.Combine(local, "Shelf")));
        Assert.False(File.Exists(Path.Combine(home, "old.json")));
    }

    [Fact]
    public void ResumeIfPending_WithoutAMarker_DoesNothing()
    {
        File.WriteAllText(Path.Combine(_dir, "notes.json"), "[]");
        Assert.Null(DataEraser.ResumeIfPending(_dir, [CleanStart.MarkerName]));
        Assert.True(File.Exists(Path.Combine(_dir, "notes.json")));
    }
}
