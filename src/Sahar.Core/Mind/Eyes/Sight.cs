namespace Sahar.Core.Mind.Eyes;

/// <summary>
/// 0.24 Mark I-b «بتحكي عن يلي شافته» (spec §10.2–10.3): what her glances add up to over time — something new today
/// (<c>saw.new</c>: curiosity, three a day at most), two hours of work without a break (<c>saw.longwork</c>: worry, again
/// once an hour at most; a break is him away, or ten minutes of something else), a stuck screen on two glances in a row
/// (<c>saw.stuck</c>: worry and an offer, 30 minutes apart). Her own lines about it are few (30 minutes apart, four a
/// day). <see cref="Seen"/> is the coarse line her local initiative may read (no note). Only kinds and times are kept;
/// the glance's note stays in <see cref="LastNote"/> (memory only). Pure; the clock comes from outside.
/// </summary>
public sealed class Sight
{
    public const string New = "saw.new", LongWork = "saw.longwork", StuckEvent = "saw.stuck";
    public static readonly IReadOnlyList<string> Events = [New, LongWork, StuckEvent];

    /// <summary>The kinds that count as his work.</summary>
    public static readonly IReadOnlySet<string> WorkKinds = new HashSet<string> { "code", "write", "design", "study", "office" };

    public static readonly TimeSpan LongAfter = TimeSpan.FromHours(2), LongAgain = TimeSpan.FromHours(1),
        BreakAfter = TimeSpan.FromMinutes(10), StuckAgain = TimeSpan.FromMinutes(30), TalkGap = TimeSpan.FromMinutes(30);
    public const int NewPerDay = 3, LinesPerDay = 4;

    private DateTimeOffset? _workStart, _lastWork, _lastLong, _lastStuck, _kindSince, _lastTalk;
    private bool _stuckBefore;
    private DateOnly _day;
    private readonly HashSet<string> _today = [];
    private int _newToday, _linesToday;
    private DateOnly _linesDay;

    public string? Kind { get; private set; }
    public DateTimeOffset? At { get; private set; }
    public bool Stuck { get; private set; }
    /// <summary>The last glance's private note (memory only; never logged, kept, sent or shown).</summary>
    public string? LastNote { get; private set; }
    public int Glances { get; private set; }

    /// <summary>A glance came back: the heart events it raises (fixed names, maybe none).</summary>
    public IReadOnlyList<string> Saw(Glance g, DateTimeOffset now)
    {
        var events = new List<string>();
        var day = DateOnly.FromDateTime(now.Date);
        if (day != _day) { _day = day; _today.Clear(); _newToday = 0; }
        Glances++;
        if (g.Kind != Kind) _kindSince = now;
        (Kind, At, Stuck, LastNote) = (g.Kind, now, g.Stuck, g.Note);
        if (g.Kind is not ("other" or "idle") && _today.Add(g.Kind) && _newToday < NewPerDay)
        {
            _newToday++;
            events.Add(New);
        }
        if (WorkKinds.Contains(g.Kind))
        {
            if (_workStart is null || _lastWork is not { } lw || now - lw > BreakAfter) _workStart = now;
            _lastWork = now;
            if (now - _workStart >= LongAfter && (_lastLong is not { } ll || now - ll >= LongAgain))
            {
                _lastLong = now;
                events.Add(LongWork);
            }
        }
        if (g.Stuck && _stuckBefore && (_lastStuck is not { } ls || now - ls >= StuckAgain))
        {
            _lastStuck = now;
            events.Add(StuckEvent);
        }
        _stuckBefore = g.Stuck;
        return events;
    }

    /// <summary>He was away: the work clock starts again.</summary>
    public void Break(DateTimeOffset now) => (_workStart, _lastWork) = (null, null);

    /// <summary>How long he has worked without a break (zero when the last work was more than ten minutes ago).</summary>
    public TimeSpan Working(DateTimeOffset now) =>
        _workStart is { } s && _lastWork is { } lw && now - lw <= BreakAfter ? now - s : TimeSpan.Zero;

    /// <summary>Her own line about what she saw may come now (30 minutes apart, four a day).</summary>
    public bool MayTalk(DateTimeOffset now)
    {
        var day = DateOnly.FromDateTime(now.Date);
        if (day != _linesDay) { _linesDay = day; _linesToday = 0; }
        return _linesToday < LinesPerDay && (_lastTalk is not { } t || now - t >= TalkGap);
    }

    public void Talked(DateTimeOffset now)
    {
        MayTalk(now);
        _linesToday++;
        _lastTalk = now;
    }

    /// <summary>The coarse words her local initiative reads (kind and minutes only), or null with nothing to say.</summary>
    public string? Seen(DateTimeOffset now, bool her)
    {
        if (Kind is not { } kind || At is not { } at || now - at > TimeSpan.FromMinutes(10) || SightLines.Doing(kind, her) is not { } doing) return null;
        var minutes = (int)(WorkKinds.Contains(kind) ? Working(now) : now - (_kindSince ?? at)).TotalMinutes;
        var who = her ? "شايفتها" : "شايفته";
        var line = minutes >= 5 ? $"{who} عم {doing} من {minutes} دقيقة" : $"{who} عم {doing}";
        return Stuck ? line + (her ? "، وشكلها علقانة بشي" : "، وشكله علقان بشي") : line;
    }
}

/// <summary>0.24: her own words about what she saw (Syrian Arabic, to him or to her): kind, never guilt (heart §7), never
/// anything read off the screen. Null = she says nothing (a film, music, a game, a chat with someone, nothing clear).</summary>
public static class SightLines
{
    private static readonly Dictionary<string, (string He, string She, string HeAsk, string SheAsk)> Kinds = new()
    {
        ["code"] = ("يبرمج", "تبرمج", "عم تبرمج؟ 👀 شو عم تعمل؟", "عم تبرمجي؟ 👀 شو عم تعملي؟"),
        ["write"] = ("يكتب", "تكتب", "عم تكتب شي؟ ✍️ إذا بدّك رأيي أنا هون", "عم تكتبي شي؟ ✍️ إذا بدّك رأيي أنا هون"),
        ["design"] = ("يصمّم", "تصمّم", "شو عم تصمّم؟ 🎨 شكله حلو!", "شو عم تصمّمي؟ 🎨 شكله حلو!"),
        ["study"] = ("يدرس", "تدرس", "عم تدرس؟ 📚 الله يوفّقك!", "عم تدرسي؟ 📚 الله يوفّقك!"),
        ["office"] = ("يشتغل على ملفات", "تشتغل على ملفات", "عم تشتغل على ملفات؟ 📄 إذا بدّك شي أنا هون", "عم تشتغلي على ملفات؟ 📄 إذا بدّك شي أنا هون"),
        ["read"] = ("يقرا", "تقرا", "شو عم تقرا؟ 👀", "شو عم تقري؟ 👀"),
        ["browse"] = ("يتصفّح", "تتصفّح", "شو عم تتصفّح؟ 👀", "شو عم تتصفّحي؟ 👀"),
        ["video"] = ("يحضر فيديو", "تحضر فيديو", "", ""),
        ["music"] = ("يسمع موسيقى", "تسمع موسيقى", "", ""),
        ["game"] = ("يلعب", "تلعب", "", ""),
        ["chat"] = ("يحكي مع حدا", "تحكي مع حدا", "", ""),
    };

    /// <summary>What he is doing, as the verb after «عم» (third person, for her own prompt), or null.</summary>
    public static string? Doing(string kind, bool her) => Kinds.TryGetValue(kind, out var k) ? (her ? k.She : k.He) : null;

    public static string? For(string ev, string kind, TimeSpan working, bool her) => ev switch
    {
        Sight.LongWork => $"صرلنا {Hours(working)} شغل بلا وقفة… شو رأيك باستراحة صغيرة وكاسة مي؟ ☕",
        Sight.StuckEvent => her
            ? "شكلو في شي معلّق عالشاشة… إذا بدّك، اسأليني «شو عالشاشة؟» وبطلّع معك 👀"
            : "شكلو في شي معلّق عالشاشة… إذا بدّك، اسألني «شو عالشاشة؟» وبطلّع معك 👀",
        Sight.New when Kinds.TryGetValue(kind, out var k) && (her ? k.SheAsk : k.HeAsk) is { Length: > 0 } ask => ask,
        _ => null,
    };

    private static string Hours(TimeSpan t) => (int)t.TotalHours switch
    {
        <= 2 => "ساعتين",
        3 => "تلات ساعات",
        4 => "أربع ساعات",
        _ => "أكتر من خمس ساعات",
    };
}

/// <summary>
/// 0.24 «شو عالشاشة؟ أونلاين»: a picture leaves the PC only when he asks for it in that turn, and the first time each day
/// she asks first; «إي، اليوم كله» covers the rest of that day (kept in memory: after a restart she asks again).
/// </summary>
public sealed class EyesConsent
{
    private DateOnly? _day;

    public bool Needed(DateTimeOffset now) => _day != DateOnly.FromDateTime(now.Date);

    public void AllDay(DateTimeOffset now) => _day = DateOnly.FromDateTime(now.Date);
}
