namespace Sahar.Core.Mind.Initiative;

/// <summary>
/// 0.26 (bug 16): «خطرتلي فكرة…» — the ideas her day review gave, waiting to become a reason to speak. At most
/// <see cref="PerDay"/> are taken in a local day, each is used once, and each is gone <see cref="Life"/> after it came.
/// In memory only (her words, never logged). Thread-safe.
/// </summary>
public sealed class IdeaQueue
{
    public const int PerDay = 3;
    public static readonly TimeSpan Life = TimeSpan.FromHours(12);

    private readonly object _gate = new();
    private readonly List<(DateTimeOffset At, string Text)> _items = [];
    private (DateOnly Day, int Count) _added;

    private static DateOnly DayOf(DateTimeOffset t) => DateOnly.FromDateTime(t.DateTime);

    public void Add(DateTimeOffset now, IEnumerable<string> ideas)
    {
        lock (_gate)
        {
            var day = DayOf(now);
            if (_added.Day != day) _added = (day, 0);
            foreach (var idea in ideas)
            {
                if (_added.Count >= PerDay) break;
                if (string.IsNullOrWhiteSpace(idea)) continue;
                _items.Add((now, idea.Trim()));
                _added = (day, _added.Count + 1);
            }
        }
    }

    public string? Take(DateTimeOffset now)
    {
        lock (_gate)
        {
            Expire(now);
            if (_items.Count == 0) return null;
            var first = _items[0];
            _items.RemoveAt(0);
            return first.Text;
        }
    }

    public bool Any(DateTimeOffset now)
    {
        lock (_gate)
        {
            Expire(now);
            return _items.Count > 0;
        }
    }

    private void Expire(DateTimeOffset now) => _items.RemoveAll(i => now - i.At >= Life);
}
