using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Mind.Initiative;

/// <summary>A page he asked her to watch. <see cref="Marks"/>: fingerprints of the lines seen so far (no word of the page is kept).
/// <see cref="Stopped"/>: he stopped it (the row stays, nothing is deleted).</summary>
public sealed record Watched(string Id, string Url, string Label, DateTimeOffset Since)
{
    public DateTimeOffset? Stopped { get; init; }
    public DateTimeOffset? Looked { get; init; }
    public string? Marks { get; init; }
    public bool News { get; init; }
    public DateOnly? Told { get; init; }
    public int Failed { get; init; }
    public bool LostSaid { get; init; }
}

public static class WatchRules
{
    public const int Most = 10, MinLine = 15, MostLines = 2000, LabelMax = 60, LostAfter = 3;
    public static readonly TimeSpan Every = TimeSpan.FromHours(6);
    private const int Mark = 8;

    /// <summary>A page's lines as fingerprints, 8 bytes each, base64; short lines (menus, counters) do not count.</summary>
    public static string Marks(string text)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var bytes = new MemoryStream();
        foreach (var raw in text.Split('\n'))
        {
            var line = string.Join(' ', raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            if (line.Length < MinLine || !seen.Add(line)) continue;
            bytes.Write(SHA256.HashData(Encoding.UTF8.GetBytes(line)), 0, Mark);
            if (seen.Count == MostLines) break;
        }
        return Convert.ToBase64String(bytes.ToArray());
    }

    /// <summary>What was seen plus what is there now (the newest kept), and whether something in it was never seen.</summary>
    internal static (string All, bool News) Merge(string? seen, string now)
    {
        var old = List(seen);
        var fresh = List(now);
        var known = old.ToHashSet();
        bool news = fresh.Any(m => !known.Contains(m));
        var current = fresh.ToHashSet();
        long[] all = [.. fresh, .. old.Where(m => !current.Contains(m))];
        return (Convert.ToBase64String(System.Runtime.InteropServices.MemoryMarshal.AsBytes(all.AsSpan(0, Math.Min(all.Length, MostLines * 2)))), news);
    }

    private static long[] List(string? marks)
    {
        if (string.IsNullOrEmpty(marks)) return [];
        try
        {
            var b = Convert.FromBase64String(marks);
            return b.Length % Mark == 0 ? System.Runtime.InteropServices.MemoryMarshal.Cast<byte, long>(b).ToArray() : [];
        }
        catch (FormatException) { return []; }
    }

    public static string Line(IReadOnlyList<Watched> pages) => pages.Count == 1
        ? $"صفحة «{pages[0].Label}» يلي عم راقبها نزل عليها شي جديد."
        : "نزل شي جديد عالصفحات يلي عم راقبهن: " + string.Join("، ", pages.Select(p => $"«{p.Label}»")) + ".";

    public static string LostLine(Watched page) => $"صفحة «{page.Label}» ما عم تفتح معي من كذا مرة. إذا ما بقى بدك ياها قلّي وقّفي مراقبتها.";
}

/// <summary>0.30 the pages she watches for him, in her personal box. Looked at every 6 hours; the first look only learns the page.
/// A box that cannot be written keeps the list in memory until it can.</summary>
public sealed class WatchBook(ISecretBox box, Func<DateTimeOffset> now)
{
    public const string File = "watches";
    private List<Watched>? _list;

    public IReadOnlyList<Watched> Live => [.. List().Where(w => w.Stopped is null)];

    /// <summary>ok | known | full | locked (the box is busy: nothing is taken for empty).</summary>
    public string Add(string url, string label)
    {
        List();
        if (_list is null) return "locked";
        if (Live.Any(w => w.Url == url)) return "known";
        if (Live.Count >= WatchRules.Most) return "full";
        label = Cut(label);
        List().Add(new Watched(Guid.NewGuid().ToString("N")[..12], url, label, now()));
        Save();
        return "ok";
    }

    /// <summary>The one he sees as number <paramref name="n"/> (from 1); null: there is none.</summary>
    public Watched? Stop(int n)
    {
        if (n < 1 || n > Live.Count) return null;
        var w = Live[n - 1];
        Set(w with { Stopped = now() });
        return w;
    }

    public Watched? Find(string id) => List().FirstOrDefault(w => w.Id == id);

    public bool Restart(string id)
    {
        if (Find(id) is not { Stopped: not null } w || Live.Count >= WatchRules.Most) return false;
        Set(w with { Stopped = null });
        return true;
    }

    public bool StopById(string id)
    {
        if (Find(id) is not { Stopped: null } w) return false;
        Set(w with { Stopped = now() });
        return true;
    }

    public Watched? Due() => Live.Where(w => w.Looked is not { } at || now() - at >= WatchRules.Every).OrderBy(w => w.Looked ?? DateTimeOffset.MinValue).FirstOrDefault();

    /// <summary>What a look gave (null: the page did not open). True: something new he was not told of today.</summary>
    public bool Looked(string id, string? marks)
    {
        if (Find(id) is not { Stopped: null } w) return false;
        // Audit 2026-12-12: empty marks are a page that opened with only short lines on it, not a failure.
        if (marks is null) { Set(w with { Looked = now(), Failed = w.Failed + 1 }); return false; }
        var (all, news) = WatchRules.Merge(w.Marks, marks);
        news &= w.Marks is not null;
        w = w with { Looked = now(), Marks = all, Failed = 0, LostSaid = false, News = w.News || news };
        Set(w);
        return news && w.Told != Today();
    }

    /// <summary>News he was not told yet, at most one line a day for each page.</summary>
    public IReadOnlyList<Watched> Unsaid() => [.. Live.Where(w => w.News && w.Told != Today())];

    public void Said(IReadOnlyList<Watched> pages)
    {
        foreach (var p in pages)
            if (Find(p.Id) is { } w) Set(w with { News = false, Told = Today() });
    }

    public IReadOnlyList<Watched> Lost() => [.. Live.Where(w => w.Failed >= WatchRules.LostAfter && !w.LostSaid)];

    public void SaidLost(IReadOnlyList<Watched> pages)
    {
        foreach (var p in pages)
            if (Find(p.Id) is { } w) Set(w with { LostSaid = true });
    }

    private DateOnly Today() => DateOnly.FromDateTime(now().DateTime);

    private static string Cut(string s)
    {
        s = string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return s.Length <= WatchRules.LabelMax ? s : s[..(char.IsHighSurrogate(s[WatchRules.LabelMax - 2]) ? WatchRules.LabelMax - 2 : WatchRules.LabelMax - 1)] + "…";
    }

    private void Set(Watched w)
    {
        var list = List();
        list[list.FindIndex(x => x.Id == w.Id)] = w;
        Save();
    }

    private List<Watched> List()
    {
        if (_list is not null) return _list;
        try
        {
            if (!box.TryRead(File, out var b)) return [];   // busy or locked: read again the next time, never written over
            return _list = b is { Length: > 0 } ? JsonSerializer.Deserialize(b, WatchJson.Default.ListWatched) ?? [] : [];
        }
        catch (JsonException) { return box.KeepAside(File) ? _list = [] : []; }   // 1أ: makes no sense: kept aside, never written over
        catch (Exception) { return []; }
    }

    private void Save()
    {
        try { box.Write(File, JsonSerializer.SerializeToUtf8Bytes(List(), WatchJson.Default.ListWatched)); }
        catch (Exception) { /* kept in memory until the next save */ }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(List<Watched>))]
internal sealed partial class WatchJson : JsonSerializerContext;
