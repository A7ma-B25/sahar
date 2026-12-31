using System.Globalization;
using System.Numerics;
using Sahar.Core.Brain;
using Sahar.Core.Expressions;
using Sahar.Core.Geometry;
using Sahar.Core.Heart;
using Sahar.Core.Life;
using Sahar.Core.Motion;
using Sahar.Core.Settings;
using Sahar.Engine.Diagnostics;
using Sahar.Engine.Host;
using Sahar.Engine.Motion;
using Sahar.Engine.Senses;
using Windows.System;

namespace Sahar.Engine.Life;

/// <summary>
/// Her daily life. Once a second it feeds the routine, typing and media senses; every so often (by activity
/// level, calmer in the hours you usually work) it picks something to do; it puts her to sleep while you are
/// away, and learns from pokes (liked) and grabs (disliked). Learned state lives in life.json.
/// 0.22 (heart H1, spec 2026-11-30 heart §5, §6, §9): she owns her heart — every Director event, her pokes, drags,
/// throws and shakes go into it, it ticks every second and is saved to heart.json with life.json; its face rests on her
/// when no event shows, its mood tints her colours, its energy and boredom pace and pick her own (existing) motions.
/// </summary>
internal sealed unsafe class LifeDirector : IDisposable
{
    public static readonly TimeSpan SaveEvery = TimeSpan.FromMinutes(10);

    private readonly MotionController _motion;
    private readonly Director _director;
    private readonly Media _media;
    private readonly CursorRest _cursorRest = new();
    private readonly ShyDetector _shy = new();
    private readonly AttentionPacer _attention = new();
    private bool _cursorResting;
    private string? _waiting;
    private readonly DispatcherQueueTimer _timer;
    private readonly Preferences _prefs;
    private readonly Routine _routine;
    private readonly TypingDetector _typing = new();
    private readonly Random _rng = new();
    private readonly string _path;

    private DateTimeOffset _due;
    private readonly ActionMemory _memory = new();
    private readonly Func<TimeSpan> _sinceKeyboard;
    private readonly Action<Eyes, Mouth, float> _face;
    private readonly Func<string> _expressionKey;
    private readonly Action _poke;
    private LifeAction _lastAction = LifeAction.None;
    private LifeAction? _forceNext;
    private bool _sleepingForAway, _ownSleep;
    /// <summary>Audit 2026-12-12: her own dance (to his music), not one he asked for.</summary>
    private bool _ownDance;
    private DateTimeOffset _lastSave = DateTimeOffset.Now;
    private DateOnly _lastDecay;
    private ActivityLevel _level;
    private readonly HeartEngine _heart;
    private readonly string _heartPath;
    private string? _heartFace;
    private FaceHold _faceHold = new();
    /// <summary>Test mode only (the test pipe's «heart-test»): a short face hold so a stage sees faces follow the heart;
    /// production keeps 60 s / 15%.</summary>
    public void SetFaceHoldForTest(TimeSpan hold) => _faceHold = new FaceHold(hold, 0.15f);
    private (Sahar.Core.Art.Mood? Mood, float Amount) _tint;
    private bool _quranWas, _adhanWas;

    /// <summary>Her heart (the Link, the settings page and her brain read it; only this class changes it).</summary>
    public HeartEngine Heart => _heart;
    /// <summary>The heart's resting face now (null: her idle face), for the Director.</summary>
    public string? HeartFace => _heartFace;
    /// <summary>False in test mode until the test pipe's «heart-test on»: the heart still feels, but its face, tint and
    /// motion pacing wait (the other stages keep their deterministic faces).</summary>
    public bool HeartShown { get; set; } = true;
    /// <summary>The body tint from her mood (SaharVisual.SetTint).</summary>
    public Action<Sahar.Core.Art.Mood?, float> Tint { get; set; } = (_, _) => { };

    public bool Enabled { get; set; } = true;
    /// <summary>Are you away (from real input, never from her face)? While away she does nothing by herself.</summary>
    /// <summary>Her mood may change by itself (settings, 0.12); read at each moment.</summary>
    public Func<bool> AutoMood { get; set; } = () => true;
    /// <summary>She may play by herself (settings, 0.12): off, life never picks the four play moves.</summary>
    public Func<bool> PlaysAlone { get; set; } = () => true;
    public Func<bool> Away { get; set; } = () => false;
    public int Actions { get; private set; }
    public bool Typing { get; private set; }
    private TimeSpan? _gapOverride;

    /// <summary>Test mode: a fixed gap; takes effect at once (the queued turn is rescheduled).</summary>
    public TimeSpan? GapOverride
    {
        get => _gapOverride;
        set { _gapOverride = value; Schedule(DateTimeOffset.Now); }
    }
    public event Action<bool>? TypingChanged;

    public LifeDirector(DispatcherQueue ui, MotionController motion, Director director, Media media, ActivityLevel level, string path,
        Func<TimeSpan> sinceKeyboard, Action<Eyes, Mouth, float> face, Func<string> expressionKey, Action squish)
    {
        _sinceKeyboard = sinceKeyboard;
        _face = face;
        _expressionKey = expressionKey;
        _poke = squish;
        _motion = motion;
        _director = director;
        _media = media;
        _level = level;
        _path = path;
        _heartPath = HeartStore.DefaultPath;
        _heart = HeartStore.Load(_heartPath, DateTimeOffset.Now, out _heartUnread);
        if (_heartUnread) Log.Write("heart.json could not be read: kept as it is, not saved over this run");
        director.Posted += k => Feel(EventNames.ToWire(k));
        motion.Shaken += (_, _) => Feel("shaken");
        motion.Thrown += () => Feel("thrown");
        var state = LifeStore.Load(path, out _lifeUnread);
        if (_lifeUnread) Log.Write("life.json could not be read: kept as it is, not saved over this run");
        _prefs = Preferences.FromState(state.Weights);
        _routine = Routine.FromState(state.Hours);
        // Preferences fade a step a day, including the days she was not running.
        _lastDecay = DateOnly.FromDateTime(DateTime.Now);
        if (DateOnly.TryParseExact(state.LastDecay, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var last))
            _prefs.DecayDays(_lastDecay.DayNumber - last.DayNumber);
        Schedule(DateTimeOffset.Now);
        motion.DragStarted += OnDragStarted;
        motion.PointerNear += distanceDip =>
        {
            if (!Enabled || Paused || _motion.Current is not (MotionKind.Hover or MotionKind.EyesFollow)) return;
            if (!_shy.Update(DateTimeOffset.Now, distanceDip, clicked: false)) return;
            Log.Write("life: Shy (the pointer kept coming close)");
            _motion.Play(MotionKind.Shy);
        };
        motion.ExtraAvoid = () => Typing ? TypingAvoid() : [];
        // 0.25 (sheet M2 #40, 43, 47, 48): the pointer playing with her, sampled while it moves near her.
        motion.PointerSampled += cursor => { try { Mouse(DateTimeOffset.Now, cursor); } catch (Exception e) { Log.Error("life", e); } };
        // 0.25 (sheet M4): an event's move (a download, a screenshot, a letter, the bell, rain, charging, the battery, Claude done).
        director.Posted += k => { if (SheetMoves.ForEvent(k) is { } mk) TrySheetMove(mk); };
        _timer = ui.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(1);
        _timer.Tick += (_, _) =>
        {
            try { Tick(DateTimeOffset.Now); }
            catch (Exception e) { Log.Error("life", e); }
        };
        _timer.Start();
    }

    /// <summary>"Do not disturb" is on: only small things (like a video in front).</summary>
    public Func<bool> DndOn { get; set; } = () => false;
    /// <summary>The camera or microphone is in use: only small things too.</summary>
    public Func<bool> CameraMicOn { get; set; } = () => false;
    /// <summary>The minutes after a prayer's time: small things only, and no drawing your eye.</summary>
    public Func<bool> AdhanOn { get; set; } = () => false;
    /// <summary>The Quran is playing: she stays still (small things only, no dance, no drawing your eye).</summary>
    public Func<bool> QuranOn { get; set; } = () => false;

    /// <summary>Her heart's own word for how she is now (the door: what she does inside follows it).</summary>
    public string MoodWord => _heart.View().Tint.Mood.ToString().ToLowerInvariant();
    /// <summary>Her menu is open (or a show is running): no own actions.</summary>
    public bool Paused { get; set; }
    /// <summary>She is sulking after an angry shake: no moves of her own until it passes.</summary>
    public Func<bool> Sulking { get; set; } = () => false;
    private DateTimeOffset? _lastTypeAlong;
    private bool _forceTypeAlong;

    /// <summary>False on a test machine: typing tests must not get a random type-along (only a forced one).</summary>
    public bool RandomTypeAlong { get; set; } = true;

    /// <summary>Test mode: the next time you start typing she types along.</summary>
    public void ForceTypeAlong() => _forceTypeAlong = true;

    /// <summary>0.25: he used the computer within the last minute (her life faces never greet an empty room).</summary>
    public bool Active { get; private set; }
    /// <summary>0.25: his continuous work now (sheet E3 #59).</summary>
    public TimeSpan Working => _routine.Continuous;

    public ActivityLevel Level
    {
        get => _level;
        set { _level = value; Schedule(DateTimeOffset.Now); }
    }

    /// <summary>Test mode: act at the next tick (a given action, or her own choice).</summary>
    public void ActNow(LifeAction? action)
    {
        _forceNext = action ?? LifeAction.None;
        _due = DateTimeOffset.Now;
    }

    private bool Resting => _motion.Current is MotionKind.Hover or MotionKind.EyesFollow or MotionKind.LandAndSit or MotionKind.PerchWindow;

    private void Tick(DateTimeOffset now)
    {
        // Senses.
        var info = new LASTINPUTINFO { CbSize = (uint)sizeof(LASTINPUTINFO) };
        var sinceInput = Native.GetLastInputInfo(&info) != 0
            ? TimeSpan.FromMilliseconds(unchecked(Native.GetTickCount() - info.DwTime))
            : TimeSpan.MaxValue;
        Active = sinceInput < TimeSpan.FromMinutes(1);
        _routine.Tick(now, Active);
        HeartTick(now);
        bool typing = _typing.Update(_sinceKeyboard());
        if (typing != Typing)
        {
            Typing = typing;
            TypingChanged?.Invoke(typing);
            // "بتكتب معك": sometimes, when you start typing, she sits beside your window and taps along.
            if (typing && Enabled && !Paused && !Sulking() && Resting && !_director.Hidden && !_director.Quiet &&
                (_forceTypeAlong || (RandomTypeAlong && TypeAlongPolicy.Should(now, _lastTypeAlong, _rng.NextDouble()))))
            {
                _forceTypeAlong = false;
                if (_motion.TypeAlong(() => Typing))
                {
                    _lastTypeAlong = now;
                    Log.Write("life: TypeAlong");
                }
            }
        }
        // Her routine follows life: a test machine's own clock (CI runs at night too) never posts it into other stages.
        if (Enabled && _routine.TakeBreakDue()) _director.Post(EventKind.Break);
        // Her late-night mood is her own (settings «مزاجي بيتغيّر لحالو»): off, the moment is taken but not shown.
        if (Enabled && _routine.TakeLateNightDue() && AutoMood()) _director.Post(EventKind.LateNight);
        Housekeeping(now);
        // Something needs you (Claude asks, the timer is done, a reminder): she draws your eye, paced.
        if (!_director.Hidden && !Paused && _motion.Current is not (MotionKind.Drag or MotionKind.Throw or MotionKind.Goodbye or MotionKind.Game)
            && !SheetMoves.Is(_motion.Current)   // 0.25: the bell (#86) or a knock (#57) is already drawing his eye
            && _attention.ShouldPlay(_director.CurrentKey, now, DndOn() || AdhanOn() || QuranOn()))
        {
            Log.Write($"life: Attention for '{_director.CurrentKey}'");
            // 0.25 (sheet M3 #57): beside a window she knocks on it instead, half the time.
            var (fg, fgRect, _, perch) = ForegroundInfo.Current();
            if (perch && _rng.Next(2) == 0)
            {
                _motion.Aim(null, fgRect.Left + (fgRect.Right - fgRect.Left) / 2f < body0().X ? -1f : 1f);
                _motion.Play(MotionKind.TapWindow);
            }
            else _motion.Play(MotionKind.Attention);
        }
        if (!Enabled || Paused || Sulking()) return;
        var cursor = Native.CursorPos();
        var body = _motion.Body;
        Mouse(now, new Vector2(cursor.X, cursor.Y));
        WatchWindow();
        _cursorResting = _cursorRest.Update(now, new Vector2(cursor.X, cursor.Y),
            new Vector2(body.X + body.Width / 2, body.Y + body.Height / 2), _motion.DpiScale);
        if (_motion.Current != MotionKind.Dance) _ownDance = false;
        // His «ارقصي» runs its 12 s with or without music; her own dance waits on the music. Quiet times end either.
        if (_motion.Current == MotionKind.Dance && (DndOn() || CameraMicOn() || AdhanOn() || QuranOn() || _ownDance && (!_media.MusicPlaying || _media.VideoPlaying)))
        {
            Log.Write("life: the music stopped (or a video is in front), dance ends");
            _motion.Play(MotionKind.Hover);
        }
        if (_motion.PerchIsStale()) { _motion.Play(MotionKind.Wander); return; }   // her window moved, resized or closed
        if (Typing) { Waiting("you are typing"); StepAwayFromTyping(); return; }   // no own actions while you type

        // Away: she naps in the corner and wakes when you are back.
        bool away = Away();
        // Listening to the Quran without touching the PC is not being away for her face: no nap, no sleepy face —
        // but still none of her own actions.
        bool listening = QuranOn();
        if (away && !listening && !_sleepingForAway && Resting && !_director.Hidden)
        {
            _sleepingForAway = true;
            _motion.Play(_rng.Next(2) == 0 ? MotionKind.SleepInCorner : MotionKind.NapOnIcon);   // corner, or her favourite icon
            return;
        }
        if (!away && _sleepingForAway)
        {
            _sleepingForAway = false;
            if (_motion.Current is MotionKind.SleepInCorner or MotionKind.NapOnIcon) _motion.Play(MotionKind.Wake);
            Schedule(now);
            return;
        }
        if (_sleepingForAway || away) { Waiting("you are away"); return; }
        if (now < _due) { Waiting($"next turn at {_due.ToLocalTime():HH:mm:ss}"); return; }

        // A late-night nap she chose herself ends at her next turn.
        if (_ownSleep && _motion.Current == MotionKind.SleepInCorner)
        {
            _ownSleep = false;
            _motion.Play(MotionKind.Wake);
            Schedule(now);
            return;
        }

        var forced = _forceNext;
        _forceNext = null;
        var context = new LifeContext(Typing, _media.VideoPlaying || DndOn() || CameraMicOn() || AdhanOn() || QuranOn(), _media.MusicPlaying, away, _director.Hidden, !Resting,
            now.Hour, ForegroundInfo.IsPerchable(Native.GetForegroundWindow()), _cursorResting) { PlaysAlone = PlaysAlone(), Heart = HeartShown };
        var heartView = _heart.View();   // one view for this choice (the heart's weight on each action)
        var action = forced is { } f && f != LifeAction.None && !_director.Hidden
            ? f
            : LifeChooser.Choose(context, HeartShown ? (a => _prefs.Weight(a) * heartView.Bias(a)) : _prefs.Weight, _rng);
        if (action == LifeAction.None)   // not now: try again next second, same gap
        {
            Waiting(_director.Hidden ? "hidden" : !Resting ? $"busy ({_motion.Current})" : "nothing fits now");
            return;
        }

        switch (action)
        {
            case LifeAction.Flight:
                // A pattern that fits where she is (and doesn't end under the pointer); none fits: a wander.
                FlightPattern? flown = null;
                foreach (var p in FlightPath.Pool(_level).OrderBy(_ => _rng.Next()))   // 0.25: her pool by activity level
                    if (_motion.PlayFlight(p)) { flown = p; break; }
                if (flown is { } fp) Log.Write($"life: Flight {fp}{Why(context)}");
                else
                {
                    Log.Write($"life: Wander (no flight fits here){Why(context)}");
                    action = LifeAction.Wander;
                    _motion.Play(MotionKind.Wander);
                }
                break;
            case LifeAction.Moment:
                if (PlayMoment() is { } moment) { Log.Write($"life: Moment {moment}{Why(context)}"); break; }
                // An event face is showing: her face stays; a slow breath instead of nothing.
                Log.Write($"life: no Moment over the '{_expressionKey()}' face, Breathe instead");
                action = LifeAction.Breathe;
                _motion.Play(MotionKind.Breathe);
                break;
            default:
                Log.Write($"life: {action}{Why(context)}");
                _motion.Play(action switch
                {
                    LifeAction.Wander => MotionKind.Wander,
                    LifeAction.PeekTaskbar => MotionKind.PeekTaskbar,
                    LifeAction.PerchWindow => MotionKind.PerchWindow,
                    LifeAction.CelebrateLoop => MotionKind.CelebrateLoop,
                    LifeAction.PlayWithMoon => MotionKind.PlayWithMoon,
                    LifeAction.Curious => MotionKind.Curious,
                    LifeAction.Dance => MotionKind.Dance,
                    LifeAction.Breathe => MotionKind.Breathe,
                    LifeAction.OrbitCursor => MotionKind.OrbitCursor,
                    LifeAction.FollowCursor => MotionKind.FollowCursor,
                    LifeAction.HideBehindWindow => MotionKind.HideBehindWindow,
                    LifeAction.HopIcons => MotionKind.HopIcons,
                    LifeAction.WalkTaskbar => MotionKind.WalkTaskbar,
                    LifeAction.Stretch => MotionKind.Stretch,
                    LifeAction.Yawn => MotionKind.Yawn,
                    LifeAction.ScratchHead => MotionKind.ScratchHead,
                    LifeAction.WatchYou => MotionKind.WatchYou,
                    LifeAction.HopWindows => MotionKind.HopWindows,
                    LifeAction.MoonToss => MotionKind.MoonToss,
                    LifeAction.ChaseButterfly => MotionKind.ChaseButterfly,
                    _ when Sahar.Core.Motion.HeartMoves.IsHeart(action) => Sahar.Core.Motion.HeartMoves.MotionFor(action),   // 0.22 her heart's moves
                    _ when SheetMoves.MotionFor(action) is { } sheet => sheet,   // 0.25 the sheets' idle moves
                    _ => MotionKind.SleepInCorner,
                });
                break;
        }
        _waiting = null;
        _ownSleep = action == LifeAction.SleepInCorner;
        _ownDance = action == LifeAction.Dance;
        _memory.Started(action, now);
        _lastAction = action;
        Actions++;
        Schedule(now);
    }

    /// <summary>A small face moment; only while her face is her own (never over an event's face).</summary>
    private MomentKind? PlayMoment()
    {
        // Her own face is idle, or music's headphones (sticky while something plays); never an event's face.
        if (_director.CurrentKey is not ("idle" or "music") || _expressionKey() is not ("idle" or "music")) return null;
        var kind = Enum.GetValues<MomentKind>()[_rng.Next(Enum.GetValues<MomentKind>().Length)];
        var (eyes, mouth, seconds) = Moments.Face(kind);
        _face(eyes, mouth, seconds);
        if (kind == MomentKind.Giggle) _poke();
        return kind;
    }

    /// <summary>Logs why she is not acting, once per change of reason (a new "next turn at" time is not a new reason).</summary>
    private void Waiting(string reason)
    {
        var kind = Sahar.Core.Diagnostics.LogRules.WaitKind(reason);
        if (kind == _waiting) return;
        _waiting = kind;
        Log.Write($"life: waiting: {reason}");
    }

    private static string Why(LifeContext c) =>
        (c.MusicPlaying ? " (music)" : "") + (c.VideoPlaying ? " (video in front)" : "") + (c.CursorResting ? " (pointer resting)" : "");

    public const float NearTypingDip = 120f, AvoidTypingDip = 150f;

    /// <summary>Where you are typing: the caret, or the mouse pointer in apps without a system caret.</summary>
    private static RectF TypingSpot(out RectI window) => TypingSpot(out window, out _);

    private static RectF TypingSpot(out RectI window, out bool fromCaret)
    {
        var (hwnd, w, caret, _) = ForegroundInfo.Current();
        window = w;
        fromCaret = hwnd != 0 && caret is not null;
        if (caret is { } c && fromCaret) return new RectF(c.Left, c.Top, Math.Max(1, c.Right - c.Left), Math.Max(1, c.Bottom - c.Top));
        var p = Native.CursorPos();
        return new RectF(p.X, p.Y, 1, 20);
    }

    private IReadOnlyList<RectF> TypingAvoid()
    {
        var spot = TypingSpot(out var w);
        float m = AvoidTypingDip * _motion.DpiScale;
        var areas = new List<RectF> { new(spot.X - m, spot.Y - m, spot.Width + 2 * m, spot.Height + 2 * m) };
        if (w.Right > w.Left) areas.Add(new RectF(w.Left, w.Top, w.Right - w.Left, (w.Bottom - w.Top) / 4f));   // title and toolbar
        return areas;
    }

    /// <summary>If she is close to where you are typing, she drifts somewhere else (not counted as an own action).</summary>
    private void StepAwayFromTyping()
    {
        if (_director.Hidden || !Resting) return;
        var spot = TypingSpot(out _, out bool fromCaret);
        var body = _motion.Body;
        // Without a caret the pointer stands in for the typing spot, unless the pointer is on her: then you are
        // playing with her, not typing next to her.
        float pad = 40 * _motion.DpiScale;
        if (!fromCaret && spot.X >= body.X - pad && spot.X <= body.X + body.Width + pad &&
            spot.Y >= body.Y - pad - body.Height / 2 && spot.Y <= body.Y + body.Height + pad) return;
        var d = Vector2.Distance(new Vector2(body.X + body.Width / 2, body.Y + body.Height / 2),
            new Vector2(spot.X + spot.Width / 2, spot.Y + spot.Height / 2));
        if (d < NearTypingDip * _motion.DpiScale + body.Width / 2) _motion.Play(MotionKind.Wander);
    }

    // ---------- 0.25 the sheet moves' triggers ----------

    private readonly MoveGate _moveGate = new();
    private readonly MousePlay _mouse = new();
    private readonly WindowWatch _windows = new();
    private System.Numerics.Vector2 body0() => new(_motion.Body.X + _motion.Body.Width / 2, _motion.Body.Y + _motion.Body.Height / 2);

    /// <summary>A sheet move, only while she is calm (never hidden, over a fullscreen app or a video, while he types, a
    /// menu or game is open, she sulks or moves) and each kind at most once per its cooldown (Core MoveGate).</summary>
    public bool TrySheetMove(MotionKind k, System.Numerics.Vector2? target = null, float? side = null)
    {
        if (!Enabled || Paused || Sulking()) return false;
        bool calm = MoveGate.Calm(_director.Hidden, _director.Where != Sahar.Core.Brain.FullscreenWhere.None, _media.VideoPlaying, Typing, !Resting)
            && !MoveGate.Quiet(k, DndOn(), CameraMicOn(), AdhanOn() || QuranOn());
        if (!_moveGate.May(k, DateTimeOffset.Now, calm)) return false;
        _motion.Aim(target, side);
        _motion.Play(k);
        Log.Write($"life: {k} (sheet)");
        return true;
    }

    private void Mouse(DateTimeOffset now, System.Numerics.Vector2 cursor)
    {
        if (!Enabled || Paused || _director.Hidden) return;
        var g = _mouse.Update(now, cursor, _motion.Body, _motion.DpiScale);
        if (MousePlay.MotionFor(g) is { } k) TrySheetMove(k, side: cursor.X < body0().X ? -1f : 1f);
    }

    /// <summary>Sheet M3 #51–53: the window in front closed, went down to the bar, or filled the screen.</summary>
    private void WatchWindow()
    {
        var (fg, rect, zoomed) = ForegroundInfo.Watchable();
        // Only real windows (at least 320 × 240 DIP): a closing dialog or popup is not worth a flight.
        float dpi = _motion.DpiScale;
        if (fg != 0 && (rect.Right - rect.Left < 320 * dpi || rect.Bottom - rect.Top < 240 * dpi)) (fg, rect, zoomed) = (0, default, false);
        nint watched = _windows.Watched;
        bool exists = watched == 0 || Native.IsWindow(watched) != 0;
        bool iconic = watched != 0 && exists && Native.IsIconic(watched) != 0;
        var (change, where) = _windows.Update(fg, new RectF(rect.Left, rect.Top, rect.Right - rect.Left, rect.Bottom - rect.Top), zoomed, exists, iconic);
        if (WindowWatch.MotionFor(change) is not { } k) return;
        var size = new System.Numerics.Vector2(_motion.Body.Width, _motion.Body.Height);
        var work = _motion.WorkArea;
        System.Numerics.Vector2 target = change switch
        {
            // Where it was: her middle at its middle.
            WindowChange.Closed => new(where.X + where.Width / 2 - size.X / 2, where.Y + where.Height / 2 - size.Y / 2),
            // On its title bar (her bottom at its lower edge, about 32 DIP down).
            WindowChange.Maximized => new(_motion.Body.X, Math.Max(work.Y, where.Y + 32 * _motion.DpiScale - size.Y)),
            // Down to the bar under it.
            _ => new(where.X + where.Width / 2 - size.X / 2, work.Bottom - size.Y),
        };
        target = new(Math.Clamp(target.X, work.X, work.Right - size.X), Math.Clamp(target.Y, work.Y, work.Bottom - size.Y));
        TrySheetMove(k, target);
    }

    /// <summary>0.22: an event for her heart (a fixed name of heart.json; unknown names are ignored).</summary>
    public void Feel(string ev)
    {
        _heart.Post(ev, DateTimeOffset.Now);
        ShowHeart();
    }

    /// <summary>Each second: the heart fades and grows; the Quran and the adhan calm her as they start.</summary>
    private void HeartTick(DateTimeOffset now)
    {
        _heart.Tick(now);
        bool quran = QuranOn(), adhan = AdhanOn();
        if (quran && !_quranWas) _heart.Post("quran", now);
        if (adhan && !_adhanWas) _heart.Post("adhan", now);
        // 0.25 (sheet M4 #99): the Quran and the adhan's calm — she meditates where she is.
        if ((quran && !_quranWas) || (adhan && !_adhanWas)) TrySheetMove(MotionKind.Meditate);
        (_quranWas, _adhanWas) = (quran, adhan);
        ShowHeart();
    }

    /// <summary>The face and the tint follow the heart (only what changed is passed on).</summary>
    public void ShowHeart()
    {
        var view = _heart.View();
        string? face;
        if (!HeartShown) { _faceHold.Reset(); face = null; }   // cleared by his setting: not a feeling's change, no hold
        else
        {
            // 0.26.1 (#5): the face holds a feeling ≥ 60 s; the tint (below) and the heart's numbers are untouched.
            var candidate = view.Face;
            float shownValue = 0f;
            foreach (var (rf, rv) in view.Ranked)
                if (_heartFace is not null && view.FaceOf(rf, rv) == _heartFace && rv > shownValue) shownValue = rv;
            face = _faceHold.Next(candidate, view.FaceLead.Value, shownValue, DateTimeOffset.Now);
        }
        if (face != _heartFace)
        {
            var (f, v) = view.Dominant;
            Log.Write(string.Create(CultureInfo.InvariantCulture, $"heart: face {face ?? "idle"} ({Feelings.Of(f).Wire} {v:0.00})"));
            _heartFace = face;
            _director.Refresh();
        }
        (Sahar.Core.Art.Mood? Mood, float Amount) tint = HeartShown ? (view.Tint.Mood, view.Tint.Amount) : (null, 0f);
        if (tint != _tint)
        {
            _tint = tint;
            Tint(tint.Mood == Sahar.Core.Art.Mood.Calm ? null : tint.Mood, tint.Amount);
        }
    }

    /// <summary>«روقي» (the settings page): back to calm now.</summary>
    public void CalmDown()
    {
        _heart.Calm(DateTimeOffset.Now);
        Log.Write("heart: calm (asked)");
        ShowHeart();
        SaveHeart();
    }

    public bool SaveHeart()
    {
        if (!KeepOnExit || _heartUnread) return false;   // «امسح كل شي عني»: nothing is written back; 1أ: nor over a heart she could not read
        if (HeartStore.Save(_heartPath, _heart, DateTimeOffset.Now)) return true;
        Log.Write("heart.json not saved");
        return false;
    }

    /// <summary>A poke shortly after one of her own actions: she learns you liked it.</summary>
    public void OnPoked()
    {
        Feel("poked");
        _shy.Update(DateTimeOffset.Now, 0, clicked: true);
        if (_memory.TakeForFeedback(DateTimeOffset.Now) is { } a) _prefs.Liked(a);   // once per action
    }

    private void OnDragStarted()
    {
        var now = DateTimeOffset.Now;
        Feel("dragged");
        if (_memory.TakeForFeedback(now) is { } a) _prefs.Disliked(a);
        Schedule(now);   // being grabbed restarts the wait
    }

    private void Schedule(DateTimeOffset now) =>
        _due = now + (_gapOverride ?? LifeTiming.NextGap(_level, _rng, _routine.BusyFactor(now.Hour)) * (HeartShown ? _heart.View().Tempo : 1f));

    private void Housekeeping(DateTimeOffset now)
    {
        var today = DateOnly.FromDateTime(now.DateTime);
        if (today != _lastDecay) { _lastDecay = today; _prefs.Decay(); }
        if (now - _lastSave >= SaveEvery) Save();
    }

    public void Save()
    {
        _lastSave = DateTimeOffset.Now;
        if (!_lifeUnread) try { LifeStore.Save(_path, new LifeState(1, _prefs.ToState(), _routine.ProfileToState(), _lastDecay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture))); }
        catch (Exception e) { Log.Write($"life.json not saved: {Sahar.Core.Diagnostics.LogRules.Kind(e)}"); }
        SaveHeart();
    }

    /// <summary>Test-mode diagnostics: space-separated key=value pairs.</summary>
    public string Describe()
    {
        var next = Math.Max(0, (_due - DateTimeOffset.Now).TotalSeconds);
        var weights = string.Join(",", Enum.GetValues<LifeAction>().Where(a => a != LifeAction.None)
            .Select(a => string.Create(CultureInfo.InvariantCulture, $"{a}:{_prefs.Weight(a):0.00}")));
        return string.Create(CultureInfo.InvariantCulture,
            $"level={_level} enabled={(Enabled ? "true" : "false")} next={next:0.0} last={_lastAction} " +
            $"typing={(Typing ? "true" : "false")} quiet={(_director.Quiet ? "true" : "false")} video={(_media.VideoPlaying ? "true" : "false")} actions={Actions} weights={weights} spot={SpotText()}");
    }

    private static string SpotText()
    {
        var s = TypingSpot(out _);
        return string.Create(CultureInfo.InvariantCulture, $"{s.X + s.Width / 2:0},{s.Y + s.Height / 2:0}");
    }

    /// <summary>1أ: held by another program at her start: they stay as they are until her next one.</summary>
    private readonly bool _heartUnread, _lifeUnread;

    /// <summary>False after «امسح كل شي عني»: what she learned is not written back on the way out.</summary>
    public bool KeepOnExit { get; set; } = true;

    public void Dispose()
    {
        _timer.Stop();
        if (KeepOnExit) Save();
    }
}
