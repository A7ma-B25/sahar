using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Find;

/// <summary>
/// 0.32.1 at most <see cref="Daily"/> searches in his local day.
/// A search is written down before «ok» is returned, so a restart or a crash never gives it back. A locked or unwritable box is
/// «busy», like a search less than <see cref="FindLimits.Gap"/> after the last; a record that does not open counts as the day spent. Single owner (Mind). Never logs.
/// </summary>
public sealed class SearchQuota(ISecretBox box, Func<DateTimeOffset> localNow)
{
    public const int Daily = FindLimits.Daily;
    public const string BoxName = "searches";
    private const string DayFormat = "yyyy-MM-dd";
    /// <summary>A timer of <see cref="FindLimits.Gap"/> may fire a moment early.</summary>
    private static readonly TimeSpan Early = TimeSpan.FromMilliseconds(100);
    private readonly object _gate = new();
    private DateTimeOffset? _last;

    /// <summary>ok | limit | busy.</summary>
    public string Take()
    {
        lock (_gate)
        {
            var now = localNow();
            if (now - _last is { } since && since >= TimeSpan.Zero && since < FindLimits.Gap - Early) return "busy";
            var day = now.ToString(DayFormat, CultureInfo.InvariantCulture);
            try
            {
                if (!box.TryRead(BoxName, out var bytes)) return "busy";
                var s = new SearchDay { Day = day };
                // a file that is there and does not decrypt reads as «nothing»: its name says it is not a first day
                if (bytes is not null || box.Names().Contains(BoxName))
                {
                    if (Stored(bytes) is not { } stored)
                    {
                        s.Used = Daily;
                        box.Write(BoxName, JsonSerializer.SerializeToUtf8Bytes(s, SearchDayJson.Default.SearchDay));   // dated, so tomorrow is fresh
                        return "limit";
                    }
                    if (string.CompareOrdinal(stored.Day, day) >= 0) s = stored;   // a later day: the clock moved back, no new 60
                }
                if (s.Used >= Daily) return "limit";
                s.Used++;
                box.Write(BoxName, JsonSerializer.SerializeToUtf8Bytes(s, SearchDayJson.Default.SearchDay));
                _last = now;
                return "ok";
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "busy"; }
        }
    }

    /// <summary>«انسي كل شي»: the count goes too.</summary>
    public void Forget()
    {
        lock (_gate) box.Delete(BoxName);
    }

    /// <summary>His next midnight.</summary>
    public DateTimeOffset NextDay()
    {
        var now = localNow();
        return new(now.Date.AddDays(1), now.Offset);
    }

    private static SearchDay? Stored(byte[]? bytes)
    {
        try
        {
            return JsonSerializer.Deserialize(bytes, SearchDayJson.Default.SearchDay) is { Used: >= 0 } s
                && DateOnly.TryParseExact(s.Day, DayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ? s : null;
        }
        catch (JsonException) { return null; }
    }
}

internal sealed class SearchDay
{
    public string Day { get; set; } = "";
    public int Used { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = false)]
[JsonSerializable(typeof(SearchDay))]
internal sealed partial class SearchDayJson : JsonSerializerContext;
