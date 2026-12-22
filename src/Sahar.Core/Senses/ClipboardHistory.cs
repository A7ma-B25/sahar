using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sahar.Core.Senses;

public sealed record ClipItem(ClipKind Kind, string? Text, string? ImageFile, int Width, int Height, DateTimeOffset At, bool Secret = false);

/// <summary>
/// The last 20 things you copied (spec §7.2), on this PC only: clipboard.json plus a .bmp per image.
/// Consecutive duplicates collapse. Never throws; a bad file goes to ".bad", an unreadable one is never overwritten.
/// </summary>
public sealed class ClipboardHistory
{
    public const int MaxItems = 20, MaxTextChars = 100_000, MaxImageBytes = 16 * 1024 * 1024;

    private readonly string _folder;
    private readonly List<ClipItem> _items;   // oldest first
    private bool _unread;
    private string? _lastImageHash;

    public ClipboardHistory(string folder)
    {
        _folder = folder;
        _items = [];
        if (!File.Exists(ClearMarker) || Clear()) _items = Load(out _unread);
    }

    public static string DefaultFolder =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Sahar");

    /// <summary>1أ: there while a clear could not finish (a file was in use): the next copy or her next start finishes it.</summary>
    private string ClearMarker => Path.Combine(_folder, "clipboard.clear");

    private string FilePath => Path.Combine(_folder, "clipboard.json");

    public IReadOnlyList<ClipItem> Items => Enumerable.Reverse(_items).ToList();

    public bool AddText(string text, DateTimeOffset at, bool secret = false)
    {
        if (string.IsNullOrWhiteSpace(text) || text.Length > MaxTextChars) return false;
        if (_items.Count > 0 && _items[^1].Text == text) return false;
        FinishClear();
        return Add(new ClipItem(ClipboardRules.KindOf(text), text, null, 0, 0, at, secret));
    }

    /// <param name="dib">The clipboard's CF_DIB bytes (BITMAPINFOHEADER + pixels).</param>
    public bool AddImage(byte[] dib, int w, int h, DateTimeOffset at)
    {
        if (dib.Length == 0 || dib.Length > MaxImageBytes) return false;
        var hash = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(dib));
        if (hash == _lastImageHash) return false;   // the same picture again (held Ctrl+C, a remote session re-announcing)
        _lastImageHash = hash;
        FinishClear();
        try
        {
            Directory.CreateDirectory(_folder);
            var file = Path.Combine(_folder, $"clip-{at.ToUnixTimeMilliseconds()}-{Guid.NewGuid():N}.bmp");
            using (var f = File.Create(file))
            {
                // BITMAPFILEHEADER: "BM", size, 0, 0, offset to pixels (14 + header + palette; header size is the DIB's first DWORD).
                int headerSize = dib.Length >= 4 ? BitConverter.ToInt32(dib, 0) : 40;
                var fh = new byte[14];
                fh[0] = (byte)'B'; fh[1] = (byte)'M';
                BitConverter.GetBytes(14 + dib.Length).CopyTo(fh, 2);
                BitConverter.GetBytes(14 + headerSize).CopyTo(fh, 10);
                f.Write(fh);
                f.Write(dib);
            }
            return Add(new ClipItem(ClipKind.Image, null, file, w, h, at));
        }
        catch (IOException) { return false; }
        catch (UnauthorizedAccessException) { return false; }
    }

    /// <summary>Everything he copied goes, the files themselves (1أ: also when they could not be read at the start, and the
    /// copy kept of a damaged one). False = something is in use and still there; what was cleared never comes back with the
    /// next copy.</summary>
    public bool Clear()
    {
        _items.Clear();
        _unread = false;   // nothing on disk is waiting to be joined any more
        _lastImageHash = null;
        bool gone = true;
        try
        {
            if (!Directory.Exists(_folder)) return true;
            foreach (var f in Directory.EnumerateFiles(_folder, "clip-*.bmp").Concat([FilePath, FilePath + ".tmp", FilePath + ".bad"]).ToList())
            {
                try { File.Delete(f); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { gone = false; }
            }
            if (gone) File.Delete(ClearMarker);
            else File.WriteAllText(ClearMarker, "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        return gone;
    }

    /// <summary>Before something new is written. What still cannot go is written over; then nothing is left to finish.</summary>
    private void FinishClear()
    {
        if (_items.Count > 0 || !File.Exists(ClearMarker)) return;
        var hash = _lastImageHash;
        Clear();
        _lastImageHash = hash;
    }

    private bool Add(ClipItem item)
    {
        if (_unread)
        {
            var onDisk = Load(out _unread);
            if (!_unread) _items.InsertRange(0, onDisk);
        }
        _items.Add(item);
        while (_items.Count > MaxItems) { DeleteImage(_items[0]); _items.RemoveAt(0); }
        if (!_unread) Save();
        return true;
    }

    private static void DeleteImage(ClipItem i)
    {
        if (i.ImageFile is null) return;
        try { File.Delete(i.ImageFile); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    private List<ClipItem> Load(out bool unread)
    {
        unread = false;
        string text;
        try
        {
            if (!File.Exists(FilePath)) return [];
            text = File.ReadAllText(FilePath);
        }
        catch (IOException) { unread = true; return []; }
        catch (UnauthorizedAccessException) { unread = true; return []; }
        try
        {
            return JsonSerializer.Deserialize(text, ClipJson.Default.ListClipItem)?.Where(i => i is not null).ToList() ?? [];
        }
        catch (JsonException)
        {
            try { File.WriteAllText(FilePath + ".bad", text); } catch (IOException) { } catch (UnauthorizedAccessException) { }
            return [];
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(_folder);
            string tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(_items.Where(i => !i.Secret).ToList(), ClipJson.Default.ListClipItem));
            if (File.Exists(FilePath)) File.Replace(tmp, FilePath, destinationBackupFileName: null);
            else File.Move(tmp, FilePath);
            File.Delete(ClearMarker);   // what he cleared was written over: from here on it is his new history
        }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true)]
[JsonSerializable(typeof(List<ClipItem>))]
internal sealed partial class ClipJson : JsonSerializerContext;
