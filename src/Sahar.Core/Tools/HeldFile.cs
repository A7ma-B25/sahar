namespace Sahar.Core.Tools;

/// <summary>1أ: her small local files. One another program holds this moment (an antivirus, a backup) is not an empty one, and a damaged
/// one is copied to <c>.bad</c> before anything is written in its place.</summary>
public static class HeldFile
{
    /// <summary>The text; null when there is no file, or (<paramref name="unread"/>) when it is there and could not be read after
    /// <paramref name="tries"/> tries a tenth of a second apart: nothing may be saved over it then.</summary>
    public static string? Read(string path, out bool unread, int tries = 3)
    {
        unread = false;
        for (int i = 1; ; i++)
        {
            try { return File.Exists(path) ? File.ReadAllText(path) : null; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (i >= tries) { unread = true; return null; }
                Thread.Sleep(100);
            }
        }
    }

    public static void KeepBad(string path, string text)
    {
        try { File.WriteAllText(path + ".bad", text); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>Written beside, then swapped in: a crash leaves the old file or the new one, never half. Throws like File.</summary>
    public static void Write(string path, byte[] data)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
        File.WriteAllBytes(path + ".tmp", data);
        File.Move(path + ".tmp", path, overwrite: true);
    }
}
