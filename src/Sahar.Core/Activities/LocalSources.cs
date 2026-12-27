using System.Globalization;
using System.Text.Json;

namespace Sahar.Core.Activities;

/// <summary>Explorer's copy (spec 0.13 §2 File copy): our own smoothed pace from the dialog's percentage, so the time
/// left is steady; a stall (no progress for 5 s) has no time left; 100 %, or the dialog gone after progress, is done.</summary>
public sealed class CopyPace
{
    public static readonly TimeSpan Stall = TimeSpan.FromSeconds(5);
    private double? _rate, _last;
    private DateTimeOffset _lastAt, _movedAt;

    public double Percent => _last ?? 0;
    public bool Done { get; private set; }
    public TimeSpan? Left { get; private set; }

    public void Sample(double percent, DateTimeOffset t)
    {
        if (_last is { } last && t > _lastAt)
        {
            double dt = (t - _lastAt).TotalSeconds;
            if (percent > last)
            {
                double r = (percent - last) / dt;
                _rate = _rate is { } old ? 0.3 * r + 0.7 * old : r;
                _movedAt = t;
            }
        }
        else _movedAt = t;
        _last = percent;
        _lastAt = t;
        if (percent >= 100) { Done = true; Left = TimeSpan.Zero; return; }
        Left = _rate is { } rate && rate > 0 && t - _movedAt < Stall ? TimeSpan.FromSeconds((100 - percent) / rate) : null;
    }

    /// <summary>The dialog closed.</summary>
    public void Gone()
    {
        if (_last is not null) Done = true;
    }
}

/// <summary>«وإنت غايب» (spec 0.13 §2): kinds, counts and times only.</summary>
public sealed record AwaySummary(TimeSpan Away, IReadOnlyList<(ActivityKind Kind, int Count, DateTimeOffset Last)> Rows, int More, int Total);

public sealed class AwayLog
{
    public static readonly TimeSpan MinAway = TimeSpan.FromMinutes(2);
    public const int MaxRows = 5;
    private DateTimeOffset? _since;
    private readonly List<(ActivityKind Kind, DateTimeOffset At)> _notes = [];

    public bool Locked => _since is not null;

    public void Lock(DateTimeOffset t)
    {
        _since ??= t;
        _notes.Clear();
    }

    /// <summary>Only what fullscreen keeps for «وإنت غايب» (finishes, the quiet alerts) is noted (review 0.13 #5).</summary>
    public void Note(ActivityKind kind, DateTimeOffset t, WeatherAlert? alert = null)
    {
        if (_since is not null && Knock.Decide(kind, Sahar.Core.Brain.FullscreenWhere.Hers, alert) == FullscreenAct.Keep) _notes.Add((kind, t));
    }

    /// <summary>The summary when the lock lasted ≥ 2 min and something happened; null otherwise. Once.</summary>
    public AwaySummary? Unlock(DateTimeOffset t)
    {
        if (_since is not { } since) return null;
        _since = null;
        var notes = _notes.ToList();
        _notes.Clear();
        if (t - since < MinAway || notes.Count == 0) return null;
        var rows = notes.GroupBy(n => n.Kind).Select(g => (g.Key, g.Count(), g.Max(n => n.At))).OrderByDescending(r => r.Item3).ToList();
        return new AwaySummary(t - since, rows.Take(MaxRows).ToList(), Math.Max(0, rows.Count - MaxRows), notes.Count);
    }
}

/// <summary>
/// Screen time (spec 0.13 §2): seconds per app per day while you are there (not idle, not locked; a playing video
/// counts), in <c>usage\YYYY-MM-DD.json</c>, kept forever. App names only (no paths, no titles).
/// </summary>
public sealed class ScreenTime(string folder)
{
    private DateOnly? _day;
    private Dictionary<string, double> _apps = [];

    public static bool Counts(bool idle, bool locked, bool videoPlaying) => !locked && (!idle || videoPlaying);

    /// <summary>A day's total from its file (null when there is none).</summary>
    public static TimeSpan? TotalOf(string folder, DateOnly day)
    {
        var file = Path.Combine(folder, day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".json");
        try
        {
            if (!File.Exists(file)) return null;
            using var doc = JsonDocument.Parse(File.ReadAllBytes(file));
            double sum = 0;
            if (doc.RootElement.TryGetProperty("apps", out var apps) && apps.ValueKind == JsonValueKind.Object)
                foreach (var p in apps.EnumerateObject()) if (p.Value.TryGetDouble(out var v)) sum += v;
            return TimeSpan.FromSeconds(sum);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return null; }
    }

    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["msedge"] = "Edge", ["ms-teams"] = "Teams", ["explorer"] = "الملفات", ["winword"] = "Word", ["excel"] = "Excel",
        ["powerpnt"] = "PowerPoint", ["windowsterminal"] = "Terminal", ["wt"] = "Terminal",
    };

    /// <summary>The name shown for a program (its file name, no path).</summary>
    public static string AppName(string exePath)
    {
        var name = Path.GetFileNameWithoutExtension(exePath.Replace('\\', '/').Split('/')[^1]);
        if (Names.TryGetValue(name, out var known)) return known;
        return name.Length == 0 ? "?" : char.ToUpperInvariant(name[0]) + name[1..];
    }

    public void Add(string app, TimeSpan span, DateTimeOffset now)
    {
        Day(now);
        _apps[app] = _apps.GetValueOrDefault(app) + span.TotalSeconds;
    }

    public IReadOnlyList<(string App, TimeSpan Time)> Today(DateTimeOffset now)
    {
        Day(now);
        return _apps.OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal)
            .Select(p => (p.Key, TimeSpan.FromSeconds(Math.Round(p.Value)))).ToList();
    }

    public TimeSpan Total(DateTimeOffset now) => TimeSpan.FromSeconds(Math.Round(Today(now).Sum(a => a.Time.TotalSeconds)));

    public void Save()
    {
        if (_day is not { } day) return;
        if (_unread) Join(day, tries: 1);
        if (_unread) return;   // 1أ: still held: these minutes wait, the day's file is not written over
        try
        {
            using var s = new MemoryStream();
            using (var w = new Utf8JsonWriter(s))
            {
                w.WriteStartObject();
                w.WriteStartObject("apps");
                foreach (var (k, v) in _apps) w.WriteNumber(k, Math.Round(v));
                w.WriteEndObject();
                w.WriteEndObject();
            }
            Tools.HeldFile.Write(FileFor(day), s.ToArray());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private string FileFor(DateOnly d) => Path.Combine(folder, d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + ".json");

    private void Day(DateTimeOffset now)
    {
        var day = DateOnly.FromDateTime(now.Date);
        if (_day == day) return;
        if (_day is not null) Save();
        _day = day;
        _apps = [];
        Join(day);
    }

    /// <summary>The day's file was there and could not be read: its minutes are added once it can.</summary>
    private bool _unread;

    private void Join(DateOnly day, int tries = 3)
    {
        if (Tools.HeldFile.Read(FileFor(day), out _unread, tries) is not { } text) return;
        var read = new Dictionary<string, double>();
        try
        {
            using var doc = JsonDocument.Parse(text);
            if (doc.RootElement.TryGetProperty("apps", out var apps) && apps.ValueKind == JsonValueKind.Object)
                foreach (var p in apps.EnumerateObject()) if (p.Value.TryGetDouble(out var v)) read[p.Name] = v;
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { Tools.HeldFile.KeepBad(FileFor(day), text); return; }
        foreach (var (app, s) in read) _apps[app] = _apps.GetValueOrDefault(app) + s;
    }
}

/// <summary>Small system facts (spec 0.13 §2 System).</summary>
public static class SystemNow
{
    /// <summary>Time to a full battery from Windows' battery report (mWh, mW); null when not charging or full.</summary>
    public static TimeSpan? ToFull(int remainingMWh, int fullMWh, int rateMW) =>
        rateMW > 0 && fullMWh > remainingMWh ? TimeSpan.FromHours((fullMWh - remainingMWh) / (double)rateMW) : null;

    /// <summary>The app's name from its camera/mic consent key: a package family ("Microsoft.WindowsCamera_8wekyb3d8bbwe")
    /// or a non-packaged path with '#' for '\'. Shown only, never logged.</summary>
    public static string AppName(string consentKey)
    {
        if (consentKey.Contains('#')) return ScreenTime.AppName(consentKey.Replace('#', '\\'));
        var family = consentKey.Split('_')[0];
        return family.Split('.')[^1];
    }
}

/// <summary>A file on her shelf: its path (no copy) and when it came.</summary>
public sealed record ShelfItem(string Path, DateTimeOffset Added);

/// <summary>Her shelf (spec 0.13 §2 Shelf): paths in shelf.json; missing files drop out by themselves.</summary>
public sealed class Shelf
{
    public const int Max = 40;
    private readonly string _path;
    private readonly List<ShelfItem> _items;

    public Shelf(string jsonPath)
    {
        _path = jsonPath;
        _items = Load(out _unread);
    }

    /// <summary>1أ: the list was there and could not be read: what is on it is put back before the next save.</summary>
    private bool _unread;

    private List<ShelfItem> Load(out bool unread, int tries = 3)
    {
        var items = new List<ShelfItem>();
        if (Tools.HeldFile.Read(_path, out unread, tries) is not { } text) return items;
        try
        {
            using var doc = JsonDocument.Parse(text);
            foreach (var e in doc.RootElement.EnumerateArray())
                if (e.ValueKind == JsonValueKind.Object && e.TryGetProperty("path", out var p) && p.GetString() is { Length: > 0 } path)
                    items.Add(new ShelfItem(path, e.TryGetProperty("added", out var a) && a.TryGetDateTimeOffset(out var at) ? at : DateTimeOffset.MinValue));
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException) { Tools.HeldFile.KeepBad(_path, text); return []; }
        return items;
    }

    public IReadOnlyList<ShelfItem> Items => _items;

    public void Add(IEnumerable<string> paths, DateTimeOffset now)
    {
        foreach (var p in paths)
            if (!_items.Any(i => string.Equals(i.Path, p, StringComparison.OrdinalIgnoreCase))) _items.Add(new ShelfItem(p, now));
        if (_items.Count > Max) _items.RemoveRange(0, _items.Count - Max);
        Save();
    }

    public void Remove(string path)
    {
        if (_items.RemoveAll(i => string.Equals(i.Path, path, StringComparison.OrdinalIgnoreCase)) > 0) Save();
    }

    public void Clear()
    {
        _items.Clear();
        _unread = false;   // he emptied it: what could not be read goes too, and the copy kept of a damaged one
        try { File.Delete(_path + ".bad"); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        Save();
    }

    /// <summary>Drops the items whose files are gone; returns how many stay.</summary>
    public int Prune(Func<string, bool> exists)
    {
        if (_items.RemoveAll(i => !exists(i.Path)) > 0) Save();
        return _items.Count;
    }

    private void Save()
    {
        if (_unread)
        {
            var there = Load(out _unread, tries: 1);
            if (_unread) return;   // still held: this session's items wait
            _items.InsertRange(0, there.Where(t => !_items.Any(i => string.Equals(i.Path, t.Path, StringComparison.OrdinalIgnoreCase))));
        }
        try
        {
            using var s = new MemoryStream();
            using (var w = new Utf8JsonWriter(s))
            {
                w.WriteStartArray();
                foreach (var i in _items)
                {
                    w.WriteStartObject();
                    w.WriteString("path", i.Path);
                    w.WriteString("added", i.Added);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }
            Tools.HeldFile.Write(_path, s.ToArray());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

/// <summary>A new screenshot is taken only once its size stops changing.</summary>
public static class Settle
{
    public static bool Stable(long sizeBefore, long sizeNow) => sizeNow > 0 && sizeNow == sizeBefore;
}

/// <summary>Explorer's copy dialog title → its percentage (any language: the first number before a % sign, Latin or
/// Arabic-Indic digits); null when there is none.</summary>
public static partial class CopyTitle
{
    [System.Text.RegularExpressions.GeneratedRegex(@"(\d{1,3})\s*[%\u066A]")]
    private static partial System.Text.RegularExpressions.Regex Pct();

    public static double? Percent(string title)
    {
        var m = Pct().Match(Sahar.Core.Text.Digits.ToLatin(title));
        if (!m.Success) return null;
        int p = int.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture);
        return p <= 100 ? p : null;
    }
}

/// <summary>What a shelf item is (a screenshot, a photo, another file), and its small file actions' names.</summary>
public static class ShelfThings
{
    private static readonly string[] Images = [".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".tif", ".tiff"];

    public static bool IsImage(string path) => Images.Contains(Path.GetExtension(path).ToLowerInvariant());

    public static (ShelfThing Thing, string Ext) Of(string path, string? screenshots)
    {
        var ext = Path.GetExtension(path).TrimStart('.').ToUpperInvariant();
        if (!IsImage(path)) return (ShelfThing.Doc, ext);
        var dir = Dir(path);
        bool shot = screenshots is not null && string.Equals(dir.TrimEnd('\\', '/'), screenshots.TrimEnd('\\', '/'), StringComparison.OrdinalIgnoreCase);
        return (shot ? ShelfThing.Shot : ShelfThing.Photo, ext);
    }

    public static string Label(string path) => Path.GetFileNameWithoutExtension(path.Replace('\\', '/').Split('/')[^1]);

    public static string ZipName(IReadOnlyList<string> paths) => paths.Count == 1 ? Label(paths[0]) + ".zip" : $"رف {HerName.Plain}.zip";

    /// <summary>Zips <paramref name="files"/> into <paramref name="target"/> through a ".part" file: all or nothing.</summary>
    public static bool Zip(IReadOnlyList<string> files, string target)
    {
        var part = target + ".part";
        try
        {
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            using (var zip = System.IO.Compression.ZipFile.Open(part, System.IO.Compression.ZipArchiveMode.Create))
                foreach (var f in files)
                {
                    // Audit 2026-12-12: two files of one name (from two folders) each get their own: «report (2).pdf».
                    var name = Path.GetFileName(f);
                    for (int n = 2; !used.Add(name); n++) name = $"{Path.GetFileNameWithoutExtension(f)} ({n}){Path.GetExtension(f)}";
                    System.IO.Compression.ZipFileExtensions.CreateEntryFromFile(zip, f, name, System.IO.Compression.CompressionLevel.Optimal);
                }
            File.Move(part, target);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            try { File.Delete(part); } catch (Exception) { }
            return false;
        }
    }

    /// <summary>The long side at 1920 (never larger than the original).</summary>
    public static (int W, int H) Shrunk(int w, int h)
    {
        int longest = Math.Max(w, h);
        if (longest <= 1920) return (w, h);
        double k = 1920.0 / longest;
        return ((int)Math.Round(w * k), (int)Math.Round(h * k));
    }

    /// <summary>Next to the original (Windows or POSIX separators, as given).</summary>
    public static string ShrunkPath(string path) => Beside(path, Label(path) + "-صغيرة.jpg");

    public static string Beside(string path, string name)
    {
        int cut = path.LastIndexOfAny(['\\', '/']);
        return cut < 0 ? name : path[..(cut + 1)] + name;
    }

    private static string Dir(string path)
    {
        int cut = path.LastIndexOfAny(['\\', '/']);
        return cut < 0 ? "" : path[..cut];
    }
}

public enum CopyStep { None, Progress, Done, Closed }

public readonly record struct CopyUpdate(CopyStep Step, double Percent, TimeSpan? Left);

/// <summary>
/// Explorer's copy dialog, one at a time (review 0.13 #1): <see cref="Accept"/> a window once; a window that ended
/// (100 %, or closed) is never accepted again, so a dialog that lingers at 100 % can't restart the watch. The engine
/// only reads titles; the decisions are here.
/// </summary>
public sealed class CopyWatch
{
    private nint _window, _ended;
    private CopyPace? _pace;

    public nint Window => _window;
    public CopyPace? Pace => _pace;

    /// <summary>0.17.2: how often the engine looks for the dialog (no global window-show hook any more).</summary>
    public static readonly TimeSpan PollEvery = TimeSpan.FromSeconds(2);

    /// <summary>A dialog to watch: only a VISIBLE one (0.17.2: Explorer keeps a hidden OperationStatusWindow alive and
    /// reuses it; latching onto it read it forever and missed real copies). An ended window is refused while it still
    /// shows, and accepted again once it was seen hidden (the next copy in the same window).</summary>
    public bool Accept(nint window, bool visible = true)
    {
        if (!visible) { if (window != 0 && window == _ended) _ended = 0; return false; }
        if (window == 0 || window == _ended || _window != 0) return false;
        _window = window;
        _pace = new CopyPace();
        return true;
    }

    public CopyUpdate Tick(bool exists, string title, DateTimeOffset now)
    {
        if (_window == 0 || _pace is null) return new(CopyStep.None, 0, null);
        if (!exists)
        {
            _pace.Gone();
            return End(_pace.Done ? CopyStep.Done : CopyStep.Closed);
        }
        if (CopyTitle.Percent(title) is not { } p) return new(CopyStep.None, _pace.Percent, _pace.Left);
        _pace.Sample(p, now);
        return _pace.Done ? End(CopyStep.Done) : new(CopyStep.Progress, p, _pace.Left);
    }

    private CopyUpdate End(CopyStep step)
    {
        var pct = _pace?.Percent ?? 0;
        _ended = _window;
        _window = 0;
        _pace = null;
        return new(step, pct, null);
    }
}

/// <summary>A fetch at most once an hour; a failed one may try again at once (review 0.13 #9).</summary>
public sealed class FetchGate
{
    private DateTimeOffset? _last, _previous;

    public bool TryStart(DateTimeOffset now)
    {
        if (!Sahar.Core.Senses.WeatherRules.ShouldFetch(now, _last)) return false;
        _previous = _last;
        _last = now;
        return true;
    }

    public void Failed() => _last = _previous;

    public void Reset() => _last = _previous = null;
}
