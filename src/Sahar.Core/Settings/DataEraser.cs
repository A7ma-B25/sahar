namespace Sahar.Core.Settings;

/// <summary>What «امسح كل شي عني» did: how many entries went, and the names of those still there (in use).</summary>
public sealed record EraseReport(int Removed, IReadOnlyList<string> Left);

/// <summary>
/// «امسح كل شي عني» (plan 0.10c Ruling 9): deletes everything inside her data folder (settings, notes, clipboard, life,
/// and since 0.14 the Mind's <c>mind\</c>, crypto-shredded key first),
/// not the folder itself and not the entries asked to be kept. Something in use stays, is named in the report, and a
/// pending marker finishes the job at her next start (review fix 2026-11-13). Never throws.
/// </summary>
public static class DataEraser
{
    public const string PendingMarker = "erase-pending";

    /// <summary>The Mind's personal folder inside her data folder (spec 0.14 §7.8).</summary>
    public const string MindFolder = "mind";

    /// <summary>0.27: the jobs' ledger folder (encrypted; «انسي كل شي» and «امسح كل شي عني» shred it, key first).</summary>
    public const string JobsFolder = "jobs";

    /// <summary>0.26: her inner life's folder (the diary's own box inside it, and her own things).</summary>
    public const string LifeFolder = "life";

    /// <summary>The trials on his laptop, in <c>%LOCALAPPDATA%\Sahar</c>.</summary>
    public const string DiagFolder = "diag";

    /// <summary>His voice read aloud for the hearing check (<c>tools/ear/record.ps1</c>), plain WAVs.</summary>
    public static readonly string EarCheckFolder = Path.Combine(DiagFolder, "ear");

    /// <summary>0.28: her skills and what she studied from public sources: no forget and no erase touches them (owner 30/11).</summary>
    public const string LearnFolder = "learn";

    /// <summary>0.28: what she keeps of his own files (its own key): both «انسي كل شي» and «امسح كل شي عني» shred it.</summary>
    public static string HisLearnFolder(string learnFolder) => Path.Combine(learnFolder, "his");

    /// <summary>
    /// «انسي كل شي» (spec §7.8; owner 30/11, 0.26): erases what is about him — her memory of him (the mind box) and the
    /// diary she wrote from his days (its own box) — each key first, then its files. What she acquired herself (the life
    /// box: «شو تغيّر فيني», and from 0.27 her skills, library and looks) is never touched. The diary then starts again
    /// with a first page dated today holding one fixed line, written here (never by the model). 0.32 (owner decision 4):
    /// <paramref name="jobsFolder"/>, all her research, goes too.
    /// </summary>
    public static void ForgetAll(string mindFolder, string lifeFolder, DateTimeOffset now, bool english,
        Sahar.Core.Mind.Memory.IKeyWrap wrap, Action<string>? deleting = null, string? learnFolder = null, string? jobsFolder = null)
    {
        Shred(new Sahar.Core.Mind.Memory.SecretBox(mindFolder, wrap), deleting);
        if (learnFolder is not null) Shred(new Sahar.Core.Mind.Memory.SecretBox(HisLearnFolder(learnFolder), wrap), deleting);
        var diary = Sahar.Core.Mind.Life.JournalStore.DiaryFolder(lifeFolder);
        Shred(new Sahar.Core.Mind.Memory.SecretBox(diary, wrap), deleting);
        if (jobsFolder is not null) Shred(new Sahar.Core.Mind.Memory.SecretBox(jobsFolder, wrap), deleting);
        Sahar.Core.Mind.Life.JournalStore.Open(lifeFolder, wrap).NewBook(DateOnly.FromDateTime(now.DateTime), now, english);
    }

    private static void Shred(Sahar.Core.Mind.Memory.SecretBox box, Action<string>? deleting)
    {
        if (deleting is not null) box.Deleting += deleting;
        try { box.ForgetAll(); }
        catch (Sahar.Core.Mind.Memory.MindStoreException) { Sahar.Core.Mind.Memory.SecretBox.Shred(box.Folder, deleting); }   // busy: shred without the lock (the Mind is stopped)
    }

    /// <summary>Owner 24/12/2026 «انسي كل شي»: his voice goes too: what she kept after «سحر» with the words she learned from it (their box in
    /// <paramref name="voiceFolder"/>, key first), and the hearing checks' recordings (every <c>diag\ear…</c> in
    /// <paramref name="localFolder"/>). False: something of it is in use and still there.</summary>
    public static bool ForgetVoice(string voiceFolder, string localFolder, Sahar.Core.Mind.Memory.IKeyWrap wrap)
    {
        Shred(new Sahar.Core.Mind.Memory.SecretBox(voiceFolder, wrap), null);
        var diag = Path.Combine(localFolder, DiagFolder);
        string[] Checks() => Directory.Exists(diag) ? Directory.GetDirectories(diag, "ear*") : [];
        foreach (var check in Checks())
            try { Directory.Delete(check, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return !Directory.Exists(voiceFolder) && Checks().Length == 0;
    }

    /// <summary>1أ: <paramref name="localFolder"/> is her second folder (<c>%LOCALAPPDATA%\Sahar</c>): only the
    /// <see cref="ActivityEntries"/> inside it go (the log stays).</summary>
    public static EraseReport Erase(string folder, IEnumerable<string> keep, Action<string>? delete = null, string? localFolder = null) =>
        Erase(folder, keep, delete, localFolder, only: null);

    private static EraseReport Erase(string folder, IEnumerable<string> keep, Action<string>? delete, string? localFolder, HashSet<string>? only)
    {
        var kept = new HashSet<string>(keep, StringComparer.OrdinalIgnoreCase) { PendingMarker };
        delete ??= DeleteEntry;
        var entries = Entries(folder).Select(e => (Name: Path.GetFileName(e), Path: e)).Where(e => !kept.Contains(e.Name))
            .Concat(localFolder is null ? [] : ActivityEntries.Select(n => (Name: n, Path: Path.Combine(localFolder, n))).Where(e => Path.Exists(e.Path)))
            .Where(e => only is null || only.Contains(e.Name)).ToList();
        var marker = Path.Combine(folder, PendingMarker);
        // Named before the first delete (the second folder too: she reaches it only at her exit): cut in the middle, her next
        // start finishes it.
        if (only is null && Directory.Exists(folder))
            try { File.WriteAllText(marker, string.Join('\n', entries.Select(e => e.Name).Union(ActivityEntries))); }
            catch (Exception) { /* the marker is a courtesy */ }
        int removed = 0;
        var left = new List<string>();
        foreach (var (name, entry) in entries)
        {
            try
            {
                delete(entry);
                if (!IsLearn(entry)) removed++;   // 0.28: hers stays
            }
            catch (Exception)
            {
                left.Add(name);   // in use: the next start finishes it
            }
        }
        try
        {
            if (left.Count > 0) File.WriteAllText(marker, string.Join('\n', left));
            else if (File.Exists(marker)) File.Delete(marker);
        }
        catch (Exception) { /* the marker is a courtesy */ }
        return new EraseReport(removed, left);
    }

    private static List<string> Entries(string folder)
    {
        try { return Directory.Exists(folder) ? [.. Directory.EnumerateFileSystemEntries(folder)] : []; }
        catch (Exception) { return []; }
    }

    /// <summary>Her start: an erase that could not finish last time finishes now. Null when none was pending. Only what the
    /// marker names goes (1أ): what he made since that erase is not part of it.</summary>
    public static EraseReport? ResumeIfPending(string folder, IEnumerable<string> keep, Action<string>? delete = null, string? localFolder = null)
    {
        string names;
        try
        {
            var marker = Path.Combine(folder, PendingMarker);
            if (!File.Exists(marker)) return null;
            names = File.ReadAllText(marker);
        }
        catch (Exception)
        {
            return null;
        }
        var only = names.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Erase(folder, keep, delete, localFolder, only.Count > 0 ? only : null);
    }

    /// <summary>The number of entries removed (kept for older callers).</summary>
    public static int EraseAll(string folder, params string[] keep) => Erase(folder, keep).Removed;

    /// <summary>As above; each step of the Mind folder's shredding is named to <paramref name="deleting"/> (tests).</summary>
    public static int EraseAll(string folder, Action<string>? deleting, params string[] keep) => Erase(folder, keep, e => DeleteEntry(e, deleting)).Removed;

    private static void DeleteEntry(string entry) => DeleteEntry(entry, null);

    private static bool IsLearn(string entry) => string.Equals(Path.GetFileName(entry), LearnFolder, StringComparison.OrdinalIgnoreCase);

    private static void DeleteEntry(string entry, Action<string>? deleting)
    {
        if (IsLearn(entry) && Directory.Exists(entry))
        {
            // 0.28: only what she kept of his files; her skills and her public library stay.
            var his = HisLearnFolder(entry);
            Sahar.Core.Mind.Memory.SecretBox.Shred(his, deleting);
            if (Directory.Exists(his)) Directory.Delete(his, recursive: true);   // in use: named as left, the next start finishes
            return;
        }
        if (Directory.Exists(entry) && string.Equals(Path.GetFileName(entry), MindFolder, StringComparison.OrdinalIgnoreCase))
        {
            // The key goes first: whatever stays behind (a file in use) can never be opened again.
            Sahar.Core.Mind.Memory.SecretBox.Shred(entry, deleting);
            if (!Directory.Exists(entry)) return;
        }
        if (Directory.Exists(entry) && string.Equals(Path.GetFileName(entry), JobsFolder, StringComparison.OrdinalIgnoreCase))
        {
            // 0.27: his questions live here: the key first, like the mind.
            Sahar.Core.Mind.Memory.SecretBox.Shred(entry, deleting);
            if (!Directory.Exists(entry)) return;
        }
        if (Directory.Exists(entry) && string.Equals(Path.GetFileName(entry), LifeFolder, StringComparison.OrdinalIgnoreCase))
        {
            // 0.26: the diary's key and pages first, then her own box, each key first.
            Sahar.Core.Mind.Memory.SecretBox.Shred(Sahar.Core.Mind.Life.JournalStore.DiaryFolder(entry), deleting);
            Sahar.Core.Mind.Memory.SecretBox.Shred(entry, deleting);
            if (!Directory.Exists(entry)) return;
        }
        if (Directory.Exists(entry)) Directory.Delete(entry, recursive: true);
        else File.Delete(entry);
    }

    /// <summary>The activities' local data (0.13): screen time (usage), the shelf's saved images and list, the lyrics
    /// cache; and the hearing check's recordings of his voice; in <c>%LOCALAPPDATA%\Sahar</c>, next to the log, which stays.</summary>
    public static IReadOnlyList<string> ActivityEntries { get; } = ["usage", "Shelf", "lyrics", "shelf.json", "shelf.json.bad", "shelf.json.tmp", BrowserFolder, EarCheckFolder];

    /// <summary>0.32.1: her own search window's WebView2 folder in <c>%LOCALAPPDATA%\Sahar</c> (cookies, cache). Nothing of his.</summary>
    public const string BrowserFolder = "Browser.WebView2";

    /// <summary>0.32.1 «انسي كل شي»: her browser folder goes. Still in use (the window has not quit yet): it stays and is
    /// named in <see cref="EraseReport.Left"/>.</summary>
    public static EraseReport ForgetBrowser(string localFolder, Action<string>? delete = null)
    {
        var path = Path.Combine(localFolder, BrowserFolder);
        if (!Directory.Exists(path)) return new EraseReport(0, []);
        try
        {
            (delete ?? (p => Directory.Delete(p, recursive: true)))(path);
            return new EraseReport(1, []);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new EraseReport(0, [BrowserFolder]); }
    }
}
