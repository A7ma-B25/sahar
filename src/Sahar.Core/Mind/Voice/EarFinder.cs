using Sahar.Core.Mind.Models;

namespace Sahar.Core.Mind.Voice;

/// <summary>0.34.1: the larger ear he downloaded with his browser, found by its exact size and its name (the browser's
/// «(1)» copies count; unfinished .crdownload/.part files never do). The SHA-256 check comes after, in the Mind.</summary>
public static class EarFinder
{
    public static bool Match(string fileName, long size, WhisperModelPin pin) =>
        size == pin.Bytes && fileName.EndsWith(".bin", StringComparison.OrdinalIgnoreCase)
        && fileName.StartsWith(Path.GetFileNameWithoutExtension(pin.File), StringComparison.OrdinalIgnoreCase);

    /// <summary>The first matching file in these folders (missing or unreadable folders are skipped), or null.</summary>
    public static string? Find(IEnumerable<string> folders, WhisperModelPin pin)
    {
        foreach (var dir in folders)
        {
            try
            {
                if (!Directory.Exists(dir)) continue;
                foreach (var f in new DirectoryInfo(dir).EnumerateFiles("*.bin", SearchOption.TopDirectoryOnly))
                    if (Match(f.Name, f.Length, pin)) return f.FullName;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        return null;
    }

    /// <summary>The larger ear's checked path, or null. Her ear folder first, then <paramref name="folders"/>; a hit is
    /// hashed once (a «*-ok» note keeps the checked copy's key), moved into her ear folder when on the same drive, and a bad
    /// one is remembered and never deleted (it is his). <paramref name="sha256"/> is null while the file cannot be read.</summary>
    public static string? Resolve(IEnumerable<string> folders, string earDir, WhisperModelPin pin, Func<string, string?> sha256)
    {
        try
        {
            Directory.CreateDirectory(earDir);
            var ok = Path.Combine(earDir, "large-ok");
            var bad = new BadFiles(Path.Combine(earDir, "large-bad"));
            foreach (var dir in folders.Prepend(earDir))
            {
                if (Find([dir], pin) is not { } hit) continue;
                if (File.Exists(ok) && File.ReadAllText(ok) == Key(hit)) return hit;
                var key = Key(hit);
                if (bad.Has(key)) continue;
                if (sha256(hit) is not { } sha) continue;   // still being written: tried again later
                if (!string.Equals(sha, pin.Sha256, StringComparison.OrdinalIgnoreCase)) { bad.Add(key); continue; }
                var dest = Path.Combine(earDir, pin.File);
                if (!File.Exists(dest) && string.Equals(Path.GetPathRoot(Path.GetFullPath(hit)), Path.GetPathRoot(Path.GetFullPath(dest)), StringComparison.OrdinalIgnoreCase))
                {
                    File.Move(hit, dest);
                    hit = dest;
                }
                File.WriteAllText(ok, Key(hit));
                return hit;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return null;
    }

    private static string Key(string f)
    {
        var i = new FileInfo(f);
        return BadFiles.Key(i.FullName, i.Length, i.LastWriteTimeUtc);
    }
}
