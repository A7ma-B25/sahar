using Sahar.Engine.Activities;
using Sahar.Engine.Games;
using Sahar.Core.Games;
using System.Globalization;
using System.Numerics;
using Sahar.Core.Art;
using Sahar.Core.Expressions;
using Sahar.Core.Geometry;
using Sahar.Core.Menu;
using Sahar.Core.Protocol;
using Sahar.Core.Settings;
using Sahar.Engine.Diagnostics;
using Sahar.Core.Brain;
using Sahar.Core.Motion;
using Sahar.Engine.Host;
using Sahar.Engine.Input;
using Sahar.Engine.Life;
using Sahar.Engine.Menu;
using Sahar.Engine.Tools;
using Sahar.Core.Tools;
using Sahar.Core.Update;
using Sahar.Core.Senses;
using Sahar.Core.Life;
using Sahar.Engine.Motion;
using Sahar.Engine.Pipe;
using Sahar.Engine.Render;
using Sahar.Engine.Senses;

namespace Sahar.Engine;

/// <summary>Wires the windows, the compositor and the pipe together and runs the message loop.</summary>
internal sealed unsafe class App
{
    /// <summary>«امسح كل شي عني» (the settings app's erase-all): set before the engine quits; Program erases her data
    /// folder once everything is disposed (so nothing writes it back).</summary>
    public static bool EraseRequested { get; private set; }
    private static Task<PipeReply>? Erasing;

    /// <summary>1أ: the first pass may still be going when she exits: two at once would each find the other's files «in use».</summary>
    public static void WaitForErase()
    {
        try { Erasing?.Wait(); }
        catch (AggregateException) { }   // the pass after this one takes what it left
    }

    private readonly EngineOptions _options;
    private readonly StateReporter _state = new();

    public App(EngineOptions options) => _options = options;

    public int Run()
    {
        var ui = CompositionHost.EnsureDispatcherQueue();
        var (_, work, dpi) = Native.MonitorAt(new POINT());
        // A 1-px placeholder until her first position: the stage sizes the overlay to her (never a whole monitor).
        var overlay = new OverlayWindow(_options.Capturable, new RectI(work.Right - 1, work.Bottom - 1, work.Right, work.Bottom));
        using var host = new CompositionHost(overlay.Hwnd);
        // Settings: a bad or locked file never stops her (defaults); a failed load also blocks saves (SettingsStore).
        var settingsLog = new Sahar.Core.Diagnostics.OneShot();
        var settings = new SaharSettings();
        try { settings = SettingsStore.Load(SettingsStore.DefaultPath); }
        catch (Exception e) { Log.Write($"settings: not loaded ({e.GetType().Name})"); }
        Address.You = settings.UserGender;   // her words agree with who she talks to
        Address.Name = settings.UserName;
        Win.AllowCapture(settings.AllowCapture);   // 0.15 T8: the overlay is open already; every later window follows
        // Two programs write settings.json (0.12): every save is load → change → save under the store's lock, never a
        // whole copy kept in memory, so a change the settings app made meanwhile is kept. A refused save keeps what she
        // has in memory and logs once per kind; never the path (it holds the user name).
        // What the file holds beyond her own change (the settings app saved it, its reload not here yet) is applied
        // too, never just absorbed (review fix m4): set once the parts it applies exist.
        Action<SaharSettings, SaharSettings> applyOthers = (_, _) => { };
        void Save(Func<SaharSettings, SaharSettings> change)
        {
            var mine = change(settings);
            settings = mine;
            try
            {
                var saved = SettingsStore.Update(SettingsStore.DefaultPath, change);
                settings = saved;
                applyOthers(mine, saved);
            }
            catch (Exception e) { if (settingsLog.First(e.GetType().Name)) Log.Write(e is SettingsSaveRefusedException ? "settings: not saved (the file could not be read; it is kept)" : $"settings: not saved ({e.GetType().Name})"); }
        }
        // Overlay coordinates are screen pixels (Origin 0,0): the stage shifts the composition root by the window's place.
        // Her saved size (small 48, medium 80, large 120 DIP; 0.12: it was always medium before).
        var sahar = new SaharVisual(host, Rig.Load(), (float)settings.Size, dpi / 96f) { Origin = Vector2.Zero };
        sahar.Position = StartPosition(sahar, work);
        sahar.SetInnerStars(settings.InnerStars);
        // Her soul (0.10a): float, sway, leaf lag, hop, look and blink on the compositor; her original loops beside it.
        var soul = new SoulLayer(sahar, ui);
        // Windows "Animation effects" off: no idle motion, instant state changes (spec §2). A test machine (the CI
        // runner has them off) ignores Windows here: only the pipe's debug-reduced-motion turns it on there.
        bool machineReduced = ReducedMotion.AnimationsOff();
        if (machineReduced) Log.Write(_options.TestMode ? "motion: Windows animation effects off (ignored in test mode)" : "motion: reduced on");
        soul.SetReducedMotion(machineReduced && !_options.TestMode);
        ExpressionPlayer.Reduced = soul.Reduced;
        IdleAnimations.Start(sahar, soul.Reduced);
        soul.Start();
        var player = new ExpressionPlayer(sahar, soul);
        sahar.Rescaled += () =>
        {
            IdleAnimations.Start(sahar, soul.Reduced);
            soul.Start();
            player.Reapply();
        };
        host.DeviceLost += () =>
        {
            sahar.Redraw();
            soul.Start();
            player.Reapply();
        };

        var input = new InputWindow(_options.Capturable, sahar.HitRect);
        void ShapeInput() => input.Shape(RigScale.HitParts(sahar.Scale), RigScale.HitCorner(sahar.Scale));   // 0.27 bug 9: her shape, not a rectangle
        sahar.Rescaled += () => Safe(ShapeInput);
        ShapeInput();
        _state.Bounds = () =>
        {
            var b = sahar.BodyRect;
            return (b.Left, b.Top, b.Right - b.Left, b.Bottom - b.Top);
        };

        // DPI follows the monitor holding most (≥ 60 %) of her body; a rescale keeps her body centre in place.
        var monitors = Monitors.All();
        int monitorIndex = -1;
        // A spare overlay window: a need that moves the overlay's corner moves her drawing to it in one commit (0.11).
        var spareOverlay = new OverlayWindow(_options.Capturable, new RectI(work.Right - 1, work.Bottom - 1, work.Right, work.Bottom),
            visible: false, title: "Sahar spare");
        var stage = new OverlayStage(overlay, host.Target, spareOverlay, host.AddTarget(spareOverlay.Hwnd), host.Root,
            monitors.Select(m => m.Bounds).ToList());
        RectF Canvas() => new(sahar.Position.X, sahar.Position.Y, sahar.CanvasPx.Width, sahar.CanvasPx.Height);
        sahar.Need = (who, area) => stage.Need(who, area);
        ActivityHub? acts = null;   // 0.13: her tag follows her (set below, once the menu and the senses exist)
        SpeechBubble? speechRef = null;   // 0.16: her bubble follows her too (set once it exists)
        void MoveTo(Vector2 position)
        {
            sahar.Position = position;
            var b = sahar.BodyRect;
            var body = new RectF(b.Left, b.Top, b.Right - b.Left, b.Bottom - b.Top);
            monitorIndex = Placement.ChooseMonitor(body, monitors.Select(m => new RectF(m.Bounds.Left, m.Bounds.Top,
                m.Bounds.Right - m.Bounds.Left, m.Bounds.Bottom - m.Bounds.Top)).ToList(), monitorIndex);
            float dpi = monitors[Math.Clamp(monitorIndex, 0, monitors.Count - 1)].DpiScale;
            if (dpi != sahar.DpiScale)
            {
                var centre = new Vector2(body.X + body.Width / 2, body.Y + body.Height / 2);
                sahar.SetSize(sahar.BodyDip, dpi);
                var units = SaharVisual.BodyUnits;
                sahar.Position = centre - new Vector2(units.X + units.Width / 2, units.Y + units.Height / 2) * sahar.Scale;
            }
            // One batch per move: her input window and the overlay (position only while the size stays).
            stage.Follow(Canvas(), sahar.DpiScale, input.MoveTo(sahar.HitRect));
            acts?.OnMoved();
            speechRef?.OnMoved();
        }
        MoveTo(sahar.Position);   // her monitor, her DPI, and the overlay on her from the first frame

        using var ticker = new Ticker();
        Director? director = null;
        void Show(string key)
        {
            if (key == _state.Expression) return;
            player.Play(ExpressionCatalog.Get(key));
            _state.Expression = key;
        }
        // Expressions from motions and the mouse are transient: after a moment she returns to the brain's face.
        var revert = ui.CreateHeldTimer();
        revert.IsRepeating = false;
        revert.Tick += (_, _) => Safe(() => Show(director?.CurrentKey ?? "idle"));
        void Express(string key, bool transient)
        {
            revert.Stop();
            if (key.Length == 0) { Show(director?.CurrentKey ?? "idle"); return; }
            Show(key);
            if (transient)
            {
                revert.Interval = TimeSpan.FromMilliseconds(key == "poked" ? 1600 : 2000);
                revert.Start();
            }
        }
        // A passing face (a moment, a curious look): back to her expression's own face afterwards.
        var faceTimer = ui.CreateHeldTimer();
        faceTimer.IsRepeating = false;
        faceTimer.Tick += (_, _) => Safe(() => sahar.SetFace(player.Current.Eyes, player.Current.Mouth, ExpressionPlayer.Fade));
        // Only over her own face (idle, or music's headphones): never over an event's face (permission, error…).
        void Face(Eyes eyes, Mouth mouth, float seconds)
        {
            if (_state.Expression is not ("idle" or "music")) return;
            sahar.SetFace(eyes, mouth, ExpressionPlayer.Fade);
            faceTimer.Stop();
            faceTimer.Interval = TimeSpan.FromSeconds(seconds);
            faceTimer.Start();
        }
        var motion = new MotionController(sahar, player, ticker, MoveTo, Express, Face, soul);
        soul.Motion = () => motion.Current;
        soul.Still = () => motion.Still;
        soul.Grounded = () => player.Current.Extras.HasFlag(Sahar.Core.Expressions.Extras.Grounded);
        soul.CurrentFace = () => (player.Current.Eyes, player.Current.Mouth);
        void SetReduced(bool on)
        {
            if (on == soul.Reduced) return;
            soul.SetReducedMotion(on);
            ExpressionPlayer.Reduced = on;
            IdleAnimations.Start(sahar, on);
            Log.Write($"motion: reduced {(on ? "on" : "off")}");
        }
        overlay.SettingChanged += () => Safe(() => { if (!_options.TestMode) SetReduced(ReducedMotion.AnimationsOff()); });
        _state.MotionName = () => motion.Current.ToString();
        LifeDirector? life = null;
        using var menu = new MenuCard(host, _options.Capturable, () => motion.Body, sahar, ui) { Need = stage.Need };
        Director? dismissDirector = null;
        Action<bool>? stopShow = null;
        Func<bool> dismissSpeech = () => false;
        Action clearSpeech = () => { };
        Func<bool> sulkPoke = () => false;
        Func<bool> showRunning = () => false;
        Action poke = () => { };
        Sahar.Engine.Surfaces.Door? visit = null;
        bool asked = false;   // hidden by him or by a fullscreen app (not by the door)
        _ = new InputController(input, motion, () => poke(), how =>
        {
            // Opening (spec §0.6): right-click and the shortcut by default; a refused double-click is a poke, as ever.
            var trigger = how == "double" ? MenuTrigger.DoubleClick : MenuTrigger.RightClick;
            if (!MenuOpenRule.Allows(settings.MenuOpen, trigger)) { if (trigger == MenuTrigger.DoubleClick) poke(); return; }
            if (_state.Hidden || motion.Current is MotionKind.Drag or MotionKind.Throw) return;
            visit?.NotNow();
            if (showRunning()) stopShow?.Invoke(false);   // first, so the card opens around where she stays
            menu.Toggle(how);
        });
        poke = () =>
        {
            // A click during her show stops it.
            if (showRunning()) { stopShow?.Invoke(false); return; }
            if (sulkPoke()) return;        // sulking: "هِم!", or the third poke makes up
            if (dismissSpeech()) return;   // a click on her closes her comment (and she'll comment less)
            // A poke on the timer's face says "seen": it goes away.
            bool seen = dismissDirector?.CurrentKey is "timer-done" or "reminder";
            if (dismissDirector?.CurrentKey == "timer-done") dismissDirector.End(EventKind.TimerDone);
            if (dismissDirector?.CurrentKey == "reminder") dismissDirector.End(EventKind.Reminder);
            life?.OnPoked();
            // A tap does one thing (0.11, the owner's report): the hop with her joy face; no "poked" face or mood
            // flash on top (that was three face changes in a second). Refused hop: the joy face alone.
            if (!soul.Hop(1f)) soul.HappyFace();
            // The first scene: a touch that means nothing else opens her.
            if (!seen) visit?.Touched(MenuOpenRule.Allows(settings.MenuOpen, MenuTrigger.DoubleClick) ? TimeSpan.FromMilliseconds(Native.GetDoubleClickTime()) : TimeSpan.Zero);
        };
        // Senses → brain → what she shows. Hidden means gone: she shrinks away, then the overlay is hidden
        // (no dot over a fullscreen app); she comes back where she was.
        void SetHidden(bool hidden)
        {
            asked = hidden;
            if (hidden) visit?.Close();
            _state.Hidden = hidden;
            acts?.FullscreenAway(hidden && director?.Where == FullscreenWhere.Hers);
            acts?.Refresh();
            if (hidden) { menu.Close(); stopShow?.Invoke(false); clearSpeech(); }   // her bubble's click window must not stay over a fullscreen app
            speechRef?.InputChanged();   // review I4: and a line said while she is hidden gets none (Clickable)
            input.SetVisible(!hidden);
            if (hidden) motion.Play(MotionKind.FullscreenHide);
            else
            {
                stage.SetHidden(false);
                motion.Play(MotionKind.Wake);
            }
        }
        motion.HiddenAway += () => { if (_state.Hidden) stage.SetHidden(true); };
        // Fullscreen hides her only on her own monitor (0.10.1); indexes in her monitor list, never titles, in the log.
        director = new Director(ui, key => Express(key, false), SetHidden,
            handle => monitors.FindIndex(m => m.Handle == handle) is var i && i >= 0 ? i : FullscreenScope.UnknownMonitor,
            () => monitorIndex);
        dismissDirector = director;
        var timerTool = new TimerTool(ui, sahar, director);
        var dndTool = new DndTool(ui, director);
        // 0.16: her surfaces (pickers, input cards, ask bubbles, the chat) in the warm surface host, not white Win32 popups.
        using var surfaces = new Sahar.Engine.Surfaces.SurfaceClient(ui, _options.TestMode)
        {
            Capturable = () => _options.Capturable || settings.AllowCapture, Dark = () => menu.Dark(), Still = () => soul.Reduced,   // 0.15 «اسمح بتصويرها»
        };
        var panel = new Sahar.Engine.Surfaces.Panel(surfaces, () => motion.Body);
        surfaces.Start(TimeSpan.FromSeconds(_options.TestMode ? 1 : 3));
        // The door: while he is inside her, the page draws her and her own window rests (nothing of hers speaks over it).
        visit = new Sahar.Engine.Surfaces.Door(ui, surfaces, () => motion.Body, inside => Safe(() =>
        {
            _state.Hidden = inside || asked;
            if (inside) { menu.Close(); clearSpeech(); }
            speechRef?.InputChanged();
            input.SetVisible(!_state.Hidden);
            stage.SetHidden(_state.Hidden);
        })) { Enabled = !_options.TestMode };
        director.NeedsYou += () => Safe(() => visit.Leave());
        var notes = new NoteTool(panel, new NotesStore(NotesStore.DefaultPath), Express);
        sahar.Rescaled += () => Safe(timerTool.Redraw);
        host.DeviceLost += () => Safe(() => { timerTool.Redraw(); menu.DeviceLost(); });
        using var tray = new Tray { Activity = settings.Activity };
        void SetActivity(ActivityLevel level)
        {
            Log.Write($"activity: {level}");
            Save(s => s with { Activity = level });
            tray.Activity = level;
            if (life != null) life.Level = level;
        }
        tray.ActivityChosen += level => Safe(() => SetActivity(level));
        tray.HideHour += () => director.HideFor(TimeSpan.FromHours(1));
        tray.ShowNow += () => director.HideFor(TimeSpan.Zero);
        // Quit from the tray: she waves goodbye and turns into stars first (motion 19), then the app ends.
        var quitTimer = ui.CreateHeldTimer();
        quitTimer.IsRepeating = false;
        quitTimer.Interval = TimeSpan.FromSeconds(2.5);
        quitTimer.Tick += (_, _) => Native.PostQuitMessage(0);
        motion.GoodbyeDone += () => { if (quitTimer.IsRunning) Native.PostQuitMessage(0); };
        tray.Quit += () => Safe(() =>
        {
            menu.Close();
            if (_state.Hidden) { Native.PostQuitMessage(0); return; }
            motion.Play(MotionKind.Goodbye);
            quitTimer.Start();
        });
        var power = new Power(director.Post);
        power.Check();
        tray.PowerChanged += () => Safe(() => { power.Check(); host.CheckDevice(); });
        var idle = new Idle(director.Post, () => tray.SinceKeyboard);
        tray.SessionLocked += locked => Safe(() => { if (!_options.TestMode) idle.SetLocked(locked); if (!locked) host.CheckDevice(); });
        // Nothing draws while she rests, so ask the GPU every second whether it is still there.
        var deviceTimer = ui.CreateHeldTimer();
        deviceTimer.Interval = TimeSpan.FromSeconds(1);
        deviceTimer.Tick += (_, _) => Safe(() => host.CheckDevice());
        deviceTimer.Start();
        var idleTimer = ui.CreateHeldTimer();
        idleTimer.Interval = TimeSpan.FromSeconds(1);
        idleTimer.Tick += (_, _) => Safe(idle.Check);
        // Test machines have no human at the keyboard: away/back come only from the pipe there.
        if (!_options.TestMode) idleTimer.Start();
        _ = new Network(ui, director.Post);
        var media = new Media(ui, director.Post);
        // Her daily life. In test mode it waits for the pipe's "life" command, so it never disturbs other tests.
        using var lifeDirector = new LifeDirector(ui, motion, director, media, settings.Activity, LifeStore.DefaultPath, () => tray.SinceKeyboard,
            Face, () => _state.Expression, () => motion.Squish())
        {
            Enabled = !_options.TestMode,
            Away = () => idle.Away,
            AutoMood = () => settings.AutoMood,
            PlaysAlone = () => settings.PlaysAlone,
        };
        life = lifeDirector;
        // 0.22 heart H1: her heart's face when no event shows, its tint on every face; in test mode only after «heart-test on».
        lifeDirector.HeartShown = !_options.TestMode;
        lifeDirector.Tint = (mood, amount) => sahar.SetTint(mood, amount, TimeSpan.FromMilliseconds(600));
        director.HeartFace = () => lifeDirector.HeartFace;
        // What you copy (spec §7.2): kept by the rules, a short "copied" face at most every 30 s.
        var clipboard = new ClipboardSense(tray.Hwnd, new ClipboardHistory(ClipboardHistory.DefaultFolder));
        var clipboardTool = new ClipboardTool(panel, clipboard);
        var lastCopiedFace = DateTimeOffset.MinValue;
        clipboard.Kept += () =>
        {
            if (DateTimeOffset.Now - lastCopiedFace < TimeSpan.FromSeconds(30) || _state.Hidden) return;
            lastCopiedFace = DateTimeOffset.Now;
            Log.Write("clipboard: copied face");
            Express("copied", true);
        };
        tray.ClipboardChanged += () => Safe(clipboard.Changed);
        // Downloads, screenshot keys, a busy CPU (spec §8.1).
        using var downloads = new Downloads(ui, director.Post, _options.DownloadsDir);
        var screenshotKeys = new ScreenshotKeys();
        int printScreenSeen = 0;   // test diagnostics: a count, never which keys
        tray.SessionLocked += _ => screenshotKeys.Reset();   // key-ups on the lock screen never reach us
        tray.KeyChanged += (vk, down) => Safe(() =>
        {
            if (vk == 0x2C) printScreenSeen++;
            if (!screenshotKeys.Update(vk, down)) return;
            Log.Write("screenshot: keys pressed");
            director.Post(EventKind.Screenshot);
        });
        var cpu = new CpuSense(ui, director.Post);
        var cameraMic = new CameraMic(ui);
        cameraMic.Changed += on => Safe(() => director.SetCameraMic(on));
        lifeDirector.DndOn = () => dndTool.On;
        lifeDirector.CameraMicOn = () => cameraMic.InUse;
        // The app in front, and her gentle comments about it (spec §8.1, §8.2).
        using var speech = new SpeechBubble(ui, sahar, () => motion.Body, _options.Capturable) { Dark = () => menu.Dark(), Need = stage.Need };
        speechRef = speech;
        clearSpeech = () => speech.Clear();
        host.DeviceLost += () => Safe(speech.Redraw);
        var apps = new AppWatch(ui,
            allowed: () => settings.AwarenessEnabled && CommentRules.Allowed(lifeDirector.Typing, director.Quiet, menu.IsOpen, _state.Hidden) && !showRunning(),
            away: () => idle.Away,
            say: line => speech.Say(Address.ToYou(line), comment: true), ownComments: !_options.TestMode);   // her words agree with you
        // Ignored or clicked away, she comments less (spec §8.2); a new day brings her back to 45 minutes.
        speech.Ended += _ => apps.Limiter.Dismissed(DateTimeOffset.Now);
        speech.Ended += _ => Safe(() => lifeDirector.Feel("dismissed"));   // 0.22 heart: her line was ignored or clicked away
        dismissSpeech = () => { if (!speech.Showing) return false; speech.Dismiss(); return true; };
        // 0.16: no panel (ask, card, tray menu, «الدرج») ever sits under or over her speech bubble. Review I1: cleared, not
        // dismissed — it is not his click (her reply on its way, the comment limiter and the hello stay as they were).
        panel.Opening += _ => Safe(() => speech.Clear(fade: true));
        // Rain coming (opt-in): the tray item asks for your city.
        // Owner ruling 4 (0.13): with no city of its own the weather uses the prayer place.
        var weatherPlace = settings.WeatherEnabled ? Sahar.Core.Activities.WeatherCity.Resolve(settings) : null;
        using var weather = new Weather(ui, _options.WeatherStubDir, weatherPlace?.Lat, weatherPlace?.Lon, () => Sahar.Core.Jobs.WebRule.NetAllowed(settings));
        tray.WeatherCity = weather.On ? settings.WeatherCity : null;
        void AskCity(string why) => Sahar.Engine.Surfaces.Cards.City(panel, ui, why, weather.FindAsync, (place, city) => Safe(() =>
        {
            Save(s => s with { WeatherEnabled = true, WeatherCity = place.Name ?? city.Trim(), WeatherLatitude = place.Latitude, WeatherLongitude = place.Longitude });
            tray.WeatherCity = settings.WeatherCity;
            weather.Use(place);
        }));
        tray.WeatherClicked += () => Safe(() =>
        {
            if (weather.On)
            {
                weather.TurnOff();
                Save(s => s with { WeatherEnabled = false });
                tray.WeatherCity = null;
            }
            else AskCity("بس لأعرف إذا رح تشتي.");
        });
        // 🕌 Prayer times: the city search is the weather's (same stub in tests).
        using var prayer = new PrayerTool(ui, panel, weather.FindAsync, director,
            line => speech.Say(line), () => settings, Save, _options.TestMode);
        lifeDirector.AdhanOn = () => director.Adhan;

        // Shaken while dragged (0.8): dizzy, sick, or angry — angry is more likely if you did it again within 5 minutes.
        // Angry, she sulks for 20 s: the pointer coming near makes her drift away, a click says "هِم!", the third
        // gentle poke (or a face that needs you) makes up.
        var shakes = new List<DateTimeOffset>();
        var sulk = new Sulk();
        var sulkTimer = ui.CreateHeldTimer();   // one timer, kept alive; each sulk knows its own number
        sulkTimer.IsRepeating = false;
        int sulkTimerGen = 0;
        sulkTimer.Tick += (_, _) => Safe(() => { if (sulk.TimerFired(sulkTimerGen)) SulkOver("time"); });
        ShakeReaction? forcedReaction = null;
        var lastDrift = DateTimeOffset.MinValue;
        bool Sulking() => sulk.Active(DateTimeOffset.UtcNow);
        void SulkOver(string why)
        {
            Log.Write($"shake: sulk over ({why})");
            Express("", false);   // her angry face goes
            if (why == "made up") { speech.Say("خلص سامحتك 💜"); Express("poked", true); }
        }
        motion.ShakeReact = strength =>
        {
            var now = DateTimeOffset.UtcNow;
            shakes.RemoveAll(t => now - t > TimeSpan.FromMinutes(5));
            var r = forcedReaction ?? ShakeMood.Pick(strength, shakes.Count, Random.Shared.NextDouble());
            forcedReaction = null;
            if (r != ShakeReaction.None) shakes.Add(now);   // an ignored weak shake is not an "again"
            return r;
        };
        motion.Shaken += (r, strength) => Safe(() =>
        {
            Log.Write($"shake: {r} (strength {strength})");
            if (r != ShakeReaction.Angry) return;
            int gen = sulk.Start(DateTimeOffset.UtcNow);
            sulkTimer.Stop();
            sulkTimer.Interval = Sulk.Length;
            sulkTimerGen = gen;
            sulkTimer.Start();
        });
        sulkPoke = () =>
        {
            switch (sulk.Poke())
            {
                case SulkPoke.NotSulking: return false;
                case SulkPoke.MadeUp: SulkOver("made up"); return true;
                default: speech.Say("هِم! 😤"); motion.Squish(); return true;
            }
        };
        motion.PointerNear += d => Safe(() =>
        {
            if (!Sulking() || d > 70 || DateTimeOffset.UtcNow - lastDrift < TimeSpan.FromSeconds(1.5)) return;
            lastDrift = DateTimeOffset.UtcNow;
            motion.DriftAway();
        });
        // 🎮 Games (0.9): while one runs, life waits and the game moves her.
        using var games = new GamePlayer(ui, host, sahar, motion, line => speech.Say(line), Express);
        games.Hush = () => speech.Clear(fade: true);   // hide-and-seek: a wordless count; the result card replaces her last line (not his click: review I1)
        lifeDirector.Sulking = () => Sulking() || games.Running;
        games.RunningChanged += on => Safe(() => input.SetVisible(!on && !_state.Hidden));   // the game gets every click
        speech.Clickable = () => !games.Running && !_state.Hidden;   // her bubble too; review I4: never a click window over a fullscreen app
        games.RunningChanged += _ => Safe(speech.InputChanged);
        games.RunningChanged += on => Safe(() => { if (on) lifeDirector.Feel("played"); });   // 0.22 heart
        lifeDirector.RandomTypeAlong = !_options.TestMode;
        motion.Sulking = Sulking;
        bool chatHop = false;   // her answer to a chat line is a hop, with the card open (spec §5)
        soul.Busy = () => _state.Hidden || Sulking() || games.Running || (menu.IsOpen && !chatHop);   // nothing else hops her while the menu is open
        director.NeedsYou += () => Safe(() => { if (sulk.End()) SulkOver("a face needs you"); });

        // The first start: she says hello and asks your name and whether you are a man or a woman, so her words
        // agree with you. Skipped answers are fine; closing the name bubble asks again next start.
        Action helloFace = () => { };   // 0.25 (sheet E4 #99): her first hello's face, once ever (set with her life faces)
        void StartHello()
        {
            Log.Write("hello: asking who you are");
            helloFace();
            speech.Say($"أهلين! أنا {Sahar.Core.HerName.Shown} 🌙");
            Sahar.Engine.Surfaces.Cards.Hello(panel, (name, you) => ui.TryEnqueue(() => Safe(() => FinishHello(name, you))));
        }

        void FinishHello(string? name, Gender you)
        {
            Save(s => s with { UserName = name, UserGender = you, HelloDone = true });
            Address.You = you;
            Address.Name = name;
            Log.Write($"hello: done ({you})");   // never the name (spec §14)
            speech.Say(name is null ? "تشرفنا 💜" : $"تشرفنا يا {name} 💜");
        }

        tray.WhoAmI += () => Safe(StartHello);
        tray.SettingsAvailable = () => SettingsLauncher.Available;
        tray.SettingsClicked += () => Safe(() => SettingsLauncher.Open(_options.TestMode));
        SettingsLauncher.StartFailed = () => ui.TryEnqueue(() => Safe(() =>
            speech.Say(Address.ToYou("ما قدرت افتح الإعدادات. ناقصها قطعة من ويندوز اسمها WebView2، نزّلها من موقع مايكروسوفت وجرّب كمان مرة."))));
        if (!_options.TestMode && !settings.HelloDone)
        {
            var helloTimer = ui.CreateHeldTimer();
            helloTimer.IsRepeating = false;
            helloTimer.Interval = TimeSpan.FromSeconds(4);
            helloTimer.Tick += (_, _) => Safe(StartHello);
            helloTimer.Start();
        }
        var music = new MusicTool(ui, media, line => speech.Say(line));
        using var quran = new QuranTool(ui, panel, media, line => speech.Say(line),
            () => settings, Save, _options.QuranBase);
        quran.PlayingChanged += on => Safe(() => director.SetQuran(on));
        menu.State = () => new Sahar.Core.Menu.MenuState(timerTool.Running, dndTool.On, quran.Playing);
        menu.Facts = () => new Sahar.Core.Menu.MenuFacts(timerTool.Remaining, director.CurrentKey == "claude-permission", prayer.Next(),
            quran.Playing, dndTool.Remaining, dndTool.UntilOff);
        menu.Mood = () => player.Current.Mood;
        menu.Reload(settings, _ => true);
        overlay.SettingChanged += () => Safe(menu.Refresh);   // light or dark apps changed (WM_SETTINGCHANGE ImmersiveColorSet)
        // The shortcut (default Ctrl+Alt+S): opens the card with the focus in the chat row, or closes it.
        var hotkey = new Hotkey(tray.Hwnd);
        var shortcut = Shortcuts.Check(settings.MenuShortcut);
        if (shortcut.Ok) hotkey.TryRegister(shortcut.Value, out _);
        else Log.Write("hotkey: invalid");   // never the text
        tray.HotkeyPressed += id => Safe(() =>
        {
            if (id != Hotkey.Id) return;
            if (menu.IsOpen) { menu.Close(); return; }
            // As a right-click: not while hidden, dragged or thrown; and a game keeps the screen (review 0.11 #5).
            if (_state.Hidden || games.Running || motion.Current is MotionKind.Drag or MotionKind.Throw) return;
            if (showRunning()) stopShow?.Invoke(false);
            menu.Open("shortcut", caretInChat: true);
        });
        lifeDirector.QuranOn = () => quran.Playing;
        // 0.13 «النشاطات»: the tag she carries, its cards, the knock, and the sources that feed them.
        acts = new ActivityHub(ui, host, _options.Capturable, sahar, () => motion.Body)
        {
            Dark = () => menu.Dark(),
            MenuOpen = () => menu.IsOpen,
            Hidden = () => _state.Hidden,
            Dragged = () => motion.Current is MotionKind.Drag or MotionKind.Throw,
            Hushed = () => dndTool.On,
            InCall = () => cameraMic.InUse,
            Settings = () => settings,
            Fullscreen = () => director.Where,
            FullscreenMonitor = () => director.FullscreenMonitor != 0 ? Monitors.Describe(director.FullscreenMonitor).Bounds : null,
            Say = line => speech.Say(line),
            NeedArea = stage.Need,
        };
        using var activities = acts;
        // 0.16: the Quran on her tag, and the bar it grows into (its tag hides while the bar is open).
        using var quranBar = new QuranBar(ui, host, quran, acts, () => motion.Body) { Need = stage.Need, Dark = () => menu.Dark() };
        acts.MenuOpen = () => menu.IsOpen || quranBar.IsOpen;
        quranBar.OpenChanged += _ => Safe(acts.Refresh);
        host.DeviceLost += () => Safe(quranBar.DeviceLost);
        var claudeSource = new ClaudeSource(acts, director.Post);
        Task.Run(HookMode.Follow);   // linked hooks follow her when she moved (review #6)
        var weatherSource = new WeatherSource(acts, weather, () => settings, director.Post);
        var mediaSource = new MediaSource(ui, acts, () => settings, Save, Path.Combine(Log.Folder, "lyrics"));
        // Her expressions for activities (0.13 §1.5): music sways her and tints her halo with the cover; rain droops her
        // leaf; back from away she hops.
        void Expressions()
        {
            bool music = mediaSource.Playing && settings.ActMusic;
            soul.SetMusicSway(music);
            sahar.SetHaloTint(music && mediaSource.Colour is { } c ? Sahar.Core.Activities.MediaNow.HaloTint(c) : null);
            soul.SetDroop(weatherSource.RainSoon && settings.ActWeather ? 14f : 0f);
        }
        mediaSource.PlayingChanged += () => Safe(Expressions);
        weatherSource.Changed += () => Safe(Expressions);
        acts.Welcomed += () => Safe(() => { if (!soul.Hop(1f)) soul.HappyFace(); });
        var systemSource = new SystemSource(ui, acts, cameraMic);
        var copySource = new CopySource(ui, acts);
        mediaSource.SessionsSeen += (music, video, browser) => Safe(() => media.Feed(music, video, browser));   // 0.17.2: one media manager, no UI-thread poll
        // 0.17.2 (owner: other apps lagged, hiding did not help): each activity toggle starts and stops its sensor, and
        // «خبّيني ساعة» rests them all and unloads her brain (llama-server stops) until she is back.
        Sahar.Engine.Mind.MindEngine? mind = null;
        void ApplySensors()
        {
            var plan = Sahar.Core.Activities.SensorPlan.For(settings, director.AskedHidden);
            copySource.Enabled = plan.Copy;
            mediaSource.Run(listening: plan.Fullscreen, tagOn: plan.Music);
            systemSource.Enabled = plan.System;
            cameraMic.Enabled = plan.CameraMic;
            if (plan.UnloadMind && mind?.SendIfRunning(new Sahar.Core.Mind.Protocol.MindMsg { T = "unload" }) == true) Log.Write("mind: unloaded (hidden by him)");
        }
        director.AskedHiddenChanged += _ => Safe(ApplySensors);
        ApplySensors();
        Perf.Start(ui);
        // Her own timer is a thing you wait for (rank 3): «المؤقت» with the time left; a click opens her menu.
        var timerTag = ui.CreateHeldTimer();
        timerTag.Interval = TimeSpan.FromSeconds(1);
        timerTag.Tick += (_, _) => Safe(() =>
        {
            if (timerTool.Remaining is { } left)
                acts.Set(new Sahar.Core.Activities.Activity("timer", Sahar.Core.Activities.ActivityKind.Timer, "المؤقت",
                    Sahar.Core.Activities.ActivityText.SongTime(left), "hourglass"));
            else acts.Remove("timer");
        });
        timerTag.Start();
        // Audit 2026-12-12: her timer ending while she hides for his fullscreen knocks on it (her face and bubble are hidden).
        director.Posted += k => Safe(() =>
        {
            if (k == EventKind.TimerDone && director.Where == FullscreenWhere.Hers)
                acts.Moment(new Sahar.Core.Activities.Activity("timer-done", Sahar.Core.Activities.ActivityKind.Timer, "خلص المؤقت", Icon: "hourglass"));
        });
        bool sessionLocked = false;
        tray.SessionLocked += locked => sessionLocked = locked;
        using var screenTime = new ScreenTimeSource(ui, acts, Path.Combine(Log.Folder, "usage"), () => settings, () => idle.Away, () => sessionLocked,
            () => media.VideoPlaying);
        using var shelfSource = new ShelfSource(ui, acts, Path.Combine(Log.Folder, "shelf.json"), () => settings, line => speech.Say(line),
            () => { motion.Squish(); }, clipboard);
        {
            // Files dropped on her land on her shelf (WM_DROPFILES on her input window; the rest goes on as before).
            var inputHandler = input.Handler;
            ActNative.DragAcceptFiles(input.Hwnd, 1);
            input.Handler = (h, m, w, l) => m == ActNative.WM_DROPFILES ? Run(() => shelfSource.Drop((nint)w)) : inputHandler?.Invoke(h, m, w, l);
            static nint? Run(Action a) { Safe(a); return 0; }
        }
        power.Changed += (pct, charging, low, plugged) => Safe(() => systemSource.Battery(pct, charging, low, plugged));
        power.Check();
        tray.SessionLocked += locked => Safe(() => { if (!locked) weather.Stale(); });
        tray.SessionLocked += locked => Safe(() => acts.Locked(locked));
        host.DeviceLost += () => Safe(acts.DeviceLost);
        overlay.SettingChanged += () => Safe(acts.Refresh);
        motion.DragStarted += () => Safe(acts.Refresh);
        acts.TagClicked += a => Safe(() => { if (a.Kind == Sahar.Core.Activities.ActivityKind.Timer) menu.Open("tag"); });
        menu.RingOpened += ring => Safe(() => { if (ring == "music") music.SayNowPlaying(); });
        tray.PowerChanged += () => Safe(() => { timerTool.Check(); dndTool.Check(); prayer.Check(); mind?.CheckReminders(); });
        tray.SessionLocked += locked => Safe(() => { if (!locked) { timerTool.Check(); dndTool.Check(); mind?.CheckReminders(); } });
        using var show = new ShowcasePlayer(ui, motion, sahar, key => Express(key, false), () => Express("", false));
        menu.OpenChanged += open =>
        {
            _state.MenuOpen = open;
            if (open) acts.CloseCard();
            acts.Refresh();
            if (open)
            {
                // A double-click is a poke, then the menu: the hop and the joy face are cut (eased) and a passing face
                // (poked) goes, so the buttons pop around her settled, with one face (0.10.1, the owner's report).
                if (revert.IsRunning) Express("", false);   // first: the joy face ends straight into her own face
                soul.Settle();
                show.Stop(flyHome: false);
            }
            lifeDirector.Paused = open || show.Running || visit.IsOpen;
            if (open) motion.Play(MotionKind.Hover);
        };
        show.RunningChanged += running =>
        {
            tray.ShowRunning = running;
            lifeDirector.Paused = running || menu.IsOpen || visit.IsOpen;
        };
        visit.Blocked = () => _state.Hidden || menu.IsOpen || panel.IsOpen || games.Running || show.Running || motion.Current is MotionKind.Drag or MotionKind.Throw;
        visit.OpenChanged += open => Safe(() =>
        {
            lifeDirector.Paused = open || show.Running || menu.IsOpen;
            if (open) motion.Play(MotionKind.Hover);   // she stays where the page will draw her
        });
        tray.ShowToggled += () => Safe(() => { if (show.Running) show.Stop(); else show.Start(); });
        motion.DragStarted += () => Safe(() => show.Stop(flyHome: false));
        stopShow = flyHome => show.Stop(flyHome);
        showRunning = () => show.Running;
        // Now and then, at rest, a small hop or a glance aside (spec §4); never while you are away (0.10a pre-flight ruling).
        using var soulDirector = new SoulDirector(ui, soul, _ => SoulIdle.MayAct(motion.Current,
            busy: menu.IsOpen || show.Running || games.Running || _state.Hidden || Sulking() || idle.Away,
            quiet: director.Quiet, typing: lifeDirector.Typing, reduced: soul.Reduced))
        {
            Enabled = !_options.TestMode,
        };
        var playRng = new Random();
        menu.Pressed += id => Safe(() =>
        {
            switch (id)
            {
                case "activity-calm": SetActivity(ActivityLevel.Calm); break;
                case "activity-medium": SetActivity(ActivityLevel.Medium); break;
                case "activity-lively": SetActivity(ActivityLevel.Lively); break;
                case "hide": director.HideFor(TimeSpan.FromHours(1)); break;
                case "settings": SettingsLauncher.Open(_options.TestMode); break;
                case "timer-5": timerTool.Start(TimeSpan.FromMinutes(5)); break;
                case "timer-15": timerTool.Start(TimeSpan.FromMinutes(15)); break;
                case "timer-25": timerTool.Start(TimeSpan.FromMinutes(25)); break;
                case "timer-45": timerTool.Start(TimeSpan.FromMinutes(45)); break;
                case "timer-cancel": timerTool.Cancel(); break;
                case "note": notes.Open(); break;
                case "clipboard": clipboardTool.Open(); break;
                case "prayer": prayer.Open(); break;
                case "music-prev" or "music-toggle" or "music-next": music.Press(id); break;
                case "quran": quran.Open(); break;
                case "quran-stop": quran.Stop(); break;
                case "timer-custom":
                    Sahar.Engine.Surfaces.Cards.Timer(panel, minutes => Safe(() => timerTool.Start(TimeSpan.FromMinutes(minutes))), () => Express("error", true));
                    break;
                case "dnd-30": dndTool.TurnOn(TimeSpan.FromMinutes(30)); break;
                case "dnd-60": dndTool.TurnOn(TimeSpan.FromHours(1)); break;
                case "dnd-120": dndTool.TurnOn(TimeSpan.FromHours(2)); break;
                case "dnd-on": dndTool.TurnOn(null); break;
                case "dnd-off": dndTool.TurnOff(); break;
                case "game-chase": games.Start(GameKind.Chase); break;
                case "game-hide": games.Start(GameKind.HideSeek); break;
                case "game-ball": games.Start(GameKind.Ball); break;
                case "game-stars": games.Start(GameKind.Stars); break;
                case "play-random":
                    var picks = Showcase.PlayPicks;
                    int pick = playRng.Next(picks.Count + 1);
                    if (pick == picks.Count)
                        motion.PlayFlight(Enum.GetValues<FlightPattern>()[playRng.Next(Enum.GetValues<FlightPattern>().Length)], force: true);
                    else motion.Play(picks[pick]);
                    break;
            }
        });
        // Her chat row (spec §5.1): local commands; engine.log gets the kind only, never the text.
        int greetings = 0;
        var sleepTimer = ui.CreateHeldTimer();
        sleepTimer.IsRepeating = false;
        sleepTimer.Interval = TimeSpan.FromSeconds(1.2);
        sleepTimer.Tick += (_, _) => Safe(() => director.HideFor(TimeSpan.FromHours(1)));
        void ChatHop()
        {
            chatHop = true;
            try { if (!soul.Hop(1f)) soul.HappyFace(); }
            finally { chatHop = false; }
        }
        // 0.14: her brain (built once the pipe exists); declared above with the sensors (0.17.2: unloaded on «خبّيني ساعة»)
        // 0.16: the chat window. A line he sends there runs like the card's chat row; her answer comes back to it.
        var chat = new Sahar.Engine.Surfaces.ChatHub(ui, surfaces, () => motion.Body, () => settings)
        {
            // Answered while the window was closed: a content-free line, never in full screen or quiet.
            AnsweredWhileClosed = () => Safe(() => { if (!director.Quiet && !_state.Hidden) speech.Say(Address.ToYou("ردّيت عليك، بالحكي")); }),
        };
        void ChatLine(string text, bool window, bool link = false, bool voice = false)
        {
            // 0.32.1 E1: «افتحي …», a find, «وقّفي» read from his whole line (find, stop: FindAsk.Parse / FindAsk.Stop, lane B3)
            var c = Sahar.Core.Find.FindGateRules.Route(Sahar.Core.Chat.ChatCommands.Parse(text), text,
                find: Sahar.Core.Find.FindAsk.Parse(text, mind?.AfterFind == true),
                stop: mind?.FindRunning == true && Sahar.Core.Find.FindAsk.Stop(text));
            Log.Write($"chat: {c.Kind}{(window ? " (window)" : voice ? " (voice)" : "")}");
            if (c.Kind == Sahar.Core.Chat.ChatKind.Empty) return;
            if (!link) apps.Limiter.Answered(DateTimeOffset.Now);   // his own line soon after her comment: she was welcome
            // 0.14: the Mind took a line the fast path does not run; 0.23: a voice line is a «voice» turn (her reply is spoken)
            if (window ? mind?.TakeWindowChat(c, text, link) == true : voice ? mind?.TakeVoice(c, text) == true : mind?.TakeChat(c, text) == true) return;
            // 0.21: Claude never saves or opens his notes, nor opens a card of his (prayer) from the link.
            if (link && c.Kind is Sahar.Core.Chat.ChatKind.Note) { chat.Said(Sahar.Core.Link.LinkWords.HisOnly); return; }
            if (link && c.Kind is Sahar.Core.Chat.ChatKind.Prayer && prayer.Next() is null) { chat.Said(Sahar.Core.Link.LinkWords.HisOnly); return; }
            var reply = Sahar.Core.Chat.ChatReply.For(c, new Sahar.Core.Chat.ChatContext(prayer.Next(), greetings, timerTool.Running), Address.You);
            void Away(Action act)
            {
                if (window) chat.Said(reply); else { menu.Close(); speech.Say(reply); }
                if (voice) mind?.SpeakLine(reply);   // 0.23: voice follows voice
                act();
            }
            var asked = window ? chat.Here : null;   // 1ج: some answers come seconds later: they stay in the conversation he asked in
            void Seen(string words)
            {
                if (asked is { } at) chat.In(at, () => chat.Said(words));
                else if (window) chat.Said(words);
                else if (menu.IsOpen) menu.SetReply(words);
                else speech.Say(words);
                if (voice) mind?.SpeakLine(words);
            }
            switch (c.Kind)
            {
                case Sahar.Core.Chat.ChatKind.Open when c.Open is { } open:
                    // 0.32.1 «افتحي X»: no brain, no question; never from Claude's door (OpenNow says so). Her one line comes later.
                    if (mind is null) { Seen(Address.ToYou(Sahar.Core.Open.OpenWords.Failed)); return; }
                    mind.OpenNow(open, link, words => ui.TryEnqueue(() => Safe(() => Seen(words))));
                    return;
                case Sahar.Core.Chat.ChatKind.Find when c.Find is { } find:
                    // 0.32.1 «دوّري»: the answer comes from the Mind; a refusal is said here (FindWords are already his, no ToYou).
                    var code = mind?.FindNow(find, window, voice, link) ?? Sahar.Core.Find.FindCode.NoBrain;
                    if (code != Sahar.Core.Find.FindCode.Ok) Seen(Sahar.Core.Find.FindWords.For(code));
                    return;
                case Sahar.Core.Chat.ChatKind.FindStop:
                    mind?.FindStop("him");
                    Seen(Sahar.Core.Find.FindWords.For(Sahar.Core.Find.FindCode.Stopped));
                    return;
                case Sahar.Core.Chat.ChatKind.Greeting: greetings++; break;
                case Sahar.Core.Chat.ChatKind.Timer:
                    if (!c.OutOfRange && Sahar.Core.Chat.ChatReply.TimerLength(c) is { } length) timerTool.Start(length);
                    break;
                case Sahar.Core.Chat.ChatKind.Note when c.Text is { } note: notes.Save(note); break;
                case Sahar.Core.Chat.ChatKind.Note: menu.Close(); notes.Open(); return;   // «ملاحظة» alone: the note card (Ruling 9)
                case Sahar.Core.Chat.ChatKind.Hush: dndTool.TurnOn(c.HushFor); break;
                case Sahar.Core.Chat.ChatKind.TimerStop: timerTool.Cancel(); break;   // 0.23 bug 22: works from the door too
                case Sahar.Core.Chat.ChatKind.ScreenLook:
                    // 0.24 «شو عالشاشة؟»: his own request only — never Claude's (a picture of his screen never goes to the link).
                    if (link) { chat.Said(Sahar.Core.Mind.Eyes.EyesWords.FromLink); return; }
                    if (mind is null) { ui.TryEnqueue(() => Safe(() => Seen(Address.ToYou(Sahar.Core.Mind.Eyes.EyesWords.NoEyes)))); break; }
                    mind.ScreenLook(c.Online, words => ui.TryEnqueue(() => Safe(() => Seen(words))),
                        !voice ? null : words => ui.TryEnqueue(() => Safe(() =>
                        {
                            chat.Said(words);   // written, never said aloud: her voice is made online
                            mind.SpeakLine(Sahar.Core.Mind.Eyes.EyesWords.Written);
                        })));
                    break;
                case Sahar.Core.Chat.ChatKind.Sleep: Away(() => { sleepTimer.Stop(); sleepTimer.Start(); }); return;
                case Sahar.Core.Chat.ChatKind.Play when !window: menu.Press("play"); break;
                case Sahar.Core.Chat.ChatKind.Game when c.Game is { } game: Away(() => games.Start(game)); return;
                case Sahar.Core.Chat.ChatKind.Move when c.Move is { } move: Away(() => motion.Play(move)); return;
                case Sahar.Core.Chat.ChatKind.Prayer when prayer.Next() is null: menu.Close(); prayer.Open(); return;
            }
            if (window) { chat.Said(reply); return; }
            if (voice) { if (menu.IsOpen) menu.SetReply(reply); else speech.Say(reply); mind?.SpeakLine(reply); ChatHop(); return; }   // 0.23
            menu.SetReply(reply);
            ChatHop();
        }
        menu.ChatSent += text => Safe(() => ChatLine(text, window: false));
        chat.Send = text => Safe(() => ChatLine(text, window: true));
        // 1ج: a question goes into the chat only while it is the window in front of him; else above her.
        chat.InFront = () => _options.TestMode || Native.WindowProcessId(Native.GetForegroundWindow()) == (uint)Sahar.Engine.Diagnostics.Perf.SurfacesPid;
        Sahar.Engine.Surfaces.Cards.InChat = (q, a, yes, no) => chat.Ask(q, a, Sahar.Core.Chat.ChatAsks.Card, yes, no, TimeSpan.FromMinutes(2));   // a yes/no while the chat is open goes into it (unanswered: «لا»)
        // A long bubble's «كمّل بالمحادثة»: the chat opens on that line (her words go into it).
        speech.ContinueChat += text => Safe(() => { chat.Open(); chat.Said(text); });
        menu.ChatContinue += text => Safe(() =>
        {
            chat.Open();
            if (!string.IsNullOrWhiteSpace(text)) { chat.Mine(text.Trim()); ChatLine(text.Trim(), window: true); }
        });
        // A newer version (owner roadmap: installer + auto-update): she asks in her bubble; yes runs the signed setup.
        // Test mode reaches only a fake GitHub given with --update-host, and checks only when the pipe says so.
        string updateKey = UpdateKeys.Production;
        if (_options.TestMode && _options.UpdateKeyFile is { } keyFile)
            try { updateKey = File.ReadAllText(keyFile).Trim(); } catch (Exception e) { Log.Write($"update: test key not read ({e.GetType().Name})"); }
        string? updateHost = _options.TestMode ? _options.UpdateHost : null;
        // Review (e): the update's line leaves the tray's tooltip after an hour (UpdateText.TipFor).
        var tipClear = ui.CreateHeldTimer();
        tipClear.IsRepeating = false;
        tipClear.Interval = Sahar.Core.Update.UpdateText.TipFor;
        tipClear.Tick += (_, _) => Safe(() => tray.Status(null));
        using var updates = new UpdateTool(ui, new Updater(updateHost, updateKey), panel,
            line => speech.Say(line),
            (line, notify) => { tray.Status(line); tipClear.Stop(); tipClear.Start(); if (notify && _state.Hidden) tray.Notify(line); },   // 0.15.0 T6
            () => settings, Save,
            busy: () => _state.Hidden || menu.IsOpen || games.Running || show.Running || director.Quiet || idle.Away || lifeDirector.Typing ||
                panel.IsOpen || Sulking(),
            automatic: !_options.TestMode, reachable: !_options.TestMode || updateHost is not null,
            installed: InstallInfo.Installed(), marker: Path.Combine(Log.Folder, "moved-to-installer.txt"));
        var movedTimer = ui.CreateHeldTimer();
        movedTimer.IsRepeating = false;
        movedTimer.Interval = TimeSpan.FromSeconds(_options.TestMode ? 1 : 6);
        movedTimer.Tick += (_, _) => Safe(updates.SayIfMoved);
        movedTimer.Start();
        tray.CheckUpdate += () => Safe(() => updates.Check(manual: true));
        tray.EndSession += () => Safe(lifeDirector.Save);   // shutdown, logoff, update restart
        tray.EndSession += () => updates.ShuttingDown = true;
        tray.Quit += () => updates.ShuttingDown = true;
        tray.EndSession += () => Safe(() => { if (!_state.Hidden) motion.Play(MotionKind.Goodbye); });
        // The PC just started (or a test says so): she flies in and says hello (motion 18).
        if (Hello.ShouldGreet(DateTimeOffset.Now, SignIn.Time(), _options.TestMode, _options.SimulateBoot))
            ui.TryEnqueue(() => Safe(() => { Log.Write("hello: the PC just started"); motion.Play(MotionKind.StartupEntry); }));
        Foreground.Start();

        void OnDisplayChanged()
        {
            menu.Close();
            monitors = Monitors.All();
            monitorIndex = -1;
            stage.Replan(monitors.Select(m => m.Bounds).ToList());
            MoveTo(sahar.Position);
            motion.DisplayChanged();
            host.CheckDevice();
        }
        overlay.DisplayChanged += () => Safe(OnDisplayChanged);
        // 0.14.1 fix 2: always on top — re-asserted cheaply when the band may have changed (a new taskbar, another
        // display, another app in front) and every 2 s as a net (the taskbar comes on top when he clicks it).
        tray.TaskbarCreated += () => Safe(() => stage.KeepOnTop());
        overlay.DisplayChanged += () => Safe(() => stage.KeepOnTop());
        Foreground.Changed += () => Safe(() => stage.KeepOnTop());
        var onTop = ui.CreateHeldTimer();
        onTop.Interval = TimeSpan.FromSeconds(2);
        onTop.Tick += (_, _) => Safe(() => stage.KeepOnTop());
        onTop.Start();

        // A new size keeps her body centre where it is (as a DPI change does in MoveTo).
        void ApplySize(float dip)
        {
            var b = sahar.BodyRect;
            var centre = new Vector2((b.Left + b.Right) / 2f, (b.Top + b.Bottom) / 2f);
            sahar.SetSize(dip, sahar.DpiScale);
            var units = SaharVisual.BodyUnits;
            MoveTo(centre - new Vector2(units.X + units.Width / 2, units.Y + units.Height / 2) * sahar.Scale);
        }
        // The shortcut: a new one replaces the old only when it can be registered; otherwise the old one stays.
        string TryShortcut(string? text, out string? reason)
        {
            var check = Shortcuts.Check(text);
            if (!check.Ok) { reason = check.Reason; Log.Write("hotkey: invalid"); return "invalid"; }   // never the text
            if (hotkey.Current == check.Value) { reason = null; return "ok"; }
            var old = hotkey.Current;
            if (hotkey.TryRegister(check.Value, out reason)) return "ok";
            if (old is { } o) hotkey.TryRegister(o, out _);
            return "taken";
        }
        void ApplyWeather(SaharSettings next)
        {
            if (next.WeatherEnabled && Sahar.Core.Activities.WeatherCity.Resolve(next) is { } place)
            {
                weather.Use(new GeoResult(place.Label, place.Lat, place.Lon));
                tray.WeatherCity = place.Label;
            }
            else
            {
                weather.TurnOff();
                tray.WeatherCity = null;
            }
        }
        // The settings app saved something (0.12): read the file and apply what changed, then she hops.
        (IReadOnlyList<string> Applied, string Hotkey) ReloadSettings(bool askHello)
        {
            SaharSettings next;
            try { next = SettingsStore.Load(SettingsStore.DefaultPath); }
            catch (Exception e)
            {
                Log.Write($"settings: reload failed ({e.GetType().Name})");
                return ([], "same");
            }
            var old = settings;
            settings = next;
            var (changed, hk) = ApplyChanges(old, next);
            Log.Write($"settings: reloaded ({string.Join(", ", changed)})");   // the groups' names only, never a value
            if (askHello && !next.HelloDone) StartHello();   // «نبلّش من جديد»: she asks your name again (owner ruling 2026-11-13)
            // Her answer: a hop with her joy face — never in the adhan's silence, never over another face (review fix m5).
            if (SettingsAppPolicy.CheerFor(director.Adhan, _state.Expression == lifeDirector.HeartFace ? "idle" : _state.Expression) == Cheer.HopOrFace && !soul.Hop(1f)) soul.HappyFace();   // 0.22: her heart's face is her own
            return (changed, hk);
        }
        Sahar.Engine.Link.LinkServer? linkDoor = null;   // 0.21 «باب Claude» (made below, once everything it reaches exists)
        // What differs between two settings, applied to her: size, activity, address, menu, stars, prayer, weather, shortcut.
        (IReadOnlyList<string> Applied, string Hotkey) ApplyChanges(SaharSettings old, SaharSettings next)
        {
            var changed = SettingsChanges.Between(old, next);
            string hk = "same";
            foreach (var group in changed)
            {
                switch (group)
                {
                    case "size": ApplySize((float)next.Size); break;
                    case "activity":
                        tray.Activity = next.Activity;
                        lifeDirector.Level = next.Activity;
                        break;
                    case "address":
                        Address.You = next.UserGender;
                        Address.Name = next.UserName;
                        break;
                    case "menu": menu.Reload(next, _ => true); acts.Refresh(); break;
                    case "stars": sahar.SetInnerStars(next.InnerStars); break;
                    case "prayer":
                        prayer.Reload();
                        if (next.WeatherEnabled && string.IsNullOrWhiteSpace(next.WeatherCity)) ApplyWeather(next);   // the weather follows the prayer place
                        break;
                    case "weather": ApplyWeather(next); break;
                    case "shortcut": hk = TryShortcut(next.MenuShortcut, out _); mind?.RaiseSettings(next); break;   // its old keys may be her dictation's now
                    case "activities": acts.SettingsChanged(); Expressions(); ApplySensors(); break;
                    case "mind": mind?.RaiseSettings(next); break;
                    case "voice": mind?.RaiseSettings(next); break;   // 0.23 «صوتها»: the wake word, the hotkey, the mic
                    case "eyes": mind?.RaiseSettings(next); break;    // 0.24 «عيوني»: on/off, how often, the blocklist, pause, online model
                    case "hermes": mind?.HermesChanged(); break;      // 0.27 «هيرمز»: the switch, the daily budget — her Mind announces her tools again
                    case "capture": Win.AllowCapture(next.AllowCapture); tray.AllowCapture = next.AllowCapture; surfaces.Capture(); break;
                    case "link": linkDoor?.Apply(Sahar.Core.Link.LinkLevels.Effective(next, DateTimeOffset.Now)); break;
                }
            }
            return (changed, hk);
        }
        applyOthers = (mine, saved) =>
        {
            var (others, _) = ApplyChanges(mine, saved);
            if (others.Count > 0) Log.Write($"settings: applied on save ({string.Join(", ", others)})");
        };
        static string B64(string text) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(text));

        using var pipe = new PipeServer(ui);
        // The settings app's commands (0.12): production, not test-only. Replies carry key=value data in the error slot.
        pipe.Register("settings-reload", r =>
        {
            var (applied, hk) = ReloadSettings(r.Args?.TryGetValue("hello", out var h) == true && h == "ask");
            return new PipeReply(true, $"applied={string.Join(',', applied)} hotkey={hk}", _state.Snapshot());
        });
        pipe.RegisterAsync("city-search", r =>
        {
            var text = r.Args?.TryGetValue("text64", out var t) == true ? System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(t)) : "";
            return weather.FindAsync(text).ContinueWith(task =>
            {
                var (place, error) = task.IsCompletedSuccessfully ? task.Result : (null, "ما في نت هلق، جرّب بعدين");
                Log.Write(place is null ? "settings: city not found" : "settings: city found");   // never the text
                return place is { } p
                    ? new PipeReply(true, FormattableString.Invariant($"ok=true name64={B64(p.Name ?? text.Trim())} lat={p.Latitude:R} lon={p.Longitude:R}"))
                    : new PipeReply(true, $"ok=false reason64={B64(error ?? "ما لقيت هالمدينة")}");
            }, TaskScheduler.Default);
        });
        pipe.Register("shortcut-try", r =>
        {
            var result = TryShortcut(r.Args?.TryGetValue("value", out var v) == true ? v : null, out var reason);
            return new PipeReply(true, result == "ok" ? "ok=true" : $"ok=false reason64={B64(reason ?? Shortcuts.Taken)}");
        });
        // 0.27 Task 21: «انسخ مفتاح الوصلة المحلية» — the relay key goes to the clipboard from here and is cleared after 60 s; the
        // reply is a code, never the key (no log names it either).
        var relayCopy = new Sahar.Core.Jobs.RelayKeyCopy(Sahar.Core.Mind.MindParts.SecretBox(Sahar.Core.Mind.MindPaths.Relay), new SecretClipboard(clipboard),
            (after, run) => new System.Threading.Timer(_ => { try { run(); } catch (Exception e) { Log.Write($"relay copy: clear failed ({e.GetType().Name})"); } }, null, after, Timeout.InfiniteTimeSpan));
        pipe.Register("relay-copy", _ =>
        {
            var code = relayCopy.Copy();
            Log.Write($"relay copy: {code}");
            return new PipeReply(true, $"code={code}");
        });
        pipe.Register("clipboard-clear", _ => clipboardTool.Clear() ? new PipeReply(true, "ok=true") : new PipeReply(false, "in use"));
        // 0.15 T7 «ابعت سجلّي» (the tray, and the settings app's «عن سحر»): the zip on his Desktop; she says where.
        DiagExport.Made? SendLog()
        {
            var made = DiagExport.Make(_options.TestMode);
            speech.Say(Address.ToYou(Sahar.Core.Diagnostics.DiagBundle.Said(made is null ? null : Path.GetFileName(made.Path), made?.OnDesktop ?? true)));
            return made;
        }
        tray.SendLog += () => Safe(() => SendLog());
        pipe.Register("diag-bundle", _ => SendLog() is { } made
            ? new PipeReply(true, $"ok=true name64={B64(Path.GetFileName(made.Path))} desktop={(made.OnDesktop ? "true" : "false")}" + (_options.TestMode ? $" path64={B64(made.Path)}" : ""))
            : new PipeReply(true, "ok=false"));
        // 0.15 T8 «اسمح بتصويرها» from the tray (the settings page saves it and reloads: case "capture" above).
        tray.AllowCapture = settings.AllowCapture;
        tray.CaptureToggled += () => Safe(() =>
        {
            Save(s => s with { AllowCapture = !s.AllowCapture });
            Win.AllowCapture(settings.AllowCapture);
            tray.AllowCapture = settings.AllowCapture;
            surfaces.Capture();   // 0.16: her surfaces in the host follow too
            Log.Write($"capture: {(settings.AllowCapture ? "allowed" : "hidden")} from the tray");
            speech.Say(CaptureRegistry.Said(settings.AllowCapture));
        });
        // Claude Code's hooks (0.13, production): one line per hook from «Sahar.Engine.exe hook»; notify only.
        pipe.Register("claude-hook", r =>
        {
            if (Sahar.Core.Activities.ClaudeHook.FromArgs(r.Args) is not { } signal) return new PipeReply(false, "bad hook");
            if (settings.ActClaude) claudeSource.Apply(signal);
            return new PipeReply(true);
        });
        // «امسح كل شي عني» (review fix m2): erased first, then the answer names what is still in use (a pending marker
        // finishes it at her next start); nothing of hers is saved on the way out.
        pipe.RegisterAsync("erase-all", _ =>
        {
            EraseRequested = true;   // from its start: an exit in the middle (the tray) still finishes it
            lifeDirector.KeepOnExit = false;
            // 1أ: off the UI thread (a big folder takes more than an answer waits), and she quits when it ends, answered or not.
            return Erasing = Task.Run(() =>
            {
                var report = DataEraser.Erase(CleanStart.RoamingFolder, [CleanStart.MarkerName]);
                Log.Write($"erase: {report.Removed} removed, {report.Left.Count} in use");   // counts only
                return new PipeReply(true, $"ok=true left64={B64(string.Join('\n', report.Left))}");
            });
        }, afterReply: () => Native.PostQuitMessage(0));
        // 0.16: the tray menu and «الدرج» are surfaces too (owner rulings 9 and 12).
        var drawer = new Sahar.Engine.Surfaces.Drawer();
        acts.Happened += a => Safe(() => drawer.Happened(a));
        Sahar.Engine.Surfaces.PanelSpec DrawerSpec()
        {
            var own = new List<(string, string, string?)>();
            if (timerTool.Remaining is { } left) own.Add(("مؤقت", "clock", Sahar.Core.Text.Digits.Shown($"{(int)left.TotalMinutes}:{left.Seconds:00}")));
            if (dndTool.On) own.Add((Address.ToYou("ما بزعجك"), "moon", null));
            if (quran.Playing) own.Add((Sahar.Core.Quran.Quran.SurahName(quran.Surah), "book", null));
            return drawer.Spec(acts.Stack.All(DateTimeOffset.Now), own, shelfSource.Items);
        }
        void OpenDrawer() => panel.Show(DrawerSpec(), e => Safe(() =>
        {
            if (e.Kind != "pick" || e.Value is not { } id) return;
            panel.Done();
            if (id.StartsWith("act:", StringComparison.Ordinal)) acts.OpenCard(id[4..]);
            else if (id.StartsWith("shelf:", StringComparison.Ordinal)) acts.OpenCard("shelf");
        }));
        tray.DrawerClicked += () => Safe(OpenDrawer);
        tray.ChatClicked += () => Safe(() => chat.Open());
        void OpenTrayMenu(Vector2 at) => panel.Show(Sahar.Engine.Surfaces.TrayMenu.Spec(tray, settings.Activity, _state.Hidden, settings.Language), e => Safe(() =>
        {
            if (e.Kind == "seg" && e.Value is { } level) { tray.Pick(level); panel.Update(Sahar.Engine.Surfaces.TrayMenu.Spec(tray, settings.Activity, _state.Hidden, settings.Language)); }
            else if (e.Kind == "pick" && e.Value is { } item) { panel.Done(); tray.Pick(item); }
            else if (e.Kind == "failed") ui.TryEnqueue(() => Safe(() => tray.ShowFallbackMenu(at, settings.Language == UiLanguage.English)));
        }), mode: "anchor", anchor: at);
        // Review C2: with no surface host (not there yet, or gone) the plain Windows menu: she can always be closed.
        void TrayMenuAt(Vector2 at)
        {
            if (surfaces.Connected) OpenTrayMenu(at);
            else ui.TryEnqueue(() => Safe(() => tray.ShowFallbackMenu(at, settings.Language == UiLanguage.English)));
        }
        tray.MenuAsked += at => Safe(() => TrayMenuAt(at));
        DateTimeOffset calmSaid = DateTimeOffset.MinValue;
        surfaces.Unavailable += kind => Safe(() =>
        {
            if (kind == "tray") return;   // the fallback menu answers that one
            if (DateTimeOffset.UtcNow - calmSaid < TimeSpan.FromMinutes(1)) return;
            calmSaid = DateTimeOffset.UtcNow;
            speech.Say(Address.ToYou("ما قدرت افتحها هلق. جرّب كمان شوي."));
        });

        // 0.14: her brain. Each stream fills its own MindEngine.*.cs; App.cs only builds it here.
        mind = new Sahar.Engine.Mind.MindEngine
        {
            Ui = ui, Pipe = pipe, TestMode = _options.TestMode, Settings = () => settings, Save = Save, Menu = menu, Speech = speech,
            Panel = panel, Chat = chat, Timer = timerTool, Dnd = dndTool, Notes = notes, Director = director,
            Games = games, Motion = motion, Soul = soul, Prayer = prayer, Music = music, Quran = quran, Media = media, Idle = idle,
            OnBattery = () => power.OnBattery, CameraMic = cameraMic, Activities = acts, Express = Express, SinceKeyboard = () => tray.SinceKeyboard,
            Hands = new Sahar.Engine.Hands.Hands(_options.TestMode, () => stage.Hwnd, clipboard),   // 0.23 «الإيدين»
            ActivityTools = new Sahar.Engine.Mind.ActivityToolsAdapter(weatherSource, claudeSource, shelfSource, acts, () => settings),
            IsDraftAsk = t => Sahar.Core.Mind.Drafts.DraftAsk.Parse(t) is not null,
            DrawerPause = () => Safe(drawer.Pause), DrawerForget = () => Safe(drawer.Forget),
            // 0.17 (ruling R2): a card line asking her to write or explain goes to the chat window, where long words live.
            MoveToChat = text => ui.TryEnqueue(() => Safe(() => { menu.Close(); chat.Open(); chat.Mine(text); ChatLine(text, window: true); })),
        };
        visit.Busy = () => mind.TurnRunning;
        visit.Mood = () => lifeDirector.MoodWord;
        visit.Quiet = () => director.Quiet;
        mind.Feel = ev => Safe(() => lifeDirector.Feel(ev));   // 0.22 heart
        mind.NewerVersion = () => updates.Newer;
        tray.SelfCheck += () => Safe(() => { chat.Open(); mind?.SelfCheckHere(); });   // 27/12 «افحصي حالك»
        // ---- 0.32.1 «دوّري»: her own browser window (lane C) and his Chrome read aloud (lane D) ----
        using var browser = new Sahar.Engine.Browser.BrowserClient(_options.TestMode)
        {
            Near = () => ((int)motion.Body.X, (int)motion.Body.Y), Dark = () => menu.Dark(),
            Lang = () => settings.Language == UiLanguage.English ? "en" : "ar",
        };
        browser.StopPressed += () => ui.TryEnqueue(() => Safe(() => mind?.FindStop("window")));
        mind.FindWindow = new Sahar.Engine.Mind.FindWindows(browser, () => [.. settings.EyesBlockedApps, .. settings.BlockedApps]);
        mind.BrowserQuit = browser.QuitAsync;
        mind.Heart = lifeDirector.Heart;
        // ---- 0.23 Mark I-a: her ear and her voice ----
        mind.VoiceLine = text => ui.TryEnqueue(() => Safe(() => ChatLine(text, window: false, voice: true)));
        mind.VideoPlaying = () => media.VideoPlaying;
        // ---- 0.25 «حياتها»: her life faces (sheets E3/E4): the time, the weather, what plays, the days that are his ----
        DateOnly? firstDay = null;
        try { if (settings.HelloDone && File.Exists(SettingsStore.DefaultPath)) firstDay = DateOnly.FromDateTime(File.GetCreationTime(SettingsStore.DefaultPath)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        using var lifeFaces = new LifeFacePlayer(ui, director, Path.Combine(Path.GetDirectoryName(SettingsStore.DefaultPath)!, "faces.json"), firstDay)
        {
            Enabled = !_options.TestMode,   // a test asks for a face by name (life-face)
            // An occasion: her heart's joy and love, and a polite bow (sheet M4 #97).
            Feel = ev => Safe(() => { lifeDirector.Feel(ev); lifeDirector.TrySheetMove(MotionKind.Bow); }),
        };
        // 0.25 (sheet M4 #94): back after he hid her — a gentle pulse, «أنا هون».
        director.AskedHiddenChanged += asked => Safe(() =>
        {
            if (asked) return;
            ui.Once(TimeSpan.FromSeconds(1), () => Safe(() => lifeDirector.TrySheetMove(MotionKind.Pulse)));
        });
        helloFace = () => Safe(lifeFaces.FirstHello);
        DateTimeOffset? rainSeenAt = null;
        weather.Forecasted += f => { if (Sahar.Core.Life.LifeFaces.Raining(f.CodeNow)) rainSeenAt = f.At; };
        lifeFaces.Read = () =>
        {
            if (_state.Hidden || games.Running || show.Running || menu.IsOpen) return null;
            var now = DateTimeOffset.Now;
            var (seen, seenAt) = mind.Seen;
            bool recent = seenAt is { } sa && now - sa <= TimeSpan.FromMinutes(10);
            var lifeMedia = new Sahar.Core.Life.LifeMedia(
                Video: media.VideoPlaying,
                Game: recent && seen == "game",
                Podcast: mediaSource.PodcastPlaying && settings.ActMusic,
                Reading: recent && seen is "read" or "study",
                SongEnded: false);
            return new Sahar.Core.Life.LifeNow(now, lifeDirector.Active, prayer.Today(),
                settings.WeatherEnabled && settings.ActWeather ? weather.Last : null, rainSeenAt, lifeMedia, lifeDirector.Working,
                Sahar.Core.Life.DayOfYear.Parse(settings.UserBirthday), lifeFaces.Since, mind.ReminderLaterToday(), FirstHello: false);
        };
        mind.SessionLocked = () => sessionLocked;   // 0.24: her eyes never look at a locked session
        mind.QuietHours = () => settings.QuietFrom is { } qf && settings.QuietTo is { } qt
            && TimeOnly.FromDateTime(DateTime.Now) is var nowT && (qf <= qt ? nowT >= qf && nowT < qt : nowT >= qf || nowT < qt);
        var listenRing = new ListenRing(sahar, () => soul.Reduced);
        mind.EarChanged += phase => Safe(() =>
        {
            // «عم اسمع»: her attentive face and a breathing ring while she listens; thinking while she understands.
            if (phase == Sahar.Core.Mind.Voice.EarPhase.Listening) { listenRing.Show(); Express("notification", false); }
            else if (phase == Sahar.Core.Mind.Voice.EarPhase.Understanding) { listenRing.Show(); Express("work-thinking", false); }
            else
            {
                listenRing.Hide();
                if (_state.Expression is "notification" or "work-thinking") Express("", false);
            }
        });
        sahar.Rescaled += () => Safe(() => { if (listenRing.Shown) { listenRing.Hide(); listenRing.Show(); } });
        var voiceKey = new Hotkey(tray.Hwnd, Hotkey.VoiceId);
        var dictateKey = new Hotkey(tray.Hwnd, Hotkey.DictateId);
        void ApplyKey(Hotkey key, string? text, string? taken)
        {
            if (string.IsNullOrWhiteSpace(text)) { key.Unregister(); return; }
            var check = Shortcuts.Check(text);
            if (!check.Ok) { Log.Write("hotkey: invalid"); return; }   // never the text
            if (key.Current == check.Value) return;
            if (!key.TryRegister(check.Value, out _) && taken is not null) speech.Say(Address.ToYou(taken));
        }
        const string VoiceTaken = "اختصار السمع ماسكه برنامج تاني، غيّره من «صوتها» بالإعدادات.", DictateTaken = "اختصار الإملاء ماسكه برنامج تاني، غيّره من «صوتي وسمعي» بالإعدادات.";
        ApplyKey(voiceKey, settings.VoiceHotkey, VoiceTaken);
        // one he never chose is no news to him when another program has it
        void ApplyDictate(SaharSettings s) => ApplyKey(dictateKey, SettingsPatch.DictateKey(s), s.DictateHotkey == new SaharSettings().DictateHotkey ? null : DictateTaken);
        ApplyDictate(settings);
        tray.HotkeyPressed += id => Safe(() => { if (id == Hotkey.VoiceId) mind?.HotkeyPressed(); else if (id == Hotkey.DictateId) mind?.DictatePressed(); });
        mind.SettingsChanged += next => ui.TryEnqueue(() => Safe(() => { ApplyKey(voiceKey, next.VoiceHotkey, VoiceTaken); ApplyDictate(next); }));
        mind.Attach();
        // ---- 0.21 «باب Claude»: her link pipe (only while the door is open; its own table; Core's gate first) ----
        // 0.21 review I8: the gate takes the stricter of the level she holds and the level on disk (a «مسكّر» he chose is
        // closed even when her reload did not arrive; an unreadable file reads as closed).
        Sahar.Core.Link.LinkLevel LinkLevelNow()
        {
            var mine = Sahar.Core.Link.LinkLevels.Effective(settings, DateTimeOffset.Now);
            if (mine == Sahar.Core.Link.LinkLevel.Off) return mine;
            if (SettingsStore.Peek(SettingsStore.DefaultPath) is not { } disk) return Sahar.Core.Link.LinkLevel.Off;   // unreadable: closed
            return Sahar.Core.Link.LinkLevels.Strictest(mine, Sahar.Core.Link.LinkLevels.Effective(disk, DateTimeOffset.Now));
        }
        linkDoor = new Sahar.Engine.Link.LinkServer(ui, LinkLevelNow);
        var door = linkDoor;
        Sahar.Engine.Link.LinkFiles.SweepOld();   // review I7: a Sahar.Link.exe the installer moved aside while it ran
        var linkParts = new Sahar.Engine.Link.LinkHandlers(door, new Sahar.Engine.Link.LinkDeps(
            () => settings, () => _state.Hidden, () => _state.Expression, menu, chat, () => mind, () => stage.Hwnd,
            kind => motion.Play(kind), key => Express(key, true), span => director.HideFor(span), text => chat.ForLink(() => ChatLine(text, window: true, link: true)), _options.TestMode,
            () => _options.Capturable || settings.AllowCapture,
            () => Sahar.Core.Heart.HeartReport.Link(lifeDirector.Heart, DateTimeOffset.Now)));   // 0.22 sahar_heart
        // Review I10: her sign and tooltip follow the pipe; her words only a real visit (no line for a reconnect within
        // 30 s, «طلع» once he has been gone 30 s).
        var presence = new Sahar.Core.Link.LinkPresence();
        var gone = ui.CreateHeldTimer();
        gone.IsRepeating = false;
        gone.Interval = Sahar.Core.Link.LinkPresence.Quiet + TimeSpan.FromSeconds(1);
        gone.Tick += (_, _) => Safe(() => { if (presence.Gone(DateTimeOffset.Now)) speech.Say(Sahar.Core.Link.LinkWords.Disconnected); });
        linkParts.GoneTimer = gone;
        door.ConnectedChanged += on => Safe(() =>
        {
            player.SetLinked(on);   // the drawn sign beside her
            tray.Status(on ? Sahar.Core.Link.LinkWords.Tooltip : null);
            if (on) { gone.Stop(); if (presence.Connected()) speech.Say(Sahar.Core.Link.LinkWords.Connected); }
            else { presence.Left(DateTimeOffset.Now); gone.Stop(); gone.Start(); }
        });
        door.Apply(LinkLevelNow());
        // «يشوف ويجرّب» lasts two hours: then «بس يشوف» by itself, and she says so once.
        var linkTimer = ui.CreateHeldTimer();
        linkTimer.Interval = TimeSpan.FromSeconds(30);
        linkTimer.Tick += (_, _) => Safe(() =>
        {
            door.Apply(LinkLevelNow());   // review I8: a door closed on disk closes here even without her reload
            if (Sahar.Core.Link.LinkLevels.FallBack(settings, DateTimeOffset.Now) is null) return;
            Save(s => Sahar.Core.Link.LinkLevels.FallBack(s, DateTimeOffset.Now) ?? s);
            Log.Write("link: try ended (see)");
            speech.Say(Sahar.Core.Link.LinkWords.TryEnded);
        });
        linkTimer.Start();
        linkParts.FallBackTimer = linkTimer;
        // The settings app's side (production): whether Claude is connected (its page), and the page on screen.
        pipe.Register("link-status", _ => new PipeReply(true, $"connected={(door.Connected ? "true" : "false")} open={(door.IsOpen ? "true" : "false")}"));
        pipe.Register("settings-page", r => { linkParts.SettingsPage = r.Args?.GetValueOrDefault("page"); return new PipeReply(true); });
        if (_options.TestMode)
        {
            // C1 CI step: one of her yes/no questions on the card (as her brain asks), for the link to be refused under it.
            pipe.Register("debug-link-ask", _ =>
            {
                menu.Open("pipe");
                menu.MindAsk("سؤال تجربة؟", yes => Log.Write($"link: test ask answered ({(yes ? "yes" : "no")})"));
                return new PipeReply(true);
            });
            pipe.Register("debug-link-ask-end", _ => { menu.MindAskEnd(); return new PipeReply(true); });
        }
        if (_options.TestMode)
            pipe.Register("debug-link", _ => new PipeReply(true,
                $"open={(door.IsOpen ? "true" : "false")} connected={(door.Connected ? "true" : "false")} sign={(player.Linked ? "true" : "false")} level={Sahar.Core.Link.LinkLevels.Effective(settings, DateTimeOffset.Now).ToString().ToLowerInvariant()} page={linkParts.SettingsPage ?? "-"} inLink={(chat.InLink ? "true" : "false")} asking={(menu.Asking ? "true" : "false")} chatOpen={(chat.IsOpen ? "true" : "false")}"));
        // ---- 0.22 «قلبها»: the settings page reads her heart (numbers and event names only), «روقي», the sensitivities ----
        pipe.Register("mind-heart", _ => new PipeReply(true, "json64=" + Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(
            Sahar.Core.Heart.HeartReport.Json(lifeDirector.Heart)))));
        pipe.Register("mind-heart-calm", _ => { lifeDirector.CalmDown(); return new PipeReply(true, "ok=true"); });
        pipe.Register("mind-heart-sensitivity", r =>
        {
            if (Sahar.Core.Heart.Feelings.ParseFamily(r.Args?.GetValueOrDefault("family")) is not { } family
                || !int.TryParse(r.Args?.GetValueOrDefault("value"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out int v) || v is < 0 or > 2)
                return new PipeReply(false, "bad family or value");
            lifeDirector.Heart.SetSensitivity(family, v);
            Log.Write($"heart: sensitivity {Sahar.Core.Heart.Feelings.FamilyWires[(int)family]}={v}");
            // 1أ: not kept (she could not read her heart at the start): not «ok», so the settings app writes it to the file itself.
            if (!lifeDirector.SaveHeart()) return new PipeReply(false, "not saved");
            return new PipeReply(true, "ok=true");
        });
        if (_options.TestMode)
        {
            // Test mode: her heart's state as key=value, her face/tint on or off, and a heart-only event by name.
            pipe.Register("heart", _ => new PipeReply(true, HeartTestLine(lifeDirector, sahar, _state.Expression, director)));
            pipe.Register("heart-test", r =>
            {
                // 0.26.1: the face holds a feeling 60 s; a stage may shorten it (this pipe exists in test mode only).
                if (int.TryParse(r.Args?.GetValueOrDefault("hold_ms"), NumberStyles.None, CultureInfo.InvariantCulture, out var holdMs) && holdMs is >= 0 and <= 60000)
                    lifeDirector.SetFaceHoldForTest(TimeSpan.FromMilliseconds(holdMs));
                lifeDirector.HeartShown = r.Args?.GetValueOrDefault("on") != "false";
                lifeDirector.ShowHeart();
                return new PipeReply(true, HeartTestLine(lifeDirector, sahar, _state.Expression, director));
            });
            // Her mood set directly (−1…1): the mood gathers over an hour, a test cannot wait for it (the tint follows it).
            pipe.Register("heart-mood", r =>
            {
                static float F(string? s) => float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && float.IsFinite(v) ? Math.Clamp(v, -1f, 1f) : 0f;
                lifeDirector.Heart.State.Valence = F(r.Args?.GetValueOrDefault("valence"));
                lifeDirector.Heart.State.Energy = F(r.Args?.GetValueOrDefault("energy"));
                lifeDirector.ShowHeart();
                return new PipeReply(true, HeartTestLine(lifeDirector, sahar, _state.Expression, director));
            });
            // 0.25: a life face by name (sheets E3/E4) for some seconds (key=…, seconds=…); never written in her diary.
            pipe.Register("life-face", r =>
            {
                var key = r.Args?.GetValueOrDefault("key") ?? "";
                float secs = float.TryParse(r.Args?.GetValueOrDefault("seconds"), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) ? v : 8f;
                if (!lifeFaces.Force(key, secs)) return new PipeReply(false, "unknown life face");
                return new PipeReply(true, State: _state.Snapshot());
            });
            // 0.22: her own work states (Mark I will drive them): state=<thinking|wrote|…|new> shows its face; state=none
            // gives her face back. Test mode only; nothing in her brain or the agent flow calls it.
            pipe.Register("work-state", r =>
            {
                var wire = r.Args?.GetValueOrDefault("state");
                if (wire == "none") { Express("", false); return new PipeReply(true, State: _state.Snapshot()); }
                if (Sahar.Core.Expressions.WorkFaces.Parse(wire) is not { } ws) return new PipeReply(false, "unknown work state");
                revert.Stop();
                Show(Sahar.Core.Expressions.WorkFaces.For(ws));
                return new PipeReply(true, State: _state.Snapshot());
            });
            pipe.Register("heart-post", r =>
            {
                if (r.Args?.GetValueOrDefault("name") is not { Length: > 0 and <= 40 } name || !Sahar.Core.Heart.Appraisal.Default.Knows(name))
                    return new PipeReply(false, "unknown heart event");
                lifeDirector.Feel(name);
                return new PipeReply(true, HeartTestLine(lifeDirector, sahar, _state.Expression, director));
            });
        }
        pipe.Register("state", _ => new PipeReply(true, State: _state.Snapshot()));
        pipe.Register("quit", _ => new PipeReply(true), afterReply: () => Native.PostQuitMessage(0));
        pipe.Register("pose", r =>
        {
            motion.Play(MotionKind.Hover);
            MoveTo(new Vector2(Arg(r, "x"), Arg(r, "y")));
            return new PipeReply(true, State: _state.Snapshot());
        });
        pipe.Register("expression", r =>
        {
            if (r.Args is null || !r.Args.TryGetValue("key", out var key)) return new PipeReply(false, "expression needs 'key'");
            var preset = ExpressionCatalog.All.FirstOrDefault(e => e.Key == key);
            if (preset is null) return new PipeReply(false, "unknown expression");
            revert.Stop();
            player.Play(preset);
            _state.Expression = preset.Key;
            return new PipeReply(true, State: _state.Snapshot());
        });
        pipe.OnEvent(r =>
        {
            EventKind kind;
            try { kind = EventNames.Parse(r.Name); }
            catch (FormatException) { return new PipeReply(false, "unknown event"); }
            // Away and back are the presence sense's (a test machine has no human): it posts them itself.
            if (kind is EventKind.UserAway or EventKind.UserBack) idle.SetAway(kind == EventKind.UserAway);
            else director.Post(kind);
            return new PipeReply(true, State: _state.Snapshot());
        });
        pipe.Register("motion", r =>
        {
            if (r.Args is null || !r.Args.TryGetValue("kind", out var name)) return new PipeReply(false, "motion needs 'kind'");
            if (!Enum.TryParse<MotionKind>(name, ignoreCase: false, out var kind) || !Enum.IsDefined(kind))
                return new PipeReply(false, "unknown motion");
            if (kind == MotionKind.Wander && r.Args.TryGetValue("flight", out var f))
            {
                if (!Enum.TryParse<FlightPattern>(f, out var pattern) || !Enum.IsDefined(pattern)) return new PipeReply(false, "unknown flight");
                motion.PlayFlight(pattern, force: true);
                return new PipeReply(true, State: _state.Snapshot());
            }
            Vector2? velocity = r.Args.ContainsKey("vx") ? new Vector2(Arg(r, "vx"), Arg(r, "vy")) : null;
            // 0.25: a sheet move's target (her top-left, tx/ty) and side (−1 left, +1 right), as a trigger would give.
            if (r.Args.ContainsKey("tx") || r.Args.ContainsKey("side"))
                motion.Aim(r.Args.ContainsKey("tx") ? new Vector2(Arg(r, "tx"), Arg(r, "ty")) : null, r.Args.ContainsKey("side") ? Arg(r, "side") : null);
            if (!motion.Play(kind, velocity)) return new PipeReply(false, $"motion '{kind}' is not available yet");
            return new PipeReply(true, State: _state.Snapshot());
        });
        if (_options.TestMode)
        {
            pipe.Register("debug-info", _ => new PipeReply(true,
                $"generation={host.Generation} overlayVisible={(stage.Visible ? "true" : "false")} " +
                FormattableString.Invariant($"faceOffsetX={soul.LookTarget.X * sahar.Scale:0.##} canvasX={sahar.Position.X:0} canvasY={sahar.Position.Y:0} dpi={sahar.DpiScale:0.###}") +
                $" face={sahar.FaceShown.Eyes}/{sahar.FaceShown.Mouth} faceSwaps={sahar.FaceSwaps} faceAnims={sahar.FaceAnimationsMade + FadeLayer.StepAnimationsMade} moon={(sahar.MoonProps.TryGetScalar("moon", out var mv) == Windows.UI.Composition.CompositionGetValueStatus.Succeeded ? mv : -1):0.##} bodyScale={(motion.BodyScaleBusy ? "busy" : "free")}" +
                FormattableString.Invariant($" gcHeapMB={GC.GetTotalMemory(false) / 1048576.0:0.0} workingSetMB={Environment.WorkingSet / 1048576.0:0.0}")));
            // Test mode: a full, compacting collection that hands freed memory back (GCCollectionMode.Aggressive), so a
            // memory step compares what she keeps, not where the next collection happened to land (test-build 43598510152).
            pipe.Register("debug-gc", _ =>
            {
                GC.Collect(2, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                GC.WaitForPendingFinalizers();
                return new PipeReply(true, FormattableString.Invariant($"gcHeapMB={GC.GetTotalMemory(false) / 1048576.0:0.0} workingSetMB={Environment.WorkingSet / 1048576.0:0.0}"));
            });
            pipe.Register("debug-overlay", _ => new PipeReply(true, stage.Describe() + $" visible={(stage.Visible ? "true" : "false")} raised={Win.Raised}"));
            ActivityPipe.Register(pipe, acts, claudeSource, () => monitors, shelfSource);
            // Her activity expressions on demand (0.13 §1.5): the sway, the halo's cover colour, the drooping leaf.
            pipe.Register("activity-expr", r =>
            {
                bool On(string k) => r.Args?.TryGetValue(k, out var v) == true && v == "true";
                soul.SetMusicSway(On("music"));
                sahar.SetHaloTint(r.Args?.TryGetValue("cover", out var c) == true ? Sahar.Core.Activities.MediaNow.HaloTint(Sahar.Core.Art.Rgba.Parse(c)) : null);
                soul.SetDroop(On("rain") ? 14f : 0f);
                return new PipeReply(true, soul.Describe() + $" halo={sahar.HaloTint?.ToString() ?? "mood"}");
            });
            pipe.Register("debug-simulate-device-removed", _ => { host.SimulateRemoved(); return new PipeReply(true); });
            // Her size for pixel checks (0.11 face stage): a bigger body makes an eye tens of pixels, so two faces show.
            pipe.Register("debug-size", r =>
            {
                float dip = Arg(r, "dip");
                if (dip is < 32 or > 400) return new PipeReply(false, "dip 32–400");
                sahar.SetSize(dip, sahar.DpiScale);
                MoveTo(sahar.Position);
                return new PipeReply(true, State: _state.Snapshot());
            });
            pipe.Register("debug-font", _ => new PipeReply(true, Fonts.Describe()));
            pipe.Register("debug-swap-throw", _ => { stage.ThrowOnNextSwap = true; return new PipeReply(true); });
            pipe.Register("debug-display-changed", _ => { OnDisplayChanged(); return new PipeReply(true, State: _state.Snapshot()); });
            pipe.Register("debug-throw-in-tick", _ => { motion.ArmThrow(); return new PipeReply(true); });
            pipe.Register("hide", r => { director.HideFor(TimeSpan.FromMinutes(Arg(r, "minutes"))); return new PipeReply(true, State: _state.Snapshot()); });
            pipe.Register("show", _ => { director.HideFor(TimeSpan.Zero); return new PipeReply(true, State: _state.Snapshot()); });
            // 0.17.2: which sensors run (each toggle, and «خبّيني ساعة» rests them all), and perf.txt written now.
            pipe.Register("debug-sensors", _ =>
            {
                Perf.Write();
                return new PipeReply(true, $"copy={(copySource.Enabled ? "true" : "false")} system={(systemSource.Enabled ? "true" : "false")} cammic={(cameraMic.Enabled ? "true" : "false")} askedHidden={(director.AskedHidden ? "true" : "false")}");
            });
            pipe.Register("debug-media", r =>
            {
                bool On(string key) => r.Args?.TryGetValue(key, out var v) == true && v == "true";
                media.Simulate(On("playing"), On("video"), On("browser"), On("front"));
                return new PipeReply(true, lifeDirector.Describe());
            });
            pipe.Register("debug-log-fill", r =>
            {
                var filler = new string('x', 90);
                for (int i = 0, n = (int)(Arg(r, "kb") * 1024 / 120); i < n; i++) Log.Write($"fill {i} {filler}");
                return new PipeReply(true);
            });
            pipe.Register("menu-open", _ =>
            {
                if (show.Running) show.Stop(flyHome: false);
                if (!_state.Hidden) menu.Open("pipe");
                return new PipeReply(true, menu.Describe(), _state.Snapshot());
            });
            pipe.Register("menu-close", _ => { menu.Close(); return new PipeReply(true, menu.Describe(), _state.Snapshot()); });
            pipe.Register("menu-press", r =>
            {
                if (r.Args is null || !r.Args.TryGetValue("id", out var id)) return new PipeReply(false, "menu-press needs 'id'");
                if (!menu.IsOpen) return new PipeReply(false, "menu is closed");
                menu.Press(id);
                return new PipeReply(true, menu.Describe(), _state.Snapshot());
            });
            pipe.Register("debug-menu", _ => new PipeReply(true, menu.Describe()));
            pipe.Register("menu-chat", r =>
            {
                if (!menu.IsOpen) return new PipeReply(false, "menu is closed");
                var text = r.Args?.TryGetValue("text64", out var t) == true ? System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(t)) : "";
                menu.Send(text);
                return new PipeReply(true, menu.Describe(), _state.Snapshot());
            });
            pipe.Register("debug-timer", _ => new PipeReply(true, timerTool.Describe()));
            pipe.Register("debug-clipboard", _ =>
            {
                var items = clipboard.History.Items;
                var first = items.Count > 0 ? items[0].Text ?? "" : "";
                var all = string.Join('\n', items.Select(i => (i.Text ?? "").ReplaceLineEndings(" ")));
                return new PipeReply(true, $"count={items.Count} first={Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(first))} items64={Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(all))}");
            });
            pipe.Register("clipboard-pick", r => new PipeReply(clipboardTool.Pick((int)Arg(r, "index"))));
            pipe.Register("debug-cameramic", r =>
            {
                cameraMic.Simulate(r.Args?.TryGetValue("on", out var on) == true && on == "true");
                return new PipeReply(true, lifeDirector.Describe());
            });
            pipe.Register("weather-open", _ => { if (!weather.On) AskCity("بس لأعرف إذا رح تشتي."); return new PipeReply(true); });
            pipe.Register("debug-weather", _ => new PipeReply(true, $"on={(weather.On ? "true" : "false")}"));
            pipe.Register("debug-apptime", _ => new PipeReply(true, apps.Describe()));
            pipe.Register("apptime-skip", r => { apps.Skip(TimeSpan.FromMinutes(Arg(r, "minutes"))); return new PipeReply(true, apps.Describe()); });
            pipe.Register("say", r =>
            {
                var text = r.Args?.TryGetValue("text64", out var t) == true ? System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(t)) : "";
                speech.Say(text, comment: true);
                return new PipeReply(true);
            });
            pipe.Register("comment-now", _ => new PipeReply(apps.Consider(), apps.Describe()));
            pipe.Register("debug-speech", _ => new PipeReply(true, speech.Describe()));   // 0.16: the bubble's kind, place and theme, never its words
            pipe.Register("debug-comment", _ => new PipeReply(true,
                $"showing={(speech.Showing ? "true" : "false")} text64={Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(speech.Text ?? ""))} " + apps.Describe()));
            pipe.Register("debug-keys", _ => new PipeReply(true, $"printScreen={printScreenSeen}"));
            pipe.Register("debug-cpu", r => { cpu.Simulate(Arg(r, "percent"), (int)Arg(r, "count")); return new PipeReply(true, State: _state.Snapshot()); });
            // 0.16: the old list / typing-bubble commands now read and drive the panel surface (the same handler a click runs).
            pipe.Register("debug-list", _ => new PipeReply(true, panel.Spec?.Kind is "input" ? "open=false lines=0" : panel.Describe()));
            pipe.Register("list-pick", r => panel.PickLine((int)Arg(r, "index")) ? new PipeReply(true) : new PipeReply(false, "no list"));
            pipe.Register("list-button", _ => panel.PressButton() ? new PipeReply(true) : new PipeReply(false, "no list"));
            pipe.Register("quran-play", r =>
            {
                int surah = (int)Arg(r, "surah");
                if (surah is < 1 or > 114) return new PipeReply(false, "surah 1–114");
                bool seekable = r.Args?.GetValueOrDefault("noseek") != "true";
                Func<IRecitation>? fake = r.Args?.ContainsKey("fake") == true ? () => new FakeRecitation(ui, TimeSpan.FromSeconds(Arg(r, "fake")), seekable,
                    r.Args?.ContainsKey("openms") == true ? TimeSpan.FromMilliseconds(Arg(r, "openms")) : null) : null;
                quran.Play(surah, r.Args?.TryGetValue("reciter", out var who) == true ? who : settings.QuranReciter, fake,
                    resume: r.Args?.GetValueOrDefault("resume") switch { "true" => true, "false" => false, _ => null });
                return new PipeReply(true, quran.Describe());
            });
            pipe.Register("debug-quran", _ => new PipeReply(true, quran.Describe()));
            pipe.Register("quran-bar", r => new PipeReply(true, quranBar.Command(r.Args)));   // 0.16: open / close / press / key / hover / idle
            pipe.Register("shake", r =>
            {
                // A drag shaken with N swings (fed to the same detector as a real drag), then released.
                if (r.Args?.TryGetValue("force", out var f) == true && Enum.TryParse<ShakeReaction>(f, true, out var forced)) forcedReaction = forced;
                int swings = r.Args?.ContainsKey("swings") == true ? (int)Arg(r, "swings") : 6;
                motion.TestShake(swings);
                return new PipeReply(true);
            });
            pipe.Register("debug-shake", _ => new PipeReply(true,
                $"last={motion.LastReaction} sulking={(Sulking() ? "true" : "false")} pokes={sulk.Pokes} motion={motion.Current}"));
            pipe.Register("game-start", r =>
            {
                if (r.Args?.TryGetValue("kind", out var k) != true || !Enum.TryParse<GameKind>(k, true, out var kind)) return new PipeReply(false, "game-start needs kind");
                games.SeekPrefer = r.Args.TryGetValue("spot", out var sp) && Enum.TryParse<SpotKind>(sp, true, out var spot) ? spot : null;   // test: show each hiding spot
                games.SeekPreferWindow = r.Args.TryGetValue("window", out var w) && long.TryParse(w, out var hwnd) ? hwnd : null;   // test: behind this window when she can
                games.Start(kind, r.Args.ContainsKey("seconds") ? Arg(r, "seconds") : null);
                return new PipeReply(true, games.Describe());
            });
            pipe.Register("game-click", r => { games.Click(new Vector2(Arg(r, "x"), Arg(r, "y"))); return new PipeReply(true, games.Describe()); });
            pipe.Register("game-flick", r =>
            {
                games.Flick(new Vector2(Arg(r, "x1"), Arg(r, "y1")), new Vector2(Arg(r, "x2"), Arg(r, "y2")));
                return new PipeReply(true, games.Describe());
            });
            pipe.Register("game-stop", _ => { games.Stop(); return new PipeReply(true, games.Describe()); });
            pipe.Register("debug-game", _ => new PipeReply(true, games.Describe()));
            pipe.Register("hello-new", _ => { StartHello(); return new PipeReply(true); });
            pipe.Register("tray-open", r =>
            {
                var at = new Vector2(Arg(r, "x"), Arg(r, "y"));
                if (!surfaces.Connected)   // review C2: the stage sees the plain menu she falls back to (it opens too)
                {
                    var items = tray.FallbackItems(settings.Language == UiLanguage.English);
                    TrayMenuAt(at);
                    return new PipeReply(true, "native=true ids=" + string.Join(',', items.Select(i => i.Id)) + " items64=" +
                        Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(string.Join('\n', items.Select(i => i.Label)))));
                }
                OpenTrayMenu(at);
                return new PipeReply(true, "native=false " + panel.Describe());
            });
            pipe.Register("surface-link", _ => new PipeReply(true, surfaces.Describe()));
            pipe.Register("drawer-open", r =>
            {
                if (r.Args?.TryGetValue("text64", out var t) == true) drawer.Happened(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(t)), "bell");
                OpenDrawer();
                return new PipeReply(true, panel.Describe());
            });
            pipe.Register("tray-pick", r =>
            {
                if (r.Args?.TryGetValue("item", out var item) != true || item is null || !tray.Pick(item)) return new PipeReply(false, "unknown tray item");
                return new PipeReply(true);
            });
            pipe.Register("debug-music", _ => new PipeReply(true, music.Describe()));
            pipe.Register("update-check", r =>
            {
                if (!updates.Reachable) return new PipeReply(false, "no --update-host: test mode never reaches GitHub");
                updates.Check(manual: r.Args?.TryGetValue("manual", out var m) == true && m == "true");
                return new PipeReply(true, updates.Describe());
            });
            pipe.Register("update-answer", r =>
            {
                string? answer = r.Args?.TryGetValue("answer", out var a) == true ? a : null;
                if (answer is not ("yes" or "later")) return new PipeReply(false, "update-answer needs answer yes or later");
                panel.Done();
                if (answer == "yes") updates.Install(); else updates.Later();
                return new PipeReply(true, updates.Describe());
            });
            pipe.Register("debug-update", _ => new PipeReply(true, updates.Describe()));
            pipe.Register("debug-capture", _ => new PipeReply(true, $"{Win.DescribeCapture()} said64={B64(speech.Text ?? "")}"));
            pipe.Register("debug-tray-icon", _ => new PipeReply(true, $"resource={(tray.IconFromResource ? "true" : "false")} " +
                $"tip64={Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(tray.TipText))}"));
            pipe.Register("debug-prayer", _ => new PipeReply(true, prayer.Describe()));
            pipe.Register("prayer-at", r =>
            {
                if (r.Args is null || !r.Args.TryGetValue("at", out var at) ||
                    !DateTimeOffset.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var when))
                    return new PipeReply(false, "prayer-at needs 'at' (ISO 8601)");
                prayer.SetClock(when);
                return new PipeReply(true, prayer.Describe());
            });
            pipe.Register("list-close", _ => { panel.Close(); return new PipeReply(true); });
            pipe.Register("showcase", r =>
            {
                show.Start(r.Args?.ContainsKey("from") == true ? (int)Arg(r, "from") : 0);
                return new PipeReply(true, show.Describe());
            });
            pipe.Register("showcase-stop", _ => { show.Stop(); return new PipeReply(true, show.Describe()); });
            pipe.Register("debug-showcase", _ => new PipeReply(true, show.Describe()));
            pipe.Register("timer", r => { timerTool.Start(TimeSpan.FromSeconds(Arg(r, "seconds"))); return new PipeReply(true, timerTool.Describe()); });
            pipe.Register("debug-dnd", _ => new PipeReply(true, dndTool.Describe()));
            pipe.Register("debug-bubble", _ => new PipeReply(true, panel.Spec?.Kind is "input" ? panel.Describe() : "open=false"));
            Sahar.Engine.Surfaces.SurfaceTests.Register(pipe, surfaces, panel, chat);
            // The door: a touch as his would be ("touch"), her own way back ("leave"), and where things stand.
            pipe.Register("door-touch", _ => { visit.Enabled = true; poke(); visit.Enabled = false; return new PipeReply(true, visit.Describe()); });
            pipe.Register("door-leave", _ => { visit.Leave(); return new PipeReply(true, visit.Describe()); });
            pipe.Register("door-state", _ => new PipeReply(true, visit.Describe() + $" hers={(stage.Visible ? "true" : "false")}"));
            pipe.Register("debug-life", _ => new PipeReply(true, lifeDirector.Describe()));
            pipe.Register("life", r =>
            {
                lifeDirector.Enabled = true;
                if (r.Args?.TryGetValue("gap", out _) == true) lifeDirector.GapOverride = TimeSpan.FromSeconds(Arg(r, "gap"));
                if (r.Args?.TryGetValue("now", out var a) == true)
                    lifeDirector.ActNow(Enum.TryParse<LifeAction>(a, out var act) && Enum.IsDefined(act) ? act : null);
                return new PipeReply(true, lifeDirector.Describe());
            });
            pipe.Register("typealong-next", _ => { lifeDirector.Enabled = true; lifeDirector.ForceTypeAlong(); return new PipeReply(true); });
            pipe.Register("set-activity", r =>
            {
                if (r.Args is null || !r.Args.TryGetValue("level", out var name) || !Enum.TryParse<ActivityLevel>(name, out var level) || !Enum.IsDefined(level))
                    return new PipeReply(false, "set-activity needs level Calm, Medium or Lively");
                SetActivity(level);
                return new PipeReply(true, lifeDirector.Describe());
            });
            pipe.Register("debug-foreground", _ => new PipeReply(false, FullscreenWatcher.Describe()));
            pipe.Register("debug-presence", _ => new PipeReply(true, idle.Describe()));
            // The soul (0.10a): a hop on demand, its state, and a frozen pose for pixel checks.
            pipe.Register("soul-hop", r =>
            {
                float power = r.Args?.TryGetValue("power", out var p) == true && float.TryParse(p, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var pv) ? pv : 1f;
                bool hopped = soul.Hop(power);
                return new PipeReply(true, $"hopped={(hopped ? "true" : "false")} " + soul.Describe());
            });
            pipe.Register("debug-soul", _ => new PipeReply(true, soul.Describe()));
            pipe.Register("soul-idle", r =>
            {
                if (r.Args?.TryGetValue("gap", out _) == true) soulDirector.GapOverride = TimeSpan.FromSeconds(Arg(r, "gap"));
                if (r.Args?.TryGetValue("on", out var on) == true) soulDirector.Enabled = on == "true";
                return new PipeReply(true, soulDirector.Describe());
            });
            pipe.Register("debug-reduced-motion", r =>
            {
                SetReduced(r.Args?.TryGetValue("on", out var on) == true && on == "true");
                return new PipeReply(true, soul.Describe());
            });
            pipe.Register("debug-soul-freeze", r =>
            {
                static double? Num(PipeRequest r, string k) => r.Args?.TryGetValue(k, out var v) == true
                    && double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : null;
                soul.Freeze(Num(r, "floatT"), Num(r, "hopT"), (float)(Num(r, "power") ?? 1));
                return new PipeReply(true, soul.Describe());
            });
            pipe.Register("debug-tray", _ => tray.IconRect() is { } r
                ? new PipeReply(true, State: _state.Snapshot() with { X = r.Left, Y = r.Top, Width = r.Right - r.Left, Height = r.Bottom - r.Top })
                : new PipeReply(false, "tray icon unknown to Explorer"));
            pipe.Register("debug-device-lost", _ =>
            {
                host.RecreateDevice();
                return new PipeReply(true);
            });
        }
        pipe.Start();
        Log.Write($"engine running (test mode {_options.TestMode}, capturable {_options.Capturable})");

        int code = Loop(ticker);
        Safe(relayCopy.Expire);   // 0.27 Task 21: closing inside the minute never leaves the link key on the clipboard (compare, then clear)
        hotkey.Unregister();
        voiceKey.Unregister();
        if (!EraseRequested) Safe(chat.Flush);   // 1أ: a chat line the box refused is tried once more
        Log.Write("message loop ended");
        Foreground.Stop();
        Native.DestroyWindow(input.Hwnd);
        Native.DestroyWindow(overlay.Hwnd);
        Native.DestroyWindow(spareOverlay.Hwnd);
        return code;
    }

    /// <summary>Pumps messages and, while something is moving, the motion timer. Sleeps when idle.</summary>
    private static int Loop(Ticker ticker)
    {
        nint timer = ticker.Handle;
        MSG msg;
        while (true)
        {
            uint r = Native.MsgWaitForMultipleObjectsEx(1, &timer, Native.INFINITE, Native.QS_ALLINPUT, Native.MWMO_INPUTAVAILABLE);
            if (r == Native.WAIT_OBJECT_0) Safe(ticker.Fire);   // a failing frame is logged, never ends the engine
            while (Native.PeekMessage(&msg, 0, 0, 0, Native.PM_REMOVE) != 0)
            {
                if (msg.Message == Native.WM_QUIT) return (int)msg.WParam;
                Native.TranslateMessage(&msg);
                Native.DispatchMessage(&msg);
            }
        }
    }

    /// <summary>Her canvas position so her body sits at the bottom-right of the work area.</summary>
    private static Vector2 StartPosition(SaharVisual v, RECT work)
    {
        var body = SaharVisual.BodyUnits;
        float margin = 24 * v.DpiScale;
        return new Vector2(
            work.Right - margin - (body.X + body.Width) * v.Scale,
            work.Bottom - (body.Y + body.Height) * v.Scale);
    }

    /// <summary>Runs a UI-thread callback; an exception is logged instead of taking the engine down.</summary>
    private static void Safe(Action a)
    {
        try { a(); }
        catch (Exception e) { Log.Error("engine", e); }
    }

    /// <summary>A numeric argument of a pipe command (screen pixels).</summary>
    private static float Arg(PipeRequest r, string name)
    {
        if (r.Args is null || !r.Args.TryGetValue(name, out var s) ||
            !float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var v))
            throw new FormatException($"'{r.Name}' needs a numeric '{name}' argument");
        return v;
    }

    /// <summary>0.22 test pipe: the heart's numbers, the face it suggests, the face shown and the tint (no text of his).</summary>
    private static string HeartTestLine(Life.LifeDirector life, Render.SaharVisual sahar, string expression, Host.Director director)
    {
        var v = life.Heart.View();
        var (f, value) = v.Dominant;
        var tint = sahar.Tint;
        return FormattableString.Invariant(
            $"dominant={Sahar.Core.Heart.Feelings.Of(f).Wire} value={value:0.00} heartFace={v.Face ?? "-"} shown={(life.HeartShown ? "true" : "false")} expression={expression} brain={director.BrainKey} ") +
            FormattableString.Invariant($"valence={life.Heart.State.Valence:0.00} energy={life.Heart.State.Energy:0.00} tint={(tint.Mood?.ToString().ToLowerInvariant() ?? "none")}:{tint.Amount:0.00} reasons={string.Join(',', life.Heart.Reasons.Select(r => r.Event))}");
    }
}
