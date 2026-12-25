using System.Globalization;
using System.Text;
using System.Text.Json;
using Sahar.Core.Mind.Eyes;
using Sahar.Core.Mind.Initiative;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Protocol;
using Sahar.Core.Settings;
using Sahar.Engine.Diagnostics;
using Sahar.Engine.Glances;
using Windows.System;

namespace Sahar.Engine.Mind;

// 0.24 Mark I-b «عيوني» on the engine side: when she looks (EyeSchedule), whether she may (EyeRules on the front window's
// facts), asking the Mind to look at that window (the picture is taken and kept there, never here), what she saw over
// time (Sight → her heart, a few kind lines through the initiative gate, by bubble or voice), and «شو عالشاشة؟» on his
// request (local; online only when he asks in that line, after his once-a-day yes). Logs: kinds, reasons, counts only.
internal sealed partial class MindEngine
{
    /// <summary>The session is locked (App sets it from the tray's session events).</summary>
    public Func<bool> SessionLocked { get; set; } = () => false;

    private readonly EyeSchedule _eyeSchedule = new();
    private readonly Sight _sight = new();

    /// <summary>0.25: what her eyes last saw him doing (a kind only) and when — her life faces read game and reading.</summary>
    public (string? Kind, DateTimeOffset? At) Seen => (_sight.Kind, _sight.At);
    private readonly EyesConsent _consent = new();
    private readonly Dictionary<string, int> _refused = [];
    private DispatcherQueueTimer? _eyesTimer, _deepTimer;
    private (nint Hwnd, string App, DateTimeOffset Since) _front;
    private string? _glanceId, _deepId;
    private DateTimeOffset _glanceAt;
    private Action<string>? _deepReply;
    private Action<string>? _deepSeen;   // where what she saw goes when it is not where her other lines go (his voice)
    private bool _eyesReady = true, _onlineEyes;
    private string _eyesStatus = "null", _lastEyeStep = "none";
    private int _glancesSent, _seenBack, _sightLines;

    partial void AttachEyes()
    {
        Received += m => Safe(() => OnEyes(m));
        SettingsChanged += s => Ui.TryEnqueue(() => Safe(() => ApplyEyes(s)));
        Ui.TryEnqueue(() => Safe(() => ApplyEyes(Settings())));
        Sahar.Engine.Senses.Foreground.Changed += () => Safe(FrontChanged);
        FrontChanged();
        Menu.Escaped += () => Safe(CancelLook);
        if (Chat is { } hub) hub.Escaped = () => Safe(CancelLook);
        Director.AskedHiddenChanged += asked => Safe(() => { if (asked) CancelLook(); });   // «خبّيني»: her eyes rest too
        _eyesTimer = Ui.CreateTimer();
        _eyesTimer.Interval = TimeSpan.FromSeconds(10);
        _eyesTimer.Tick += (_, _) => Safe(() => EyesTick(force: false));
        _eyesTimer.Start();
        // The settings page's «عيوني» (production): her eyes' facts, and the pause.
        Pipe.Register("eyes-status", _ =>
        {
            SendIfRunning(new MindMsg { T = "eyes", Op = "status" });   // the page's next poll reads the fresh facts; opening it never starts her brain
            return new PipeReply(true, "json64=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(_eyesStatus)) + " " + EyesEngineFacts());
        });
        Pipe.Register("eyes-pause", r =>
        {
            int minutes = int.TryParse(r.Args?.GetValueOrDefault("minutes"), NumberStyles.Integer, CultureInfo.InvariantCulture, out var mm) ? mm : -1;
            if (minutes is not (0 or 60 or 1440)) return new PipeReply(false, "minutes: 0 | 60 | 1440");
            var until = minutes == 0 ? (DateTimeOffset?)null : minutes == 1440 ? NextMorning(DateTimeOffset.Now) : DateTimeOffset.Now.AddMinutes(minutes);
            Save(x => x with { EyesPausedUntil = until });
            Log.Write($"eyes: {(until is null ? "back" : "paused " + minutes.ToString(CultureInfo.InvariantCulture) + " min")}");
            return new PipeReply(true, EyesEngineFacts());
        });
        if (TestMode)
        {
            // The rules on the real front window (the verdict only), a look now (the schedule skipped, never the rules),
            // the fake brain's next glance, and the counters a stage checks.
            Pipe.Register("eyes-verdict", _ => new PipeReply(true, "reason=" + EyesVerdict(Native.GetForegroundWindow()).Reason));
            Pipe.Register("eyes-look-now", _ => new PipeReply(true, "result=" + EyesTick(force: true)));
            Pipe.Register("eyes-script", r =>
            {
                var glance = r.Args?.GetValueOrDefault("glance");
                return new PipeReply(glance is { Length: > 0 } && Send(new MindMsg { T = "eyes", Op = "script", Data = glance }), "ok=true");
            });
            Pipe.Register("debug-eyes", _ =>
            {
                SendIfRunning(new MindMsg { T = "eyes", Op = "status" });
                return new PipeReply(true, EyesEngineFacts() + " json64=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(_eyesStatus)));
            });
        }
    }

    private static DateTimeOffset NextMorning(DateTimeOffset now) => new DateTimeOffset(now.Date.AddDays(1).AddHours(6), now.Offset);

    private string EyesEngineFacts()
    {
        var s = Settings();
        bool paused = s.EyesPausedUntil is { } u && u > DateTimeOffset.Now;
        return FormattableString.Invariant(
            $"on={(s.EyesOn ? "true" : "false")} paused={(paused ? "true" : "false")} pausedUntil={(paused ? s.EyesPausedUntil!.Value.ToUnixTimeMilliseconds() : 0)} step={_lastEyeStep} sent={_glancesSent} seen={_seenBack} lines={_sightLines} refused={_refused.Values.Sum()} refusedBy={string.Join(',', _refused.Select(kv => kv.Key + ":" + kv.Value))} kind={_sight.Kind ?? "-"} stuck={(_sight.Stuck ? "true" : "false")} pending={(_glanceId ?? _deepId ?? "-")}");
    }

    private void ApplyEyes(SaharSettings s)
    {
        if (s.EyesOn) Send(new MindMsg { T = "eyes", Op = "on" });
        else SendIfRunning(new MindMsg { T = "eyes", Op = "off" });
    }

    /// <summary>One of her windows, or a program of hers (the settings app, her chat).</summary>
    private static bool Hers(nint hwnd, string exe) =>
        Sahar.Engine.Host.Win.Own.Contains(hwnd) || (exe.Length > 0 && exe.StartsWith(AppContext.BaseDirectory, StringComparison.OrdinalIgnoreCase));

    /// <summary>Hers, or the desktop or the taskbar: no window «he is on» (24/12: a click on the taskbar made it one, and she saw nothing).</summary>
    private static bool NotHis(nint hwnd, string exe) => Hers(hwnd, exe) || EyeRules.IsDesktop(Native.ClassName(hwnd));

    /// <summary>The front window changed: the last one of his (not hers) and since when (the program's name only).</summary>
    private void FrontChanged()
    {
        nint fg = Native.GetForegroundWindow();
        if (fg == 0) return;
        var exe = Native.WindowProcessPath(fg);
        if (NotHis(fg, exe)) return;
        var app = exe.Length > 0 ? Sahar.Core.Senses.PrivacyLists.ExeName(exe) : "?";
        _front = app == _front.App && fg == _front.Hwnd ? _front : (fg, app, app == _front.App ? _front.Since : DateTimeOffset.Now);
    }

    private IReadOnlyList<string> Blocked(SaharSettings s) => [.. s.EyesBlockedApps, .. s.BlockedApps];

    private EyeVerdict EyesVerdict(nint hwnd) => EyeFacts.Look(hwnd, SessionLocked(), Blocked(Settings()), EyeLook.Glance).Verdict;

    private static unsafe bool BatterySaver(out bool onBattery)
    {
        SYSTEM_POWER_STATUS s;
        onBattery = false;
        if (Native.GetSystemPowerStatus(&s) == 0) return false;
        onBattery = s.ACLineStatus == 0 && (s.BatteryFlag & 128) == 0;
        return s.SystemStatusFlag == 1;
    }

    /// <summary>Every 10 s: may she look now, and at this window? (<paramref name="force"/>: test mode, the schedule
    /// skipped — her eyes on and the rules still apply.) Returns the step's reason or the rules' verdict.</summary>
    private string EyesTick(bool force)
    {
        if (Director.AskedHidden) return _lastEyeStep = "hidden";
        var s = Settings();
        var now = DateTimeOffset.Now;
        if (_glanceId is not null && now - _glanceAt > TimeSpan.FromMinutes(4)) { Log.Write("eyes: a glance never came back"); _glanceId = null; }
        if (!s.EyesOn) return _lastEyeStep = "off";
        if (!_eyesReady) SendIfRunning(new MindMsg { T = "eyes", Op = "status" });   // 24/12: one «no-eyes» kept her blind until his page asked, though the file or the model had come
        if (Idle.Away) _sight.Break();
        FrontChanged();
        nint fg = Native.GetForegroundWindow();
        bool front = fg != 0 && fg == _front.Hwnd;
        bool saver = BatterySaver(out bool battery);
        var moment = new EyeMoment(now)
        {
            On = true, Ready = _eyesReady && MindReady(), PausedUntil = s.EyesPausedUntil, EveryMinutes = s.EyesEveryMinutes, BatterySaver = saver, OnBattery = battery,
            Fullscreen = Director.Where != Sahar.Core.Brain.FullscreenWhere.None, Video = VideoPlaying(), Away = Idle.Away, Locked = SessionLocked(),
            Busy = _chatTurn is not null || _ask.Where is not null || _deepId is not null || _glanceId is not null || _checking,
            FrontApp = front ? _front.App : null, FrontSince = _front.Since,
        };
        if (!force)
        {
            var step = _eyeSchedule.Decide(moment);
            _lastEyeStep = step.Reason;
            if (!step.Look) return step.Reason;
        }
        else if (!front) return _lastEyeStep = "no-window";
        var app = _front.App;
        if (force) return Glance(fg, app, now, EyesVerdict(fg));
        if (_checking) return _lastEyeStep = "checking";
        // The facts (UI Automation may take a moment on a busy app) are read off her UI thread. 24/12: a browser's page is asked for its
        // address too, as for a look he asked for: a bank page with a plain title was glanced at.
        _checking = true;
        var blocked = Blocked(s);
        bool locked = SessionLocked();
        _ = Task.Run(() => EyeFacts.Look(fg, locked, blocked, EyeLook.Glance).Verdict).ContinueWith(t => Ui.TryEnqueue(() => Safe(() =>
        {
            _checking = false;
            Glance(fg, app, now, t.IsCompletedSuccessfully ? t.Result : new EyeVerdict(false, "unsure"));
        })), TaskScheduler.Default);
        return _lastEyeStep = "checking";
    }

    private bool _checking;

    /// <summary>The rules said <paramref name="v"/> for the front window: refused (counted, by reason), or the Mind is
    /// asked to look at it.</summary>
    private string Glance(nint fg, string app, DateTimeOffset now, EyeVerdict v)
    {
        if (Director.AskedHidden) return _lastEyeStep = "hidden";   // he hid her while the window was checked
        if (!v.Look)
        {
            _eyeSchedule.Refused(now, app);
            _refused[v.Reason] = _refused.GetValueOrDefault(v.Reason) + 1;
            Log.Write($"eyes: not looking ({v.Reason})");
            return _lastEyeStep = "refused:" + v.Reason;
        }
        _glanceId = "g" + (++_turnSeq).ToString(CultureInfo.InvariantCulture);
        _glanceAt = now;
        if (!Send(new MindMsg { T = "eyes", Op = "look", Id = _glanceId, Kind = "glance", Hwnd = fg })) { _glanceId = null; return _lastEyeStep = "no-mind"; }
        _eyeSchedule.Looked(now, app);
        _glancesSent++;
        return _lastEyeStep = "look";
    }

    private void OnEyes(MindMsg m)
    {
        switch (m.T)
        {
            case "eyes-status" when m.Data is { Length: < 8192 } json:
                _eyesStatus = json;
                try
                {
                    using var doc = JsonDocument.Parse(json);
                    var r = doc.RootElement;
                    if (r.TryGetProperty("ready", out var ready)) _eyesReady = ready.ValueKind == JsonValueKind.True;
                    if (r.TryGetProperty("onlineReady", out var on)) _onlineEyes = on.ValueKind == JsonValueKind.True;
                }
                catch (JsonException) { }
                break;
            case "seen" when m.Id is not null && m.Id == _glanceId:
                _glanceId = null;
                Glanced(m);
                break;
            case "seen" when m.Id is not null && m.Id == _deepId && m.Phase == "opening":
                Log.Write("eyes: opening for a look");   // his brain has none: she says it takes a moment, the look goes on
                _deepReply?.Invoke(Address.ToYou(EyesWords.Opening));
                break;
            case "seen" when m.Id is not null && m.Id == _deepId:
                _deepId = null;
                _deepTimer?.Stop();
                WorkFace(null);
                var reply = _deepReply;
                _deepReply = null;
                Log.Write(m.Ok == true ? $"eyes: deep look answered ({m.Brain ?? "local"})" : $"eyes: deep look failed ({m.Error ?? "?"})");
                if (m.Ok == true && m.Text is { Length: > 0 } words) { Feel("task.done"); (_deepSeen ?? reply)?.Invoke(words); }
                else
                {
                    if (m.Error is "no-eyes" or "eyes-coming" or "model") _eyesReady = false;
                    reply?.Invoke(Address.ToYou(EyesWords.Failed(m.Error)));
                }
                break;
        }
    }

    /// <summary>A glance came back: what it adds up to feeds her heart, and maybe one kind line (gated).</summary>
    private void Glanced(MindMsg m)
    {
        if (m.Ok != true)
        {
            if (m.Error is "no-eyes" or "model") _eyesReady = false;
            Log.Write($"eyes: glance not taken ({m.Error ?? "?"})");
            return;
        }
        _eyesReady = true;
        _seenBack++;
        var now = DateTimeOffset.Now;
        var g = new Glance(m.Kind ?? "other", m.Stuck == true, m.Text ?? "");
        var events = _sight.Saw(g, now);
        Log.Write($"eyes: saw {g.Kind}{(g.Stuck ? " stuck" : "")}{(events.Count > 0 ? " → " + string.Join(',', events) : "")}");   // kinds only
        foreach (var ev in events) Feel(ev);
        SightTalk(events, g.Kind, now);
    }

    /// <summary>Her own line about what she saw: the strongest event that has words, a few a day, only when the
    /// initiative gate is open (never hushed, in fullscreen, on a call, in quiet hours…) and no video plays; aloud as her
    /// own lines are (wake word on, nothing says quiet).</summary>
    private void SightTalk(IReadOnlyList<string> events, string kind, DateTimeOffset now)
    {
        bool her = Settings().UserGender == Gender.Female;
        foreach (var ev in new[] { Sight.StuckEvent, Sight.LongWork, Sight.New }.Where(events.Contains))
        {
            if (SightLines.For(ev, kind, _sight.Working(now), her) is not { } line) continue;
            var held = !_sight.MayTalk(now) ? "few" : Settings().MindInitiative == InitiativeLevel.Off ? "initiative-off" : VideoPlaying() ? "video" : null;
            if (held is not null) { Log.Write($"eyes: line held ({held})"); return; }
            var gate = _gate.Check(GateInputs());
            if (!gate.Open) { Log.Write($"eyes: line held ({gate.ClosedBy ?? "closed"})"); return; }
            _sight.Talked(now);
            _sightLines++;
            Log.Write($"eyes: said a line ({ev})");
            Speech.Say(line, comment: true);
            SpeakOwn(line);
            Sahar.Core.Mind.Log.OwnDecisions.Add(_log, "line", line);   // 0.31
            return;
        }
    }

    /// <summary>0.24 her own initiative reads what she saw (coarse words; local turns only — see SituationRules).</summary>
    private string? SightSeen() => _sight.Seen(DateTimeOffset.Now, Settings().UserGender == Gender.Female);

    /// <summary>«شو عالشاشة؟»: a deeper look at the window he is on (or was on before her chat took the front), the rules
    /// first; online only when <paramref name="online"/> (his words in that line), after his once-a-day yes.
    /// <paramref name="reply"/> gets her words (the look's description, or why not).</summary>
    public void ScreenLook(bool online, Action<string> reply, Action<string>? seen = null)
    {
        if (_deepId is null) _deepSeen = seen;   // she is busy with an earlier look: its words still go where he asked it
        LookAt(LookTarget(), online, reply);
    }

    /// <summary>1أ: every rule, for this window, right before the picture is taken: run again after his «إي», since the same
    /// window may show something else by then (a blocked page, a private tab).</summary>
    private void LookAt(nint target, bool online, Action<string> reply)
    {
        if (_deepId is not null) { reply(Address.ToYou(EyesWords.Busy)); return; }
        if (target == 0 || Native.IsWindow(target) == 0) { reply(Address.ToYou(EyesWords.NoWindow)); return; }
        var id = _deepId = "k" + (++_turnSeq).ToString(CultureInfo.InvariantCulture);   // its own: Esc ends this check, and the next one is another
        _deepReply = reply;   // her Mind goes meanwhile: he is told
        bool locked = SessionLocked();
        var blocked = Blocked(Settings());
        // 24/12: off her UI thread (reading a window may take a second), and the name and the words only for her local brain.
        _ = Task.Run(() => EyeFacts.Look(target, locked, blocked, online ? EyeLook.Online : EyeLook.Asked)).ContinueWith(t => Ui.TryEnqueue(() => Safe(() =>
        {
            if (_deepId != id) return;   // Esc meanwhile
            _deepId = null;
            _deepReply = null;
            var (v, data) = t.IsCompletedSuccessfully ? t.Result : (new EyeVerdict(false, "unsure"), "");
            if (v.Look) { Allowed(target, online, data, reply); return; }
            Refuse("deep look", v.Reason);
            reply(Address.ToYou(EyesWords.Refused(v.Reason)));
        })), TaskScheduler.Default);
    }

    private void Refuse(string what, string reason)
    {
        _refused[reason] = _refused.GetValueOrDefault(reason) + 1;
        Log.Write($"eyes: {what} refused ({reason})");
    }

    /// <summary>The rules let her look: now (local), or after his once-a-day yes (online), which asks the rules again.</summary>
    private void Allowed(nint target, bool online, string data, Action<string> reply)
    {
        if (!online) { DeepLook(target, false, data, reply); return; }
        if (!_onlineEyes) { reply(Address.ToYou(EyesWords.NoOnline)); return; }
        if (!_consent.Needed(DateTimeOffset.Now)) { DeepLook(target, true, data, reply); return; }
        Log.Write("eyes: asks before going online");
        if (Menu.IsOpen) Menu.Close();
        Sahar.Engine.Surfaces.Cards.Ask(Panel, "eyes-online", EyesWords.AskOnline(Settings().UserGender == Gender.Female), EyesWords.YesAllDay, EyesWords.No,
            yes => Ui.TryEnqueue(() => Safe(() =>
            {
                Log.Write(yes ? "eyes: online yes (all day)" : "eyes: online no");
                if (!yes) { reply(Address.ToYou(EyesWords.Declined)); return; }
                _consent.AllDay(DateTimeOffset.Now);
                LookAt(target, true, reply);
            })));
    }

    /// <summary>The window he is on (or was on before her chat took the front).</summary>
    private nint LookTarget()
    {
        nint fg = Native.GetForegroundWindow();
        // Bug 6 step 5: the window he was on may have gone (a closed Start menu, minimised): then his top window still shown.
        return EyeTarget.Pick(fg, fg == 0 || NotHis(fg, Native.WindowProcessPath(fg)), _front.Hwnd, EyeFacts.Shown, His());
        // read only when the remembered window is gone
        static IEnumerable<nint> His()
        {
            foreach (var a in Sahar.Engine.Hands.Apps.Running())
                if (!NotHis(a.Hwnd, Native.WindowProcessPath(a.Hwnd))) yield return a.Hwnd;
        }
    }

    /// <summary>2ج screen.look: which window of his to look at, under the same eye rules as «شو عالشاشة؟» (blocked apps,
    /// private windows, a locked screen). His content: the Mind gives it only to her local brain. Logs no window name.</summary>
    internal async Task<Sahar.Core.Mind.Tools.ToolOutcome> ScreenToolAsync()
    {
        nint target = LookTarget();
        if (target == 0 || Native.IsWindow(target) == 0) return Sahar.Core.Mind.Tools.ToolOutcome.Fail("unavailable", EyesWords.NoWindow);
        bool locked = SessionLocked();
        var blocked = Blocked(Settings());
        var (v, data) = await Task.Run(() => EyeFacts.Look(target, locked, blocked, EyeLook.Asked));
        if (!v.Look)
        {
            Ui.TryEnqueue(() => Refuse("tool look", v.Reason));
            return Sahar.Core.Mind.Tools.ToolOutcome.Fail("refused", EyesWords.Refused(v.Reason));
        }
        // The picture is taken by the Mind, like every look (a PNG does not fit a pipe line). 24/12: with it the program's name and the
        // window's words (ScreenFacts): his content, so the Mind gives them to her local brain only, whichever brain asked.
        return new(true, "شفت الشاشة", data);
    }

    /// <summary>2ج page.read: the Chrome page in front of him, read like a screen reader (12 s at most). His content.</summary>
    internal async Task<Sahar.Core.Mind.Tools.ToolOutcome> PageToolAsync()
    {
        try
        {
            var p = await Task.Run(() => Sahar.Engine.Glances.UiaPage.Read(Sahar.Engine.Glances.UiaPage.TopChrome(), TimeSpan.FromSeconds(12), Blocked(Settings())).Page);
            if (p.Code != Sahar.Core.Find.FindCode.Ok || p.Text.Length == 0) return Sahar.Core.Mind.Tools.ToolOutcome.Fail("unavailable", "ما لقيت صفحة مفتوحة بكروم.");
            return new(true, "قريت الصفحة", (p.Title.Length > 0 ? p.Title + "\n" : "") + p.Text);
        }
        catch (Exception e) { Log.Write($"eyes: page read failed {e.GetType().Name}"); return Sahar.Core.Mind.Tools.ToolOutcome.Fail("failed", "ما قدرت اقرا الصفحة هلق."); }
    }

    private void DeepLook(nint target, bool online, string data, Action<string> reply)
    {
        _deepId = "d" + (++_turnSeq).ToString(CultureInfo.InvariantCulture);
        _deepReply = reply;
        if (!Send(new MindMsg { T = "eyes", Op = "look", Id = _deepId, Kind = "deep", Brain = online ? "online" : "local", Hwnd = target, Data = online ? null : data }))   // 24/12: never a name or a word of it online
        {
            _deepId = null;
            _deepReply = null;
            reply(Address.ToYou(EyesWords.Failed(null)));
            return;
        }
        Log.Write($"eyes: deep look ({(online ? "online" : "local")})");
        WorkFace(Sahar.Core.Expressions.WorkState.Reading);
        _deepTimer ??= Ui.CreateTimer();
        _deepTimer.Stop();
        _deepTimer.IsRepeating = false;
        _deepTimer.Interval = TimeSpan.FromMinutes(4);
        _deepTimer.Tick -= DeepTimedOut;
        _deepTimer.Tick += DeepTimedOut;
        _deepTimer.Start();
    }

    private void DeepTimedOut(DispatcherQueueTimer t, object o) => Safe(() =>
    {
        if (_deepId is null) return;
        Log.Write("eyes: deep look timed out");
        DropLook()?.Invoke(Address.ToYou(EyesWords.Failed("timeout")));
    });

    /// <summary>Esc on her card or in the chat while she looks: she stops, and his brain comes back if it had left for her eyes.</summary>
    private void CancelLook()
    {
        if (_deepId is null) return;
        Log.Write("eyes: deep look cancelled");
        DropLook();
    }

    /// <summary>The look ends here and in the Mind; who was waiting for its words.</summary>
    private Action<string>? DropLook()
    {
        SendIfRunning(new MindMsg { T = "eyes", Op = "cancel", Id = _deepId });
        _deepTimer?.Stop();
        _deepId = null;
        WorkFace(null);
        var reply = _deepReply;
        _deepReply = null;
        return reply;
    }
}
