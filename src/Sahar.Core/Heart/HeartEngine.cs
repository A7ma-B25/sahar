using System.Globalization;

namespace Sahar.Core.Heart;

/// <summary>One «ليش؟» line: when, and which event (a fixed name of the appraisal table — never a title, a text, a file
/// name or a path).</summary>
public sealed record HeartReason(DateTimeOffset At, string Event);

/// <summary>
/// Her state (spec §4): 21 feelings 0–1, mood (valence −1 «زعلانة» … 1 «مبسوطة», energy −1 «تعبانة» … 1 «نشيطة»),
/// four needs 0–1 and the bond 0–1 (love is its warm part). Mutable; owned by one <see cref="HeartEngine"/>.
/// </summary>
public sealed class HeartState
{
    public float[] Feel { get; } = new float[Feelings.Count];
    public float[] Needs { get; } = new float[4];
    public float Valence { get; set; }
    public float Energy { get; set; }
    public float Bond { get; set; } = 0.1f;

    public float this[Feeling f] { get => Feel[(int)f]; set => Feel[(int)f] = Clamp01(value); }
    public float this[Need n] { get => Needs[(int)n]; set => Needs[(int)n] = Clamp01(value); }

    internal static float Clamp01(float v) => float.IsFinite(v) ? Math.Clamp(v, 0f, 1f) : 0f;
}

/// <summary>
/// Spec §5: the heart, pure (its clock comes from outside, so it is tested with a fake one). <see cref="Post"/> appraises
/// an event (accumulation <c>new = old + d·(1−old)</c>, never past 1; repeats count less), <see cref="Tick"/> lets each
/// feeling fade by its half-life, integrates the mood (with the time of day), grows the needs, grows missing while he is
/// away and boredom while nothing happens, and applies the §5.5 cut-off (no negative stays above 0.5 for more than
/// <see cref="CutOffAfter"/>). <see cref="HeartRules"/> is the last filter of every change. Never logs.
/// </summary>
public sealed class HeartEngine
{
    public const int ReasonsKept = 20;
    public static readonly TimeSpan CutOffAfter = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan LongAway = TimeSpan.FromMinutes(30);
    public const float CutOffTo = 0.3f;

    private readonly Appraisal _appraisal;
    private readonly List<HeartReason> _reasons = [];
    private readonly DateTimeOffset?[] _highSince = new DateTimeOffset?[Feelings.Count];
    private readonly int[] _sensitivity = [1, 1, 1, 1, 1, 1];
    private DateTimeOffset _last, _lastEvent;
    private DateTimeOffset? _awaySince;
    private readonly HeartDay _day = new();

    public HeartState State { get; } = new();
    internal HeartRules Rules { get; } = new();
    public IReadOnlyList<HeartReason> Reasons => _reasons;
    public bool Away => _awaySince is not null;
    public DateTimeOffset LastTick => _last;

    /// <summary>0.26 «دفتري»: today's marks (≤ 40, reset at local midnight; event ids only).</summary>
    public IReadOnlyList<HeartMark> Day => _day.Marks;

    /// <summary>0.26: a feeling first reached 0.7 since it was last below 0.5 (her short diary notes start here).</summary>
    public event Action<Feeling, float>? Notable;

    internal HeartDay DayBook => _day;

    public HeartEngine(Appraisal appraisal, DateTimeOffset now)
    {
        _appraisal = appraisal;
        _last = _lastEvent = now;
        State[Feeling.Calm] = 0.5f;
        _day.Sync(State, now);
    }

    internal bool KnowsEvent(string ev) => _appraisal.Knows(ev);

    /// <summary>0 (feels nothing of this family), 1 (default), 2 (twice as much); the §7 rules stay above it.</summary>
    public int Sensitivity(FeelingFamily f) => _sensitivity[(int)f];
    public void SetSensitivity(FeelingFamily f, int value) => _sensitivity[(int)f] = Math.Clamp(value, 0, 2);
    public IReadOnlyList<int> Sensitivities => _sensitivity;

    /// <summary>An event by its wire name (the Brain's 23, and the heart's own: poked, talked, task.done…). Unknown
    /// names are ignored and leave no reason.</summary>
    public void Post(string ev, DateTimeOffset now)
    {
        PostCore(ev, now);
        if (_appraisal.Knows(ev)) _day.Observe(State, now, ev, Notable);
    }

    private void PostCore(string ev, DateTimeOffset now)
    {
        Tick(now);
        if (!_appraisal.Knows(ev)) return;
        if (ev == "user.away") { _awaySince ??= now; Reason(ev, now); Apply(ev, now); return; }
        if (ev == "user.back")
        {
            var away = _awaySince is { } since ? now - since : TimeSpan.Zero;
            _awaySince = null;
            Rules.NewReturn();
            Apply(ev, now);
            Reason(ev, now);
            if (away >= LongAway && _appraisal.Knows("back.long")) { Apply("back.long", now); Reason("back.long", now); }
            _lastEvent = now;
            return;
        }
        if (ev is not ("music.stop" or "dnd.off"))
        {
            _lastEvent = now;
            State[Feeling.Boredom] *= 0.5f;   // something happened
        }
        Apply(ev, now);
        Reason(ev, now);
    }

    private void Apply(string ev, DateTimeOffset now)
    {
        var before = (float[])State.Feel.Clone();
        foreach (var d in _appraisal.For(ev))
        {
            if (d.Bond) { State.Bond = Accumulate(State.Bond, d.Value); continue; }
            if (d.Need is { } n) { State[n] = Accumulate(State[n], d.Value); continue; }
            if (d.Feeling is not { } f) continue;
            var info = Feelings.Of(f);
            float v = d.Value;
            if (v > 0)
            {
                v *= _sensitivity[(int)info.Family];
                // §5.4: a low mood makes negative events weigh a little more, a good one a little less (bounded).
                if (info.Negative) v *= Math.Clamp(1f + 0.25f * Math.Max(0, -State.Valence) - 0.25f * Math.Max(0, State.Valence), 0.75f, 1.25f);
            }
            State[f] = Accumulate(State[f], Math.Clamp(v, -1f, 1f));
        }
        Rules.After(State, ev, before, now);
    }

    /// <summary><c>new = old + d·(1−old)</c> for d &gt; 0; a negative d shrinks proportionally, <c>new = old·(1+d)</c>.</summary>
    public static float Accumulate(float old, float d) => HeartState.Clamp01(d >= 0 ? old + d * (1 - old) : old * (1 + d));

    private void Reason(string ev, DateTimeOffset now)
    {
        _reasons.Add(new HeartReason(now, ev));
        if (_reasons.Count > ReasonsKept) _reasons.RemoveRange(0, _reasons.Count - ReasonsKept);
    }

    /// <summary>Restores «ليش؟» (HeartStore): fixed names only; anything the table does not know is dropped.</summary>
    internal void RestoreReasons(IEnumerable<HeartReason> reasons)
    {
        _reasons.Clear();
        _reasons.AddRange(reasons.Where(r => _appraisal.Knows(r.Event) || r.Event == "calm").TakeLast(ReasonsKept));
    }

    private bool _off;

    /// <summary>HeartStore: the time she was not running passes in one step from <paramref name="saved"/> — the short
    /// feelings fade by it; being off is neither boredom nor tiredness (her rest refills).</summary>
    internal void Resume(DateTimeOffset saved, DateTimeOffset now)
    {
        _last = saved;
        _off = true;
        try { Tick(now); }
        finally { _off = false; }
        _last = _lastEvent = now;
        Rules.Cap(State);
        _day.Sync(State, now);   // the time she was off marks nothing
    }

    public void Tick(DateTimeOffset now)
    {
        var dt = now - _last;
        if (dt <= TimeSpan.Zero) { if (dt < TimeSpan.Zero) _last = now; return; }   // a clock set back: no decay, no growth
        _last = now;
        double minutes = dt.TotalMinutes, hours = dt.TotalHours;
        var s = State;
        foreach (var info in Feelings.All)
        {
            float f = s[info.Feeling] * (float)Math.Pow(0.5, minutes / info.HalfLife.TotalMinutes);
            s[info.Feeling] = f;
        }
        // Missing grows while he is away (most at 2 h); boredom while he is here and nothing happens (most at 30 min).
        if (_off) { }
        else if (_awaySince is { } away)
            s[Feeling.Missing] = Math.Max(s[Feeling.Missing], 0.8f * (float)Math.Min(1, (now - away).TotalHours / 2));
        else
            s[Feeling.Boredom] = Math.Max(s[Feeling.Boredom], 0.5f * (float)Math.Min(1, (now - _lastEvent).TotalMinutes / 30));
        s[Feeling.Sleepy] = Math.Max(s[Feeling.Sleepy], SleepyAt(now.Hour));
        // Love is the bond's warm part: never below 0.6 × bond, never far above it.
        s[Feeling.Love] = Math.Clamp(s[Feeling.Love], 0.6f * s.Bond, Math.Min(1f, s.Bond + 0.3f));
        // Needs grow (accumulating, so they near 1 and never pass it); rest refills while he is away.
        s[Need.Curiosity] = Accumulate(s[Need.Curiosity], (float)Math.Min(1, 0.12 * hours));
        s[Need.Closeness] = Accumulate(s[Need.Closeness], (float)Math.Min(1, 0.15 * hours));
        s[Need.Achievement] = Accumulate(s[Need.Achievement], (float)Math.Min(1, 0.10 * hours));
        s[Need.Rest] = _awaySince is null && !_off
            ? Accumulate(s[Need.Rest], (float)Math.Min(1, (now.Hour is >= 22 or < 6 ? 0.16 : 0.08) * hours))
            : Accumulate(s[Need.Rest], -(float)Math.Min(1, 0.3 * hours));
        // The bond lasts weeks (half-life 90 days).
        s.Bond = HeartState.Clamp01(s.Bond * (float)Math.Pow(0.5, dt.TotalDays / 90));
        // §5.5: no negative stays above 0.5 longer than CutOffAfter; then it falls by itself.
        foreach (var info in Feelings.All.Where(i => i.Negative))
        {
            int i = (int)info.Feeling;
            if (s.Feel[i] <= 0.5f) { _highSince[i] = null; continue; }
            _highSince[i] ??= now - dt;
            if (now - _highSince[i]!.Value >= CutOffAfter) { s.Feel[i] = CutOffTo; _highSince[i] = null; }
        }
        Mood(dt, now.Hour);
        Rules.Cap(s);
        if (!_off) _day.Observe(s, now, HeartDay.TimeEvent, Notable);
    }

    /// <summary>The night makes her sleepy (and a little after lunch).</summary>
    public static float SleepyAt(int hour) => hour switch { >= 23 or < 5 => 0.6f, 22 or 5 => 0.4f, 14 => 0.15f, _ => 0f };

    /// <summary>The time of day's pull on her energy.</summary>
    public static float DayEnergy(int hour) => hour switch { >= 6 and < 12 => 0.2f, >= 12 and < 17 => 0.1f, >= 17 and < 22 => 0f, >= 22 => -0.3f, _ => -0.5f };

    private static readonly (Feeling F, float W)[] Pleasant =
        [(Feeling.Joy, 1f), (Feeling.Excitement, 0.6f), (Feeling.Pride, 0.8f), (Feeling.Gratitude, 0.7f), (Feeling.Tenderness, 0.5f),
         (Feeling.Relief, 0.6f), (Feeling.Love, 0.4f), (Feeling.Calm, 0.3f), (Feeling.Curiosity, 0.3f)];
    private static readonly (Feeling F, float W)[] Unpleasant =
        [(Feeling.Sadness, 1f), (Feeling.Disappointment, 0.8f), (Feeling.Frustration, 0.7f), (Feeling.Anger, 0.8f), (Feeling.Worry, 0.6f),
         (Feeling.Tension, 0.6f), (Feeling.Missing, 0.3f), (Feeling.Boredom, 0.3f), (Feeling.Shyness, 0.2f), (Feeling.Jealousy, 0.2f)];

    /// <summary>§4: the mood gathers from the feelings over hours (valence half-life 60 min, energy 45 min).</summary>
    private void Mood(TimeSpan dt, int hour)
    {
        var s = State;
        float good = Pleasant.Sum(p => p.W * s[p.F]), bad = Unpleasant.Sum(p => p.W * s[p.F]);
        float vTarget = Math.Clamp((good - bad) / 2f, -1f, 1f);
        float eTarget = Math.Clamp(0.7f * s[Feeling.Excitement] + 0.4f * s[Feeling.Joy] + 0.3f * s[Feeling.Curiosity]
            - 0.9f * s[Feeling.Sleepy] - 0.4f * s[Feeling.Boredom] + DayEnergy(hour), -1f, 1f);
        float kv = 1f - (float)Math.Pow(0.5, dt.TotalMinutes / 60), ke = 1f - (float)Math.Pow(0.5, dt.TotalMinutes / 45);
        s.Valence = Math.Clamp(s.Valence + (vTarget - s.Valence) * kv, -1f, 1f);
        s.Energy = Math.Clamp(s.Energy + (eTarget - s.Energy) * ke, -1f, 1f);
        if (!float.IsFinite(s.Valence)) s.Valence = 0;
        if (!float.IsFinite(s.Energy)) s.Energy = 0;
    }

    /// <summary>«روقي»: every feeling but love back to calm, the mood to the middle. Needs and the bond stay.</summary>
    public void Calm(DateTimeOffset now)
    {
        Tick(now);
        foreach (var info in Feelings.All)
            if (info.Feeling is not Feeling.Love) State[info.Feeling] = 0;
        State[Feeling.Calm] = 0.6f;
        State.Valence = 0;
        State.Energy = 0;
        Array.Clear(_highSince);
        _lastEvent = now;
        _reasons.Add(new HeartReason(now, "calm"));
        if (_reasons.Count > ReasonsKept) _reasons.RemoveRange(0, _reasons.Count - ReasonsKept);
        _day.Observe(State, now, HeartDay.CalmEvent, Notable);
    }

    /// <summary>What she shows now (see <see cref="HeartView"/>).</summary>
    public HeartView View() => new(State, Rules, _appraisal);

    /// <summary>0.26 bug 16: a topic is waiting (a peek: nothing is spent).</summary>
    public bool HasTopic => View().Topic is not null;

    /// <summary>The heart's topic for her next own line (spec §6: curiosity = a question, missing = a welcome once,
    /// pride = sharing, worry = checking on him); a once-per-return topic is spent here. Null: nothing to propose.</summary>
    public string? TakeTopic()
    {
        var t = View().Topic;
        if (t == HeartView.TopicWelcome) Rules.WelcomeSpent();
        return t;
    }

    public override string ToString() => string.Create(CultureInfo.InvariantCulture,
        $"valence={State.Valence:0.00} energy={State.Energy:0.00} bond={State.Bond:0.00}");
}

/// <summary>
/// Spec §7, fixed (settings cannot change them), applied after every appraisal and every tick: anger at most
/// <see cref="AngerCap"/>; jealousy only playful (≤ <see cref="JealousyCap"/>) and once per return; missing's welcome
/// once per return; when he shows distress her negatives drop and her tenderness rises, and for
/// <see cref="SoftFor"/> new negatives stay small. Nothing here — or anywhere in the heart — can refuse or slow a task:
/// the heart has no say over tools (her prompt's fixed rule says so too).
/// </summary>
public sealed class HeartRules
{
    public const float AngerCap = 0.4f, JealousyCap = 0.3f;
    public static readonly TimeSpan SoftFor = TimeSpan.FromHours(2);
    private bool _jealousyShown, _welcomeSpent;
    private DateTimeOffset _softUntil = DateTimeOffset.MinValue;

    public bool WelcomeAvailable => !_welcomeSpent;

    internal void NewReturn() { _jealousyShown = false; _welcomeSpent = false; }
    internal void WelcomeSpent() => _welcomeSpent = true;

    internal void Cap(HeartState s)
    {
        s[Feeling.Anger] = Math.Min(s[Feeling.Anger], AngerCap);
        s[Feeling.Jealousy] = Math.Min(s[Feeling.Jealousy], JealousyCap);
    }

    internal void After(HeartState s, string ev, float[] before, DateTimeOffset now)
    {
        if (ev == "his.distress")
        {
            _softUntil = now + SoftFor;
            foreach (var i in Feelings.All.Where(i => i.Negative)) s[i.Feeling] *= 0.3f;
            s[Feeling.Tenderness] = Math.Max(s[Feeling.Tenderness], 0.6f);
        }
        else if (now < _softUntil)
        {
            // While he is low, her own negatives rise at most a third as much.
            foreach (var i in Feelings.All.Where(i => i.Negative))
            {
                int k = (int)i.Feeling;
                if (s.Feel[k] > before[k]) s.Feel[k] = before[k] + (s.Feel[k] - before[k]) * 0.3f;
            }
        }
        int j = (int)Feeling.Jealousy;
        if (s.Feel[j] > before[j])
        {
            if (_jealousyShown) s.Feel[j] = before[j];   // once per return
            else _jealousyShown = true;
        }
        Cap(s);
    }
}
