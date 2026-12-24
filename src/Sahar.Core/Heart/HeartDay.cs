namespace Sahar.Core.Heart;

/// <summary>One moment of her day (0.26 «دفتري»): when, which feeling, how strong, and the event id that moved it (a fixed
/// name of the appraisal table, «time» when time alone did it, «calm» for «روقي» — never a title or a text).</summary>
public sealed record HeartMark(TimeOnly At, Feeling Feeling, float Value, string Event);

/// <summary>
/// The heart's day (0.26, spec §4.1 «حالة قلبها خلال اليوم»): a mark when the dominant feeling changes or a feeling
/// rises through 0.5; at most <see cref="Kept"/> (the newest), and a new local day starts empty. It also arms
/// <see cref="HeartEngine.Notable"/>: a feeling reaching 0.7 fires once, and again only after it fell below 0.5.
/// Owned by one <see cref="HeartEngine"/>. Never logs.
/// </summary>
public sealed class HeartDay
{
    public const int Kept = 40;
    public const float RiseAt = 0.5f, NotableAt = 0.7f, RearmBelow = 0.5f;
    public const string TimeEvent = "time", CalmEvent = "calm";

    private readonly List<HeartMark> _marks = [];
    private readonly bool[] _armed = new bool[Feelings.Count];
    private float[]? _prev;
    private Feeling _dominant;
    private DateOnly? _date;

    public IReadOnlyList<HeartMark> Marks => _marks;
    public DateOnly? Date => _date;

    private static DateOnly DayOf(DateTimeOffset now) => DateOnly.FromDateTime(now.DateTime);

    private static Feeling Top(float[] feel)
    {
        int best = 0;
        for (int i = 1; i < feel.Length; i++) if (feel[i] > feel[best]) best = i;
        return (Feeling)best;
    }

    /// <summary>Takes the state as it is now without marking anything (a start, a restore, the time she was off).</summary>
    internal void Sync(HeartState s, DateTimeOffset now) => Observe(s, now, TimeEvent, null, quiet: true);

    internal void Observe(HeartState s, DateTimeOffset now, string ev, Action<Feeling, float, string>? notable, bool quiet = false)
    {
        var today = DayOf(now);
        if (_date != today) { _marks.Clear(); _date = today; }
        var feel = s.Feel;
        var top = Top(feel);
        if (_prev is null)
        {
            _prev = (float[])feel.Clone();
            _dominant = top;
            for (int i = 0; i < feel.Length; i++) _armed[i] = feel[i] < NotableAt;
            return;
        }
        if (!quiet)
        {
            var at = new TimeOnly(now.Hour, now.Minute, now.Second);
            var marked = new HashSet<Feeling>();
            if (top != _dominant) { Add(new HeartMark(at, top, feel[(int)top], ev)); marked.Add(top); }
            for (int i = 0; i < feel.Length; i++)
                if (_prev[i] < RiseAt && feel[i] >= RiseAt && marked.Add((Feeling)i)) Add(new HeartMark(at, (Feeling)i, feel[i], ev));
        }
        for (int i = 0; i < feel.Length; i++)
        {
            if (feel[i] < RearmBelow) _armed[i] = true;
            else if (feel[i] >= NotableAt && _armed[i])
            {
                _armed[i] = false;
                if (!quiet) notable?.Invoke((Feeling)i, feel[i], ev);
            }
        }
        Array.Copy(feel, _prev, feel.Length);
        _dominant = top;
    }

    private void Add(HeartMark m)
    {
        _marks.Add(m);
        if (_marks.Count > Kept) _marks.RemoveRange(0, _marks.Count - Kept);
    }

    /// <summary>HeartStore: the saved day's marks, only when they are today's.</summary>
    internal void Restore(DateOnly date, IEnumerable<HeartMark> marks, DateTimeOffset now)
    {
        if (date != DayOf(now)) return;
        _date = date;
        _marks.Clear();
        _marks.AddRange(marks.TakeLast(Kept));
    }
}
