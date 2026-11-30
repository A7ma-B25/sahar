using Sahar.Core.Brain;
using Sahar.Engine.Diagnostics;
using Sahar.Engine.Senses;
using Windows.System;
using BrainCore = Sahar.Core.Brain.Brain;

namespace Sahar.Engine.Host;

/// <summary>
/// Ties senses to the brain and the brain to what she shows. Ticks every 250 ms and on every event;
/// plays the brain's expression when it changes and hides her when something is fullscreen on her monitor (0.10.1:
/// fullscreen on another monitor keeps her shown, only quiet). 0.17.2 (owner: other apps lagged): the fullscreen check
/// (SHQueryUserNotificationState and the foreground window's shape) runs on a foreground change and once a second
/// (every 250 ms only while a fullscreen is being confirmed), never while he hid her himself.
/// </summary>
internal sealed class Director
{
    private readonly BrainCore _brain = new();
    private readonly FullscreenDebounce _debounce = new();
    private readonly Action<string> _express;
    private readonly Action<bool> _setHidden;
    private readonly DispatcherQueueTimer _timer, _fsTimer;
    private bool _fsPending, _askedHidden;
    private string _lastKey = "idle";
    private readonly Func<nint, int> _monitorIndex;
    private readonly Func<int> _herMonitor;
    private FullscreenWhere _fullscreen = FullscreenWhere.None;
    private bool _hidden, _dnd, _cameraMic, _adhan, _quran;
    private DateTimeOffset _hiddenUntil;

    /// <param name="monitorIndex">A monitor handle's index in her monitor list (<see cref="FullscreenScope.UnknownMonitor"/> if not in it).</param>
    /// <param name="herMonitor">The index of the monitor she is on.</param>
    public Director(DispatcherQueue ui, Action<string> express, Action<bool> setHidden, Func<nint, int> monitorIndex, Func<int> herMonitor)
    {
        _monitorIndex = monitorIndex;
        _herMonitor = herMonitor;
        _express = express;
        _setHidden = setHidden;
        _timer = ui.CreateTimer();
        _timer.Interval = TimeSpan.FromMilliseconds(250);
        _timer.IsRepeating = true;
        _timer.Tick += (_, _) => Safe(Tick);
        _timer.Start();
        _fsTimer = ui.CreateTimer();
        _fsTimer.Interval = TimeSpan.FromSeconds(1);
        _fsTimer.IsRepeating = true;
        _fsTimer.Tick += (_, _) => Safe(() => { CheckFullscreen(); Tick(); });
        _fsTimer.Start();
        Foreground.Changed += () => Safe(() => { Perf.Count("hook.foreground"); CheckFullscreen(); Tick(); });
    }

    /// <summary>0.17.2: «خبّيني ساعة» is on (he hid her; not a fullscreen app): her sensors rest and her brain unloads.</summary>
    public bool AskedHidden => _askedHidden;
    public event Action<bool>? AskedHiddenChanged;

    public bool Hidden => _hidden;
    /// <summary>Where the fullscreen app is, seen from her (0.13: the knock), and its monitor's handle.</summary>
    public FullscreenWhere Where => _fullscreen;
    public nint FullscreenMonitor { get; private set; }
    /// <summary>The expression she rests on right now (what transient expressions return to): the brain's, or — when
    /// the brain has none — her heart's face (0.22 heart §6).</summary>
    public string CurrentKey => _lastKey;
    /// <summary>0.22: the brain's own key (events by priority), without the heart's face.</summary>
    public string BrainKey { get; private set; } = "idle";
    /// <summary>0.22: no event face is showing (her own face: idle, music's headphones, or her heart's face).</summary>
    public bool OwnFace => BrainKey is "idle" or "music";
    /// <summary>0.22: her heart's face while no event shows (null = her idle face). Read on every tick.</summary>
    public Func<string?> HeartFace { get; set; } = () => null;
    /// <summary>0.25: her life face's moment (an occasion, the time, the weather), above her heart's face; null = none.</summary>
    public Func<string?> LifeMoment { get; set; } = () => null;
    /// <summary>0.25: what plays in front of him (a video, a game, a podcast, reading), below her heart's face; null = none.</summary>
    public Func<string?> LifeSticky { get; set; } = () => null;
    /// <summary>0.22: every posted event (her heart listens).</summary>
    public event Action<EventKind>? Posted;
    /// <summary>0.22: the heart's face changed: show it now.</summary>
    public void Refresh() => Tick();

    private static void Safe(Action a)
    {
        try { a(); }
        catch (Exception e) { Diagnostics.Log.Write($"director error: {Sahar.Core.Diagnostics.LogRules.Describe(e)}"); }
    }

    public void Post(EventKind k) => Post(k, null);

    public void Post(EventKind k, TimeSpan? ttl)
    {
        _brain.Post(k, DateTimeOffset.UtcNow, ttl);
        Posted?.Invoke(k);
        Tick();
    }

    /// <summary>Ends an event now (a poke dismisses the timer's face).</summary>
    public void End(EventKind k)
    {
        _brain.End(k);
        Tick();
    }

    /// <summary>Her own "do not disturb" (quiet, alongside fullscreen).</summary>
    public void SetDnd(bool on)
    {
        _dnd = on;
        ApplyQuiet();
    }

    /// <summary>The camera or microphone is in use: quiet (no comments, no sounds).</summary>
    public void SetCameraMic(bool on)
    {
        _cameraMic = on;
        ApplyQuiet();
    }

    /// <summary>The minutes after a prayer's time: quiet (no comments, no sounds, small things only).</summary>
    public void SetAdhan(bool on)
    {
        if (on == _adhan) return;
        _adhan = on;
        ApplyQuiet();
    }

    public bool Adhan => _adhan;

    /// <summary>The Quran is playing: quiet, and her resting face is the quran face (events still show above it).</summary>
    public void SetQuran(bool on)
    {
        if (on == _quran) return;
        _quran = on;
        ApplyQuiet();
        Tick();
    }

    public bool Quran => _quran;

    /// <summary>A face that needs you appeared (timer done, a reminder, Claude asking).</summary>
    public event Action? NeedsYou;

    /// <summary>Quiet (no comments, no sounds): fullscreen anywhere — her own monitor or another — counts.</summary>
    public bool Quiet => _fullscreen != FullscreenWhere.None || _dnd || _cameraMic || _adhan || _quran;

    private void ApplyQuiet() =>
        _brain.SetQuiet((_fullscreen == FullscreenWhere.Hers ? QuietReason.Fullscreen : QuietReason.None) | (_dnd ? QuietReason.DoNotDisturb : QuietReason.None) |
            (_cameraMic ? QuietReason.CameraOrMic : QuietReason.None) | (_adhan ? QuietReason.Adhan : QuietReason.None) |
        (_quran ? QuietReason.Quran : QuietReason.None));

    /// <summary>"Hide 1 h" from the tray; <see cref="TimeSpan.Zero"/> shows her again (tray click).</summary>
    public void HideFor(TimeSpan span)
    {
        _hiddenUntil = DateTimeOffset.UtcNow + span;
        Tick();
    }

    private void CheckFullscreen()
    {
        if (_askedHidden) return;   // he hid her: nothing to hide from
        nint monitor = 0;
        Perf.Measure("director.fullscreen", () => monitor = FullscreenWatcher.CheckMonitor());
        if (monitor != 0) FullscreenMonitor = monitor;
        bool any = _debounce.Update(monitor != 0, DateTimeOffset.UtcNow);
        // A fullscreen seen but not yet confirmed (750 ms): look again soon, then back to once a second.
        bool pending = monitor != 0 && !any;
        if (pending != _fsPending) { _fsPending = pending; _fsTimer.Interval = TimeSpan.FromMilliseconds(pending ? 250 : 1000); }
        int index = any ? _monitorIndex(monitor) : FullscreenScope.NoMonitor, her = _herMonitor();
        // Re-checked every tick: moved onto the fullscreen app's monitor, she hides; when it ends she comes back.
        var where = FullscreenScope.Where(index, her);
        if (where == _fullscreen) return;
        var was = _fullscreen;
        _fullscreen = where;
        // Why: monitor indexes and the window class only (never a title), so "she vanished over X" can be traced.
        string verb = where switch
        {
            FullscreenWhere.Hers => "hide",
            FullscreenWhere.Elsewhere => "elsewhere",
            _ => was == FullscreenWhere.Hers ? "show" : "over",
        };
        string at = index switch { FullscreenScope.NoMonitor => "none", FullscreenScope.UnknownMonitor => "unknown", _ => index.ToString(System.Globalization.CultureInfo.InvariantCulture) };
        Log.Write($"fullscreen: {verb} (monitor {at}, hers {her}; {FullscreenWatcher.Reason()})");
        ApplyQuiet();
    }

    private void Tick()
    {
        var now = DateTimeOffset.UtcNow;
        var output = _brain.Tick(now);
        BrainKey = output.ExpressionKey;
        var key = QuranFace.Over(output.ExpressionKey, _quran);
        // 0.22/0.25: events still win by priority; then a life moment, her heart's face, what plays in front of him.
        if (key is "idle" or "music" && LifeMoment() is { Length: > 0 } moment) key = moment;
        else if (key == "idle" && HeartFace() is { Length: > 0 } heart) key = heart;
        else if (key is "idle" or "music" && LifeSticky() is { Length: > 0 } sticky) key = sticky;
        if (key != _lastKey)
        {
            _lastKey = key;
            _express(key);
            if (Sahar.Core.Life.AttentionPacer.NeedsYou(key)) NeedsYou?.Invoke();
        }
        bool asked = now < _hiddenUntil;
        if (asked != _askedHidden)
        {
            _askedHidden = asked;
            Log.Write($"hidden by him: {(asked ? "on (sensors rest, brain unloads)" : "off")}");
            AskedHiddenChanged?.Invoke(asked);
        }
        bool hidden = output.Hidden || now < _hiddenUntil;
        if (hidden != _hidden)
        {
            _hidden = hidden;
            Log.Write($"hidden: {(hidden ? "on" : "off")} ({(output.Hidden ? "fullscreen" : now < _hiddenUntil ? "asked" : "fullscreen over")})");
            _setHidden(hidden);
        }
    }
}
