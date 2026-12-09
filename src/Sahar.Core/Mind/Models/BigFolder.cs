namespace Sahar.Core.Mind.Models;

/// <summary>0.34.1 (his «إي», 09/12: «كلشي بدي يكون بالقرص d من نماذج لملفات كبيرة»): moves her big files (the models
/// folder and her ear's) into <c>target\models</c> and <c>target\ear</c>, points her model list at the new places, then
/// writes the pointer note. Her brain must have quit first (its servers hold the files). All or nothing up to the first
/// move: a bad path, too little space or a file in use changes nothing. His own model files elsewhere stay where they
/// are. Codes: ok | bad-path | no-space | in-use | failed.</summary>
public static class BigFolder
{
    public static string Move(string target, string models, string ear, string pointer, Func<string, long>? free = null)
    {
        try
        {
            if (!Path.IsPathFullyQualified(target) || target.StartsWith(@"\\", StringComparison.Ordinal)) return "bad-path";
            target = Path.GetFullPath(target);
            var pairs = new[] { (From: Path.GetFullPath(models), To: Path.Combine(target, "models")), (From: Path.GetFullPath(ear), To: Path.Combine(target, "ear")) };
            if (pairs.Any(p => Inside(target, p.From) && !Same(p.From, p.To))) return "bad-path";
            var files = pairs.Where(p => !Same(p.From, p.To) && Directory.Exists(p.From))
                .SelectMany(p => Directory.EnumerateFiles(p.From, "*", SearchOption.AllDirectories).Select(f => (p.From, p.To, File: f))).ToList();
            // ponytail: asks for the full size even on the same drive (a rename there needs none); his move is to another drive.
            long need = files.Sum(f => new FileInfo(f.File).Length);
            if ((free ?? Free)(target) < need + (1L << 28)) return "no-space";   // and a quarter GB to spare
            foreach (var f in files)
            {
                try { using var _ = new FileStream(f.File, FileMode.Open, FileAccess.ReadWrite, FileShare.None); }
                catch (IOException) { return "in-use"; }
            }
            foreach (var f in files)
            {
                var dest = Path.Combine(f.To, Path.GetRelativePath(f.From, f.File));
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Move(f.File, dest, overwrite: true);   // across drives .NET copies, then deletes the old one
            }
            var oldModels = pairs[0].From;
            Directory.CreateDirectory(pairs[0].To);
            new ModelRegistry(pairs[0].To).Relocate(oldModels, pairs[0].To);
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(pointer))!);
            File.WriteAllText(pointer, target);
            foreach (var p in pairs)
                try { if (!Same(p.From, p.To) && Directory.Exists(p.From) && !Directory.EnumerateFiles(p.From, "*", SearchOption.AllDirectories).Any()) Directory.Delete(p.From, true); }
                catch (IOException) { }
            return "ok";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return "failed"; }
    }

    private static long Free(string dir)
    {
        try { return new DriveInfo(Path.GetPathRoot(dir)!).AvailableFreeSpace; } catch (Exception) { return 0; }
    }

    private static bool Same(string a, string b) => string.Equals(Path.TrimEndingDirectorySeparator(a), Path.TrimEndingDirectorySeparator(b), StringComparison.OrdinalIgnoreCase);

    private static bool Inside(string path, string folder) =>
        Same(path, folder) || path.StartsWith(Path.TrimEndingDirectorySeparator(folder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);

    /// <summary>Whether <paramref name="path"/> is in <paramref name="folder"/> or below it.</summary>
    public static bool Under(string path, string folder) => Inside(Path.GetFullPath(path), Path.GetFullPath(folder));
}
