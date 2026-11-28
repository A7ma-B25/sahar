using System.Security.Cryptography;
using System.Text;

namespace Sahar.Core.Mind.Models;

/// <summary>0.19 review: the files the 0.18 finder hashed and found wrong, kept across her restarts (a broken 20 GB file is
/// not hashed again each time she starts). Keys are SHA-256 of path, size and write time: no path is stored.</summary>
public sealed class BadFiles(string path)
{
    public static string Key(string file, long size, DateTime writeUtc) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(file.ToLowerInvariant() + "|" + size.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" + writeUtc.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture))));

    private HashSet<string> Read()
    {
        try { return File.Exists(path) ? File.ReadAllLines(path).Where(l => l.Length == 64).ToHashSet(StringComparer.Ordinal) : []; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    public bool Has(string key) => Read().Contains(key);

    public void Add(string key)
    {
        var all = Read();
        if (!all.Add(key)) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllLines(path, all.TakeLast(50));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
