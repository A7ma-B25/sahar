using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Sahar.Core.Teams;

/// <summary>
/// 2د spec §4.3 step 7 / §4.5: a report file under <c>Documents\Sahar\{folder}\</c> and its line in the reports index beside them.
/// A file is never overwritten (<see cref="FileMode.CreateNew"/>; the same minute gets « (2)» …). The index line holds the type,
/// date, file name and department, never the question: the question stays in the file only.
/// </summary>
public static class ReportFiles
{
    public const string Index = "index.jsonl";

    /// <summary>Writes the page under <paramref name="root"/>\<paramref name="folder"/> and appends its index line; the file name
    /// written, or null when the file could not be written. A failed index append keeps the file (it is never taken back) and
    /// logs <c>team: index failed</c> through <paramref name="log"/>.</summary>
    public static string? Write(string root, string folder, DateTime local, string html, string type, string dept, Action<string>? log = null)
    {
        string name;
        try
        {
            var dir = Path.Combine(root, folder);
            Directory.CreateDirectory(dir);
            var first = TeamHtml.FileName(local);
            name = first;
            FileStream? f = null;
            for (var n = 2; f is null; n++)
            {
                try { f = new FileStream(Path.Combine(dir, name), FileMode.CreateNew, FileAccess.Write); }
                catch (IOException) when (n < 100 && File.Exists(Path.Combine(dir, name)))
                {
                    name = Path.GetFileNameWithoutExtension(first) + " (" + n.ToString(CultureInfo.InvariantCulture) + ").html";
                }
            }
            using (f) f.Write(new UTF8Encoding(false).GetBytes(html));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }

        try { File.AppendAllText(Path.Combine(root, Index), IndexLine(type, new DateTimeOffset(local), name, dept) + "\n", new UTF8Encoding(false)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { log?.Invoke("team: index failed"); }   // a code only: no text, no path
        return name;
    }

    /// <summary><c>{"type","date","file","dept"}</c> on one line; the date as ISO 8601 with its offset.</summary>
    public static string IndexLine(string type, DateTimeOffset at, string file, string dept)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("type", type);
            w.WriteString("date", at.ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture));
            w.WriteString("file", file);
            w.WriteString("dept", dept);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }
}
