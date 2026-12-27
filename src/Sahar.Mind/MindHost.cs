using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO.Pipes;
using System.Text;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Bench;
using Sahar.Core.Mind.Download;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Models;
using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Settings;
using Sahar.Core.Tasks;

namespace Sahar.Mind;

/// <summary>
/// The Mind's main loop (spec §3.2): one connection on the engine's private pipe, JSON lines both ways. Runs one turn
/// at a time (a chat turn cancels a running initiative/reflect turn, never the other way), downloads, benches and the
/// model list; unloads and exits by <see cref="IdlePolicy"/>; exits with the engine. Logs kinds and timings only.
/// </summary>
internal sealed class MindHost : ITurnIO
{
    private readonly NamedPipeClientStream _pipe;
    private readonly StreamWriter _out;
    private readonly object _write = new();
    private readonly IMindRuntime _runtime;
    private readonly ModelRegistry _registry = new(MindPaths.Models);
    private readonly ConcurrentDictionary<(string, int), TaskCompletionSource<MindMsg>> _replies = new();
    private readonly CancellationTokenSource _quit = new();
    private MindMsg _hello = new() { T = "hello" };
    /// <summary>2أ: her chat, diary, study and digs run through one runner: the turn lane, and review I6's own lane for
    /// «ادخلي أعمق», beside his chat turns (FindGateRules.Beside). Task records live in her personal box (research only).</summary>
    private readonly TaskStore _taskStore = new(MindParts.SecretBox(MindPaths.Personal));
    private readonly TaskRunner _tasks;
    private Sahar.Core.Mind.Turn.TurnTiming? _timing;
    private readonly DownloadSlot _download = new();   // 1ب: free again whatever ended it
    private readonly Primer _primer;                    // 1ب: her instructions, read before his question
    private DateTimeOffset _lastUse = DateTimeOffset.UtcNow;
    private IMindStore? _store;
    private TurnRunner? _runner;
    private readonly Lock _runnerGate = new();
    private TurnRunner Runner { get { lock (_runnerGate) return _runner ??= NewRunner(); } }   // 1ب: a warm-up and a turn may both be first
    /// <summary>1ب: the model that answers now (the small one may stand in while the RAM is full), else his choice.</summary>
    private ModelEntry? Running => _runtime is RuntimeHost { Serving: { } now } ? _registry.Find(now.ModelId) : _registry.Active;
    /// <summary>1ب: his hello with the running model's mark, read at each use: the bench or another model may change it.</summary>
    private MindMsg Hello => _hello.ForModel(Running?.Ability, _runtime is ScriptRuntime);
    private int _busy;   // a bench running: never unloaded under it
    private int _warming;   // the part of _busy that only gets her ready: her eyes may cut it short
    private readonly Sahar.Core.Mind.Eyes.EyeSwap _swap;   // her eyes sit in when his brain has none
    private readonly OnlineHost _online;
    private readonly Sahar.Core.Mind.Tools.ToolEvents _events = new();
    private readonly Tools.McpHost _tools;
    private BigWatch? _big;
    private readonly Voice.VoiceHost _voice;   // 0.23: her voice out (Groq Orpheus, sentence by sentence)
    private readonly Voice.EarHost _ear;       // 0.23: her ear («سحر» locally, his words to Groq)
    private readonly Eyes.EyesHost _eyes;      // 0.24: her eyes (a window the engine checked, seen by her local brain)
    private readonly Hermes.ResearchHost _research;   // 0.27 Jarvis: research handed to Hermes, verified here
    private readonly Learn.StudyHost _study;          // 0.28 «مهاراتي»: her library, what she studies, what he teaches her
    private readonly MemoryMeaning _meaning;          // «شو بتعرفي عن…» / «انسي إنو…» by meaning: her search model, words without it
    private readonly Sahar.Core.Mind.Learn.Teach _teach;
    private readonly Find.FindHost _find;   // 0.32.1 «دوّري»: one find turn (E3)
    private Tier? _tier;                    // the running brain's tier (its context size), from its last «ready»

    public MindHost(NamedPipeClientStream pipe, string? script, bool testMode = false)
    {
        _pipe = pipe;
        _out = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true, NewLine = "\n" };
        _runtime = script is null ? new RuntimeHost(_registry, Settings) { FellBack = () => _runner = null } : new ScriptRuntime(script);
        _primer = new Primer(() => _runtime is RuntimeHost { Loaded: true } ? _runtime.Llm : null, ReadPrefixAsync, kind => MindLog.Write($"runtime: her instructions were not read ({kind})"));
        _tasks = new TaskRunner(_taskStore, () => DateTimeOffset.UtcNow, MindLog.Write);
        _research = new Hermes.ResearchHost(Settings, Send, _runtime, _registry, () => _lastUse = DateTimeOffset.UtcNow, testMode)
        {
            HeTalks = () => TurnBusy || _primer is { Reading: true } || _swap.Asleep,
            ReadOther = () => _primer?.Forget(),
            Tasks = _taskStore,   // 2أ: each job is a task; «وقّف» reaches its follow-ups
            Voice = () => (_hello.Address ?? new MindAddress(Gender.Unknown, null), _hello.Lang == "en"),   // her line above the card
            Outside = OutsideAsync,   // 0.30
            PageSeen = PageSeen,      // 2هـ-1: the pages her research reads are counted
            Store = () => Store,
            SecurityDays = () => Tally.Days(),   // 2هـ-1: the meeting's «الأمن» section
        };
        _online = new OnlineHost(Settings, Send);
        _find = new Find.FindHost(Settings, this, _runtime, _online, () => _tier, () => _research.Busy || Volatile.Read(ref _busy) > 0, testMode);
        _tools = new Tools.McpHost(Settings, Send, () => _online.GroqKey, (q, m, leave) => _research.Start(q, m, onlineOk: leave), leave => _research.QuotaShort(leave),   // 0.27: research.start
            _research.Dept, _research.Exam, _research.Core) { Security = () => Tally, OnlineLeave = () => _research.NeedsLeave };   // 2د: dept.ask, dept.exam; 2هـ-1: descriptions and hidden marks counted
        _voice = new Voice.VoiceHost(() => _online.GroqKey, Send);
        _ear = new Voice.EarHost(Settings, Send, () => _online.GroqKey, _voice, testMode, () => _runtime is RuntimeHost r ? r.CardAsync() : Task.FromResult<string?>(null));
        _eyes = new Eyes.EyesHost(Settings, Send, _runtime, _registry, _online, () => TurnBusy, () => _hello, testMode);
        if (_runtime is RuntimeHost rh) rh.Projector = _eyes.ProjectorFor;
        _eyes.Swap = _swap = new(Holds, id => _runtime is RuntimeHost r ? r.SitAsync(id) : Task.CompletedTask, load => { SwitchIfFree(); return load ? Warm() : Task.CompletedTask; }, _quit.Token);
        _study = new Learn.StudyHost(Send, () => new LazyLlm(_runtime), Life, _eyes.ReadAsync, testMode) { PageSeen = PageSeen };   // 2هـ-1
        _teach = new Sahar.Core.Mind.Learn.Teach(_study.Skills, () => DateTimeOffset.Now, MindLog.Write);
        _meaning = new(_study.Embed.Chat, _study.Embed.Study);   // his line under 4 s (a cold start: words this time); his items filled by the waiting one
        _research.ExamMeaning = () => _study.Embed.Ready ? new MemoryMeaning(_study.Embed.Study) : null;   // the exam waits for the model
    }

    /// <summary>Ready: a look he asks for works (his brain sees, or another sits in); On: her own glances run.</summary>
    private (bool Ready, bool On) EyesNow() => (_eyes.Blind is null, _eyes.On && _eyes.Fits);

    /// <summary>Why her brain may not be moved out for a look now (a code for EyesWords.Failed), or null: a look, his lines, a study, a
    /// search, an exam. Getting her ready is no reason: he types, it loads, then he asks about his screen.</summary>
    private string? Holds(string? asker)
    {
        if (asker != Eyes.EyesHost.Asker && _eyes.Looking) return "busy";
        if (_research.Holds is { } research) return research;
        if (Volatile.Read(ref _benching) == 1 || Volatile.Read(ref _busy) > Volatile.Read(ref _warming)) return "busy-exam";
        return _tasks.Running(TaskRunner.Turn).Concat(_tasks.Running(TaskRunner.Dig)).FirstOrDefault(t => t.Id != asker)?.Role switch
        {
            null => null,
            TaskRole.Study => "busy-learn",
            TaskRole.Life => "busy-diary",
            _ => "busy-turn",
        };
    }

    private string? _windowTurn;   // the last turn from the chat window

    /// <summary>A turn of his looks (the tool): the brain that sees, for this turn; its own work does not count against it.</summary>
    private Task<string?> OpenEyesAsync(CancellationToken ct)
    {
        var id = _tasks.Running(TaskRunner.Turn).FirstOrDefault()?.Id ?? "";
        return _eyes.OpenAsync(id, () =>
        {
            Send(new MindMsg { T = "state", Id = id, Phase = "loading" });
            // Only the chat window shows a note beside an answer (elsewhere a «say» is her last line).
            if (id == _windowTurn) Send(new MindMsg { T = "say", Id = id, Text = Sahar.Core.Mind.Eyes.EyesWords.Opening, Final = false, Kind = "note", Brain = "local" });
        }, ct);
    }

    private static SaharSettings Settings()
    {
        try { return SettingsStore.Load(SettingsStore.DefaultPath); }
        catch (Exception) { return new SaharSettings(); }
    }

    /// <summary>mind-eval.yml only: the real model on a CPU runner needs more than her 20 s chat budget
    /// (<c>SAHAR_MIND_CHAT_BUDGET_S</c>, 20–900 s); unset everywhere else.</summary>
    /// <summary>2ج screen.look: the picture of the window the engine named (<c>{"hwnd":…}</c>), at the deep look's size.</summary>
    private static byte[]? ScreenShot(string? data)
    {
        return Sahar.Core.Mind.Eyes.ScreenFacts.Parse(data) is { } f && Sahar.Mind.Eyes.WindowShot.Take((nint)f.Hwnd, Sahar.Core.Imaging.Thumb.DeepSide, front: false, out _) is { } pic
            ? Sahar.Core.Imaging.Png.FromBgra(pic.Width, pic.Height, pic.Bgra, premultiplied: false) : null;
    }

    /// <summary>Review X2: one runner per session, so she remembers the last lines (a new store starts a new one).
    /// 0.14.1: every reason a reply does not reach him is logged as a kind.</summary>
    private TurnRunner NewRunner() => new(new LazyLlm(_runtime), MindParts.PromptParts(Store), Store)
    {
        History = _online.History,   // 0.17: she remembers the last turns after a restart
        ChatBudget = EvalBudget() ?? ServerArgs.ChatBudget(_registry.Active?.Bytes ?? 0),   // 0.18: 45 s for the big brain
        Dropped = kind => MindLog.Write($"turn: dropped {kind}"),
        Log = MindLog.Write,
        Meaning = _meaning,         // by meaning: her search model, words without it (the online brain's caller comes from here too)
        Timed = t => _timing = t,   // 0.15.0: where the time went, on the turn's own line
        MindTools = _tools,         // 0.19: MCP servers he added, image.make, voice.make
        ToolEvents = _events,       // 0.20: shared with the online brain
        Eyes = EyesNow,             // 0.24: «شو بقدر هلق» says her eyes
        Shot = ScreenShot,          // 2ج: screen.look's picture is taken here, like every look
        Blind = () => _eyes.Blind,
        OpenEyes = OpenEyesAsync,
        Seen = Seen,                // 2هـ-1: what her turns read is scanned and counted
        Tried = (used, acted) => Sahar.Core.Mind.Learn.Tries.Record(_study.Skills, used, acted),   // 0.28: what worked and what did not
    };

    private static TimeSpan? EvalBudget() =>
        int.TryParse(Environment.GetEnvironmentVariable("SAHAR_MIND_CHAT_BUDGET_S"), out var s) && s is >= 20 and <= 900 ? TimeSpan.FromSeconds(s) : null;

    /// <summary>2هـ-1: the department's day counts, in the jobs box (numbers only). Built on first use.</summary>
    private Sahar.Core.Security.SecurityTally Tally => _tally ??= new(new SecretBox(MindPaths.Jobs, KeyWrap.Default), () => DateTimeOffset.Now);
    private Sahar.Core.Security.SecurityTally? _tally;

    /// <summary>2هـ-1: what both brains' runners call for each outside text they scan (never throws out: the runners catch).</summary>
    private void Seen(Sahar.Core.Security.InboundScan scan, string text)
    {
        Tally.Seen(scan);
        if (scan.Maybe && _runtime is not ScriptRuntime) (_judge ??= new(Tally, () => DateTimeOffset.Now)).Offer(text);   // the idle second look (held in memory only)
    }

    private Sahar.Core.Security.SecurityJudge? _judge;

    /// <summary>2هـ-1: a page or an import only counts (no warning there, no judge).</summary>
    private void PageSeen(Sahar.Core.Security.InboundScan scan, string text) => Tally.Seen(scan);   // (a scripted CI run never feeds the judge)

    private IMindStore Store => _store ??= MindParts.Store(MindPaths.Personal, () => DateTimeOffset.Now, () => LearnConsent.From(Settings()), () => Settings().MindEpisodeDays);

    public void Send(MindMsg msg)
    {
        if (msg.T == "say")
        {
            // Review X4: the last check on her words (risk high → the fixed reply; labels and diagnoses rewritten).
            var checkedSay = SayGuard.Check(msg, english: _hello.Lang == "en");
            if (checkedSay.Kind != SayGuard.Kept) MindLog.Write($"say: {checkedSay.Kind}");
            msg = checkedSay.Msg;
        }
        if (msg.T == "ready" && msg.Ready is { } ready) _tier = ready.Tier;
        if (msg is { T: "seen", Kind: "deep", Ok: true, Text: { Length: > 0 } saw }) Runner.Saw(saw);   // 24/12: her quick look is in her memory too
        if (msg.T == "online-back") _research?.Resume();   // 0.27 §13: research waiting for the network starts again
        var line = MindWire.Encode(msg);
        lock (_write)
        {
            try { _out.WriteLine(line); }
            catch (IOException) { _quit.Cancel(); }
            catch (ObjectDisposedException) { _quit.Cancel(); }
        }
    }

    /// <summary>Audit 2026-12-12: the slot and the cancel hook go once the wait ends (one of each stayed per tool call).</summary>
    public async Task<MindMsg> ReplyAsync(string turnId, int call, CancellationToken ct)
    {
        var key = (turnId, call);
        var tcs = _replies.GetOrAdd(key, _ => new TaskCompletionSource<MindMsg>(TaskCreationOptions.RunContinuationsAsynchronously));
        using (ct.Register(() => tcs.TrySetCanceled(ct)))
        {
            try { return await tcs.Task; }
            finally { _replies.TryRemove(key, out _); }
        }
    }

    public async Task<int> RunAsync(int parentPid)
    {
        if (parentPid > 0) _ = WatchParent(parentPid);
        _ = IdleLoop();
        using var reader = new StreamReader(_pipe, Encoding.UTF8);
        MindLog.Write("mind: connected");
        try
        {
            while (!_quit.IsCancellationRequested)
            {
                var line = await reader.ReadLineAsync(_quit.Token);
                if (line is null) break;
                var msg = MindWire.Decode(line);
                if (msg is null) { MindLog.Write("mind: dropped a line"); continue; }
                try { Dispatch(msg); }
                catch (Exception e)
                {
                    // 1ب: one bad message ends itself, never her whole brain. A turn that did not start gets its end.
                    MindLog.Write($"mind: {msg.T} failed ({e.GetType().Name})");
                    if (msg.T == "turn") Send(new MindMsg { T = "error", Id = msg.Id, Error = "bad-output" });
                }
            }
        }
        catch (OperationCanceledException) { }
        catch (IOException) { }
        await _runtime.UnloadAsync();
        await _tools.DisposeAsync();   // 0.19: every MCP server stops with her brain (their jobs die anyway)
        _voice.Stop();
        await _ear.DisposeAsync();      // 0.23: the mic closes, local whisper stops
        _eyes.Dispose();
        _study.Dispose();               // 0.28: what was read and noted is kept; the next start goes on
        _research.Dispose();            // 0.27: a running job stays in the ledger; the next start resumes it (spec §8)
        _big?.Dispose();                // audit 2026-12-12: its watchers and timer close with her brain
        MindLog.Write("mind: exit");
        return 0;
    }

    private void Dispatch(MindMsg m)
    {
        switch (m.T)
        {
            case "hello":
                _hello = m;
                // Audit 2026-12-12: her words for him agree everywhere in the Mind from hello on (a find set it before, alone).
                Sahar.Core.Settings.Address.You = m.Address?.Gender ?? Sahar.Core.Settings.Gender.Unknown;
                Send(Models());
                _tools.SendStatus();   // 0.19: the engine knows her tools before any turn can call one
                _tools.StartChecks(_quit.Token);   // 0.20: the picture and the voice are checked by themselves (no «جرّب» needed)
                if (_big is null && _runtime is RuntimeHost)
                {
                    // 0.18: the file he downloaded with his browser is found, checked and used by itself.
                    _big = new BigWatch(_registry, msg => { _lastUse = DateTimeOffset.UtcNow; Send(msg); }, Models, Switched);
                    _big.Start();
                }
                _ = Task.Run(async () => { try { await _online.HandleAsync(new MindMsg { T = "online", Op = "status" }, _quit.Token); } catch (Exception e) when (e is not OperationCanceledException) { MindLog.Write($"online: status failed ({e.GetType().Name})"); } catch (OperationCanceledException) { } });
                _study.Begin();
                _research.Begin();   // 0.27: the relay to her big brain, and the jobs left from before (spec §8)
                break;
            case "online": Online(m); break;
            case "tools": Tools(m); break;
            case "turn": _tools.Fresh(); StartTurn(m); break;
            case "tool-result" or "answer" when m.Id is { } id && m.Call is { } call:
                _replies.GetOrAdd((id, call), _ => new TaskCompletionSource<MindMsg>(TaskCreationOptions.RunContinuationsAsynchronously)).TrySetResult(m);
                break;
            case "cancel" when CancelTurn(m.Id): break;
            case "warm": _ = Warm(); break;
            case "unload": _swap.Asleep = true; _eyes.StopAll(); _ = Unload(); break;   // under a look too: it ends, and his brain is not loaded again after it
            case "quit": _quit.Cancel(); break;
            case "store-changed": _meaning.Clear(); _store = null; _runner = null; _events.Clear(); _online.Reset(); _online.SendStatus(); _ = _tools.ResetAsync().ContinueWith(_ => { _tools.Recheck(); _tools.SendStatus(); }, TaskScheduler.Default); break;   // 0.17: a forget takes the keys too: the chip hides
            case "download": Download(m); break;
            // 0.23 voice: her ear and her voice (audio never crosses this pipe; a test file's path only in test mode)
            case "ear": _lastUse = DateTimeOffset.UtcNow; _ear.Handle(m); break;
            case "speak": _voice.Say(m.Id ?? "", m.Text ?? ""); break;
            case "speak-end": _voice.End(m.Id ?? ""); break;
            case "speak-stop": _voice.Stop(); break;
            // 0.24 eyes: on/off/status/look (a window handle; the picture stays in this process)
            case "eyes": if (m.Op is "look" or "on") _lastUse = DateTimeOffset.UtcNow; _eyes.Handle(m); break;
            case "bench": _ = Bench(m.Model == "quick"); break;
            case "life": StartLife(m); break;   // 0.26 «دفتري»: her diary and notes, local brain only
            case "job-op":
                // 0.27 Jarvis: start | stop | finish | decide | deeper | shown | list | resume; Task 19: key | status | refresh (the «هيرمز» page —
                // its polling never keeps her brain loaded); final fix wave I2: check («افحص هلق»). A new key or a changed switch tells the
                // engine her tools again (research.start is announced only while a key exists and the switch is on).
                if (m.Op is not ("status" or "refresh" or "key" or "check")) _lastUse = DateTimeOffset.UtcNow;
                _research.Handle(m);
                if (m.Op is "key" or "refresh") _tools.SendStatus();
                break;
            case "core-op": _lastUse = DateTimeOffset.UtcNow; _research.HandleCore(m); break;   // 26/12 «القلب»: his answer on the card
            case "team-op": _lastUse = DateTimeOffset.UtcNow; _research.HandleTeam(m); break;   // 2د: his «غلط», the exam
            case "learn" when m.Op == "poke": _lastUse = DateTimeOffset.UtcNow; _study.Poke(); break;   // 0.28
            case "reach" when m.Text is { Length: > 0 } outText: _research.ReachOut(outText); break;   // 0.30: a line of hers to him out there
            case "watch" when m is { Id: { } page, Text: { } link }: _ = _study.LookAsync(page, link); break;   // 0.30
            case "learn" when m.Op == "pause": _study.Pause(); break;
            case "outside-said" when m.Id is { } asked && _outside.TryGetValue(asked, out var waits): waits.TrySetResult(m.Text ?? ""); break;   // 0.30
            case "model": Model(m); break;
        }
    }

    // ---- 0.30: his line from outside (Telegram, through Hermes and the relay) ----

    private readonly ConcurrentDictionary<string, TaskCompletionSource<string>> _outside = new();
    /// <summary>A cold brain may need its time to load; Hermes waits for a local model this long and more.</summary>
    private static readonly TimeSpan OutsideWait = TimeSpan.FromSeconds(150);

    /// <summary>The engine decides (off, busy, or a turn) and answers with her words. Logged: that it came, and how long it took.</summary>
    private async Task<string> OutsideAsync(Sahar.Core.Mind.Reach.OutsideAsk ask, CancellationToken ct)
    {
        var id = "o" + Guid.NewGuid().ToString("n")[..12];
        var waits = _outside[id] = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        var sw = Stopwatch.StartNew();
        string end = "said";
        try
        {
            Send(new MindMsg { T = "outside", Id = id, Text = ask.Text });
            return await waits.Task.WaitAsync(OutsideWait, ct);
        }
        catch (TimeoutException) { end = "late"; return Sahar.Core.Mind.Reach.OutsideDoor.Late; }
        catch (OperationCanceledException) { end = "left"; throw; }
        finally
        {
            _outside.TryRemove(id, out _);
            if (end != "said")
            {
                if (_tasks.Running(TaskRunner.Turn).Any(t => t.Id == id)) _tasks.Cancel(id);
                Send(new MindMsg { T = "outside", Op = "gone", Id = id });
            }
            MindLog.Write($"outside: {end} {sw.ElapsedMilliseconds}ms");
        }
    }

    private void StartTurn(MindMsg turn)
    {
        var id = turn.Id ?? Guid.NewGuid().ToString("n");
        string source = turn.Source ?? "chat";
        if (source is "chat" or "voice" && turn.Outside != true) _swap.Asleep = false;   // he talks to her: he is back (by voice nothing else says so)
        // 0.21 review I2: a line of «تجربة Claude 🔗» is never a draft (a draft is his style, his samples, his name).
        if (source == "draft" && !Sahar.Core.Link.LinkTurns.MayDraft(turn.Link == true, draftAsk: true)) source = "chat";
        bool dig = turn is { Op: "find", Kind: "deeper" };   // review I6: beside his chat, in its own slot (FindGateRules.Beside)
        // 2أ: a new dig replaces the running dig; in the turn lane (0.32.1: a find comes after the engine cancelled his
        // running turn; it does not wait for that turn to end) the replace rule is TurnLane.Replaces, else "busy".
        // A last-resort net only: the runner keeps its own 20 s budget for the model, and an Ask may wait up to 150 s for
        // his «إي»/«لا» (review X1: a 25 s net cut the confirmation after his yes).
        // 0.18: plus the model's load deadline (a cold big brain may take minutes to load inside the turn).
        var timeout = source == "reflect" || dig ? TimeSpan.FromMinutes(10) : TimeSpan.FromMinutes(3) + EvalBudget().GetValueOrDefault() + ServerArgs.LoadDeadline(_registry.Active?.Bytes ?? 0) + Primer.Longest;   // 1ب: her instructions are read inside it too
        bool outside = turn.Outside == true;
        if (turn.Window == true) _windowTurn = id;
        var started = _tasks.Start(dig ? TaskRunner.Dig : TaskRunner.Turn, dig ? TaskRole.Dig : TaskRole.Chat, TaskBrain.Local, async ct =>
        {
            var sw = Stopwatch.StartNew();
            // A second early: the net's clock started just before this one.
            string CutCode() => Sahar.Core.Find.FindGateRules.CancelCode(turn.Op == "find", _quit.IsCancellationRequested, sw.Elapsed, timeout - TimeSpan.FromSeconds(1));
            void Cut() { if (ct.IsCancellationRequested && CutCode() == "timeout") ct.ThrowIfCancellationRequested(); }   // 1ب: the runner ends quietly when cut
            try
            {
                await _swap.PassAsync(ct);   // her brain is changing places for a look: this line waits, it is never lost
                // 0.32.1: a find is never a plain model turn (FindHost: her window, the pages, one answer, the card).
                if (turn.Op == "find") { await _find.RunAsync(turn with { Id = id }, Hello, ct); return; }
                // 0.27: plain research and a time/prayer question need no model: no «no pictures» line («…كاميرا للصور»), no load.
                bool direct = source is "chat" or "voice" && DirectCalls.Is(turn.Text, Sahar.Core.Mind.Reach.OutsideDoor.Only([.. _hello.Tools ?? [], .. _tools.Announced], outside));
                // 0.30: a picture or a clip is made on the laptop, with him there.
                if (outside && Intents.MediaKind(turn.Text) is not null && MindParts.PromptParts(Store).Distress(turn.Text ?? "") is null)
                {
                    Send(new MindMsg { T = "say", Id = id, Text = Sahar.Core.Mind.Reach.OutsideDoor.NeedsYou, Final = true, Brain = "local" });
                    return;
                }
                // 0.20: a picture or a clip she cannot offer now: she says plainly why (never pretends, never a turn).
                if (!direct && source is "chat" or "voice" && Intents.MediaKind(turn.Text) is { } kind && _tools.Unavailable(kind) is { } why
                    && MindParts.PromptParts(Store).Distress(turn.Text ?? "") is null)   // a distress cue always gets the fixed reply first
                {
                    MindLog.Write($"turn: media unavailable ({kind})");
                    Send(new MindMsg { T = "say", Id = id, Text = why, Final = true, Brain = "local" });
                    return;
                }
                // 0.28: what he teaches her, a link to study, and what her library or her skills have for this line.
                var lib = Sahar.Core.Mind.Learn.LibraryContext.None;
                Sahar.Core.Mind.Learn.Skill? skill = null, known = null;
                if (!direct && !outside && source is "chat" or "voice" && turn.Link != true && MindParts.PromptParts(Store).Distress(turn.Text ?? "") is null)
                {
                    var asked = turn.Text ?? "";
                    if (Sahar.Core.Mind.Learn.LearnIntents.Parse(asked) is { Link: { } link })
                    {
                        Send(new MindMsg { T = "say", Id = id, Text = _study.Add(link), Final = true, Brain = "local" });
                        return;
                    }
                    var taught = await _teach.HandleAsync(asked, new WarmLlm(_runtime, Send), _hello.Lang == "en", ct);
                    if (taught is { Try: null } reply)
                    {
                        Send(new MindMsg { T = "say", Id = id, Text = reply.Say, Final = true, Brain = "local" });
                        return;
                    }
                    skill = taught?.Try ?? Sahar.Core.Mind.Learn.Teach.For(asked, _study.Skills);
                    if (skill is null) known = Sahar.Core.Mind.Learn.Teach.Known(asked, _study.Skills);
                    if (skill is null) Send(new MindMsg { T = "state", Id = id, Phase = "thinking" });   // her search may take its 4 seconds
                    if (skill is null) lib = await _study.ForAsync(asked, ct);
                    if (skill is not null || lib.Any) MindLog.Write(FormattableString.Invariant($"turn: {(skill is null ? "library" : "skill")} pieces={lib.Found.Count}{(lib.His ? " his" : "")}"));
                }
                // 0.17: the chat window's free words may go online (spec §5); everything else stays local, untouched.
                if (source == "chat" && turn.Window == true && skill is null)   // 0.28: a skill he taught uses tools: her local brain
                {
                    var s = Settings();
                    var chain = _online.Chain();
                    // Review I2: a distress cue goes to the local runner (the fixed reply, and her quiet day after).
                    bool distressCue = MindParts.PromptParts(Store).Distress(turn.Text ?? "") is not null;
                    var (brain, reason) = BrainRouter.Decide(new RouteInput(source, true, turn.Brain, s.MindLocalOnly, s.MindOnlineConsent, turn.Text ?? "", _online.AnyUsable(chain), distressCue)
                        { HisFile = lib.His });   // 0.28: a piece of his own file never leaves the laptop
                    MindLog.Write($"turn: route {(brain == BrainChoice.Online ? "online" : "local")} ({reason})");
                    if (brain == BrainChoice.Online)
                    {
                        // 2ج: her tools for the online brain, through the same caller (the engine's one guard) as her local brain.
                        var o = await _online.Turn(MindParts.PromptParts(Store), Store, _events, _tools, EyesNow, lib, Seen).RunAsync(turn with { Id = id }, Hello, chain, this, ct,
                            reg => Runner.Caller(this, id, reg, link: turn.Link == true, chatLearn: TurnRunner.LearnTurn(_hello.Caps?.Learn != false, turn.Link == true, turn.Outside == true, lib.Any), ct, online: true,
                                TurnRunner.OwnTurn(true, turn.Link == true, turn.Outside == true, lib.Any), chat: true));
                        MindLog.Write(o.Answered
                            ? FormattableString.Invariant($"turn: online {o.Provider ?? "fixed"} first={o.FirstMs}ms total={o.TotalMs}ms out={o.OutTokens}")
                            : $"turn: online fell through ({o.LastError ?? "none"}){(o.Note is OnlineTurn.ToldLine or OnlineTurn.BlockedLine or OnlineTurn.QuotaLine ? ", told" : o.Note is not null ? ", offline told" : "")}");
                        _online.SendStatus();
                        if (_online.State.Offline) _online.Probe(_quit.Token);   // 0.26: offline until a probe reaches one
                        if (o.Provider == ProviderProfiles.OpenRouterId) _ = _online.RefreshOpenRouterAsync(_quit.Token).ContinueWith(_ => _online.SendStatus(), TaskScheduler.Default);
                        if (o.Answered) return;   // 0.26.1: a rest's line was already sent by the turn, before the answer
                        if (o.Local is { } his)
                        {
                            // 2ج spec §5.2: his page, screen, clipboard, files or day: only her local brain reads it, with no tools.
                            if (o.Note is { } told) Send(new MindMsg { T = "say", Id = id, Text = told, Final = false, Kind = "note", Brain = "local" });
                            if (his.Tool == "screen.look") his = his with { Png = ScreenShot(his.Text) };   // 24/12: at once, as the engine checked it; her eyes open after
                            else if (!_runtime.Loaded)
                            {
                                Send(new MindMsg { T = "state", Id = id, Phase = "loading" });
                                Send(new MindMsg { T = "ready", Ready = await _runtime.WarmAsync(ct) });   // not ready: she says she can't now
                            }
                            await Runner.AnswerFromAsync(turn with { Id = id }, Hello, his, this, ct);
                            Cut();
                            return;
                        }
                        // Out for today, blocked (403), or no internet: she says so once, then her local brain answers.
                        if (o.Note is { } note) Send(new MindMsg { T = "say", Id = id, Text = note, Final = false, Kind = "note", Brain = "local" });
                    }
                }
                // 0.17 review: the chat window takes long text for the online brain; her small local brain gets its start.
                if (turn.Text is { Length: > LocalLineMax } longLine) turn = turn with { Text = longLine[..LocalLineMax] };
                if (!_runtime.Loaded && !direct)
                {
                    Send(new MindMsg { T = "state", Id = id, Phase = "loading" });
                    var ready = await _runtime.WarmAsync(ct);
                    Send(new MindMsg { T = "ready", Ready = ready });
                }
                Send(new MindMsg { T = "state", Id = id, Phase = "thinking" });
                if (!direct && turn.Window == true && _runtime is RuntimeHost small && small.TellSmall())   // 1ب: only the chat window shows a note beside an answer
                    Send(new MindMsg { T = "say", Id = id, Text = RuntimeText.SmallForNow, Final = false, Kind = "note", Brain = "local" });
                // 1ب: read here, outside her chat budget (a cold big model needs its 20 seconds once). A distress cue waits for nothing.
                if (!direct && source is "chat" or "voice" && MindParts.PromptParts(Store).Distress(turn.Text ?? "") is null)
                    await _primer.ReadyAsync(Runner.Prefix(turn, Hello, lib.Any), ct);
                if (source == "draft" && MindParts.PromptParts(Store).Distress(turn.Text ?? "") is { } hurt)
                {
                    // Review X3: a distress cue is never drafted; the fixed reviewed reply comes first.
                    MindLog.Write("turn: distress (fixed reply)");
                    Send(new MindMsg { T = "say", Id = id, Text = hurt.Text + "\n" + string.Join("\n", hurt.Help), Mood = "calm", Final = true });
                }
                else if (source == "draft")
                {
                    var draft = await MindParts.Drafter(new LazyLlm(_runtime), Store).DraftAsync(new Sahar.Core.Mind.Drafts.DraftRequest(turn.Text ?? ""), ct);
                    if (draft is null) MindLog.Write("turn: dropped draft-empty");
                    Send(draft is null ? new MindMsg { T = "error", Id = id, Error = "bad-output" } : new MindMsg { T = "draft", Id = id, Text = draft.Text, Kind = draft.Label });
                }
                else
                {
                    var tr = Runner;
                    (tr.Library, tr.Skill, tr.KnownSkill) = (lib, skill, known);
                    await tr.RunAsync(turn with { Id = id }, Hello, this, ct);
                    Cut();
                }
            }
            catch (OperationCanceledException)
            {
                var code = CutCode();
                Send(new MindMsg { T = "error", Id = id, Error = code });
                if (code == "timeout") Send(new MindMsg { T = "say", Id = id, Text = Sahar.Core.Mind.Tools.ToolTemplates.Timeout, Final = true });   // 1ب: the engine waits for this line
            }
            catch (MindRuntimeException e) { MindLog.Write($"turn: dropped {e.Code}{(e.Detail is { } d ? " " + d : "")}"); Send(new MindMsg { T = "error", Id = id, Error = e.Code }); }
            catch (Exception e) { MindLog.Write($"turn: failed ({e.GetType().Name})"); Send(new MindMsg { T = "error", Id = id, Error = "bad-output" }); }
            finally
            {
                MindLog.Write($"turn: {source} {sw.ElapsedMilliseconds}ms{(_timing is { } tm ? $" ({tm})" : "")}");
                if (!dig) CountSlow(source, sw.ElapsedMilliseconds);   // 0.26: her diary counts her slow replies (a dig is meant to be long)
                _timing = null;
                SwitchIfFree(except: id);   // 0.19 review: never mid-turn
                _lastUse = DateTimeOffset.UtcNow;
                Send(new MindMsg { T = "state", Id = id, Phase = "idle" });   // always: the header's «عم فكّر…» ends
            }
        }, _quit.Token, timeout, id, source: outside ? "outside" : source,   // 0.30: his line on the laptop cancels it
            replaces: dig ? _ => true : running => TurnLane.Replaces(source, turn.Op, running.Source));
        if (started is null) { Send(new MindMsg { T = "error", Id = id, Error = "busy" }); return; }
        _lastUse = DateTimeOffset.UtcNow;
    }

    /// <summary>A chat or a dig is running (a cancelled one counts until it ends, as before 2أ).</summary>
    private bool TurnBusy => _tasks.Running(TaskRunner.Turn).Count > 0;

    /// <summary>No turn and no dig runs, but <paramref name="except"/> (the one ending now).</summary>
    private bool TurnsIdle(string? except = null) => _tasks.Running(TaskRunner.Turn).Concat(_tasks.Running(TaskRunner.Dig)).All(t => t.Id == except);

    /// <summary>«cancel»: the dig with this id, else the running turn (any, when no id comes).</summary>
    private bool CancelTurn(string? id) =>
        (id is not null && _tasks.Running(TaskRunner.Dig).Any(t => t.Id == id) ? id
            : _tasks.Running(TaskRunner.Turn).FirstOrDefault(t => id is null || t.Id == id)?.Id) is { } hit && _tasks.Cancel(hit);

    // ---- 0.26 «دفتري»: a life job is a turn of its own kind: any chat, voice or draft turn cancels it ----

    private const int SlowTurnMs = 15_000;
    private (DateOnly Day, int Count) _slow;

    private void CountSlow(string source, long ms)
    {
        if (source is not ("chat" or "voice") || ms < SlowTurnMs) return;
        var today = DateOnly.FromDateTime(DateTime.Now);
        _slow = _slow.Day == today ? (today, _slow.Count + 1) : (today, 1);
    }

    private int SlowToday() => _slow.Day == DateOnly.FromDateTime(DateTime.Now) ? _slow.Count : 0;

    private Sahar.Core.Mind.Life.LifeContext Life()
    {
        var s = Settings();
        return new Sahar.Core.Mind.Life.LifeContext(s.MindLifeMinutes, s.MindLearnChats, _hello.Lang == "en",
            _hello.Address ?? new MindAddress(Gender.Unknown, null));
    }

    private Sahar.Core.Mind.Life.LifeRunner LifeRunner() => new(
        new LazyLlm(_runtime),
        Sahar.Core.Mind.Life.JournalStore.Open(MindPaths.Life, KeyWrap.Default),
        day => MindParts.ActionLog(MindParts.SecretBox(MindPaths.Personal), _ => null, () => DateTimeOffset.Now).Day(day),
        day => [.. (_online.History.Recent())
            .Where(h => DateOnly.FromDateTime(h.At.LocalDateTime) == day && h.User.Length > 0)
            .Select(h => Sahar.Core.Mind.Life.LifeParse.Cut(h.User.ReplaceLineEndings(" "), 120))
            .TakeLast(8)],
        Life,
        () => DateTimeOffset.Now, SlowToday, MindLog.Write)
    {
        // The model's load is not her thinking time, and a refused job never loads it (the runner calls this in between).
        Warm = WarmAsync,
    };

    private async Task WarmAsync(CancellationToken ct) { if (!_runtime.Loaded) Send(new MindMsg { T = "ready", Ready = await _runtime.WarmAsync(ct) }); }

    private void StartLife(MindMsg req)
    {
        var id = req.Id ?? Guid.NewGuid().ToString("n");
        // 0.28: a study he asked for goes on as long as a book needs (each piece is kept as she goes).
        var timeout = (req.Op == "study" ? TimeSpan.FromHours(2) : TimeSpan.FromMinutes(10)) + ServerArgs.LoadDeadline(_registry.Active?.Bytes ?? 0);
        var started = _tasks.Start(TaskRunner.Turn, req.Op == "study" ? TaskRole.Study : TaskRole.Life, TaskBrain.Local, async ct =>
        {
            var sw = Stopwatch.StartNew();
            try
            {
                await _swap.PassAsync(ct);
                Send(req.Op == "study" ? await _study.StudyAsync(req with { Id = id }, WarmAsync, ct) : await LifeRunner().RunAsync(req with { Id = id }, ct));
            }
            catch (OperationCanceledException) { Send(new MindMsg { T = "life-done", Id = id, Op = req.Op, Ok = false, Error = "cancelled" }); }
            catch (MindRuntimeException e) { MindLog.Write($"life: dropped {e.Code}"); Send(new MindMsg { T = "life-done", Id = id, Op = req.Op, Ok = false, Error = "model" }); }
            catch (Exception e) { MindLog.Write($"life: failed ({e.GetType().Name})"); Send(new MindMsg { T = "life-done", Id = id, Op = req.Op, Ok = false, Error = "bad-output" }); }
            finally
            {
                MindLog.Write($"life: {sw.ElapsedMilliseconds}ms");
                SwitchIfFree(except: id);
                _lastUse = DateTimeOffset.UtcNow;
            }
        }, _quit.Token, timeout, id, source: "life");   // any chat, voice or draft replaces it; nothing else does
        if (started is null)
        {
            Send(new MindMsg { T = "life-done", Id = id, Op = req.Op, Ok = false, Error = "busy" });
            return;
        }
        _lastUse = DateTimeOffset.UtcNow;
    }

    private const int LocalLineMax = 1000;
    private int _switchAfterTurn;

    /// <summary>0.18 → 0.19 review: the big brain he downloaded is active now — her runner and model change after the
    /// running turn ends, never under it.</summary>
    private void Switched()
    {
        Interlocked.Exchange(ref _switchAfterTurn, 1);
        SwitchIfFree();
    }

    /// <summary>1ب: nor under an exam: its other rows would run on the new model and be written on the old one.</summary>
    private void SwitchIfFree(string? except = null)
    {
        if (TurnsIdle(except) && Volatile.Read(ref _benching) == 0 && !_swap.Active && Interlocked.Exchange(ref _switchAfterTurn, 0) == 1) { _runner = null; _ = Unload(); }
    }
    private readonly SemaphoreSlim _onlineOps = new(1, 1);

    /// <summary>0.17: the page's key, test, status and bench — one at a time (review), each ending with an online-status.</summary>
    private void Online(MindMsg m)
    {
        _lastUse = DateTimeOffset.UtcNow;
        _ = Task.Run(async () =>
        {
            try
            {
                await _onlineOps.WaitAsync(_quit.Token);
                try { await _online.HandleAsync(m, _quit.Token); }
                finally { _onlineOps.Release(); }
                if (m.Op is "key" or "forget") _tools.Recheck();   // 0.20: a new or removed Groq key checks the voice again
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { MindLog.Write($"online: {m.Op} failed ({e.GetType().Name})"); _online.SendStatus(); }
        });
    }

    /// <summary>0.19: the «الأدوات» page's ops (add, enable, grant, check…), each ending with a tools-status.</summary>
    private void Tools(MindMsg m)
    {
        _lastUse = DateTimeOffset.UtcNow;
        _ = Task.Run(async () =>
        {
            try { await _tools.HandleAsync(m, _quit.Token); }
            catch (OperationCanceledException) { }
            catch (Exception e) { MindLog.Write($"tools: {m.Op} failed ({e.GetType().Name})"); _tools.SendStatus(); }
        });
    }

    private async Task Warm()
    {
        _swap.Asleep = false;   // he is back
        if (_swap.Active) return;   // her eyes are open for a look: his brain comes back by itself after it
        Interlocked.Increment(ref _warming);
        Interlocked.Increment(ref _busy);   // 1ب: never put to sleep while she gets ready
        _lastUse = DateTimeOffset.UtcNow;
        try
        {
            if (!_runtime.Loaded)
            {
                Send(new MindMsg { T = "state", Phase = "loading" });
                try { Send(new MindMsg { T = "ready", Ready = await _runtime.WarmAsync(_quit.Token) }); }
                finally { Send(new MindMsg { T = "state", Phase = "idle" }); }
            }
            if (_runtime is RuntimeHost) await _primer.ReadyAsync(Runner.Prefix(new MindMsg { Source = "chat" }, Hello, false), _quit.Token);   // 1ب
        }
        catch (MindRuntimeException e) { Send(new MindMsg { T = "error", Error = e.Code }); }
        catch (OperationCanceledException) { }
        catch (Exception e) { MindLog.Write($"runtime: warm failed ({e.GetType().Name})"); Send(new MindMsg { T = "error", Error = "load-failed" }); }
        finally { Interlocked.Decrement(ref _busy); Interlocked.Decrement(ref _warming); _lastUse = DateTimeOffset.UtcNow; }
    }

    /// <summary>1ب: one word after her instructions, one token back: the server keeps what it read for his real question.</summary>
    private async Task ReadPrefixAsync(string system, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        var host = _runtime as RuntimeHost;
        if (host is not null && await host.RestoreAsync(system, ct)) { MindLog.Write($"runtime: her instructions restored {sw.ElapsedMilliseconds}ms"); return; }
        try { await _runtime.Llm.CompleteAsync(new LlmRequest([new ChatMessage("system", system), new ChatMessage("user", "مرحبا")], null, Sampling.Chat with { MaxTokens = 1 }), null, ct); }
        catch (MindRuntimeException e) when (e.Code is "bad-output" or "thinking") { }   // one token is no answer: they were read all the same
        MindLog.Write($"runtime: her instructions read {sw.ElapsedMilliseconds}ms");
        if (host is null) return;
        sw.Restart();
        MindLog.Write($"runtime: her instructions {(await host.KeepAsync(system, ct) ? "kept" : "not kept")} {sw.ElapsedMilliseconds}ms");
    }

    private async Task Unload()
    {
        await _runtime.UnloadAsync();
        Send(new MindMsg { T = "state", Phase = "unloaded" });
    }

    private MindMsg Models() => new() { T = "models", Models = _registry.List(), Model = _registry.Active?.Id };

    private void Model(MindMsg m)
    {
        switch (m.Op)
        {
            case "use" when m.Model is { } id:
                if (_registry.Use(id)) Switched();   // the next warm loads it; memory is untouched (0.18: a new budget)
                break;
            case "remove" when m.Model is { } id && _registry.Find(id) is { } e:
                if (e.Active) _ = Unload();
                if (e.Origin != ModelOrigin.Local && e.LocalPath is { } path) { try { File.Delete(path); } catch (IOException) { } }
                if (e.Origin == ModelOrigin.Recommended) _registry.MarkRemoved(id); else _registry.Remove(id);
                break;
        }
        Send(Models());
    }

    /// <summary>Downloads (spec §6). The engine sends "start" only after his yes (the page's «نزّليه» or the bubble's «إي»).</summary>
    private void Download(MindMsg m)
    {
        if (m.Model == "runtime-cuda") { CudaPack(m.Op); return; }
        var entry = m.Model is { } id ? _registry.Find(id) : _registry.Find(ModelCatalog.DefaultId);
        if (entry is null || entry.Sha256 is null || entry.Repo is null || entry.Commit is null || entry.File is null)
        {
            Send(new MindMsg { T = "progress", Progress = new DownloadProgress(m.Model ?? "", "", 0, 0, 0, "failed", null, "unknown-model") });
            return;
        }
        var file = Path.Combine(MindPaths.Models, entry.File);
        var url = new Uri($"https://huggingface.co/{entry.Repo}/resolve/{entry.Commit}/{Uri.EscapeDataString(entry.File)}");
        var dl = new Downloader(new SocketsHttpHandler { AllowAutoRedirect = false }, () => DateTimeOffset.Now, FreeBytes);
        switch (m.Op)
        {
            case "check":
                _ = Task.Run(async () =>
                {
                    Send(new MindMsg { T = "progress", Progress = new DownloadProgress(entry.Id, entry.File, 0, entry.Bytes, 0, "checking", "hf") });
                    var reach = await dl.CheckAsync(url, _quit.Token);
                    MindLog.Write($"download: reach {(reach.Ok ? "ok" : reach.Why)}");
                    long done = Downloader.ReadState(file)?.Offset ?? 0;
                    Send(new MindMsg { T = "progress", Progress = new DownloadProgress(entry.Id, entry.File, done, entry.Bytes, 0, reach.Ok ? "reachable" : "blocked", "hf", reach.Why) });
                });
                break;
            case "start" or "resume":
                _download.Start(_quit.Token, async ct =>
                {
                    var reach = await dl.CheckAsync(url, ct);
                    if (!reach.Ok)
                    {
                        Send(new MindMsg { T = "progress", Progress = new DownloadProgress(entry.Id, entry.File, 0, entry.Bytes, 0, "blocked", "hf", reach.Why) });
                        return;
                    }
                    var plan = new DownloadPlan(entry.Id, url, file, entry.Bytes, entry.Sha256, DateTimeOffset.Now);
                    var progress = new Reporter(p => { _lastUse = DateTimeOffset.UtcNow; Send(new MindMsg { T = "progress", Progress = p }); });
                    var sw = Stopwatch.StartNew();
                    var r = await dl.RunResumingAsync(plan, progress, ct);   // 0.14.1: a network drop resumes by itself
                    MindLog.Write($"download: {r.State} after {sw.Elapsed.TotalSeconds:0}s ({r.Error ?? "-"})");
                    if (r.State == "done")
                    {
                        _registry.MarkInstalled(entry.Id, file);
                        if (_registry.Active is null) _registry.Use(entry.Id);
                        Send(Models());
                    }
                    else Send(new MindMsg { T = "progress", Progress = new DownloadProgress(entry.Id, entry.File, r.Done, entry.Bytes, 0, r.State, "hf", r.Error ?? (r.Missing > 0 ? r.Missing.ToString(System.Globalization.CultureInfo.InvariantCulture) : null)) });
                }, e => DownloadEnded(entry.Id, entry.File, Downloader.ReadState(file)?.Offset ?? 0, entry.Bytes, "hf", e));
                break;
            case "pause": _download.Pause(); break;
            case "cancel":
                _ = Task.Run(async () =>
                {
                    await _download.StopAsync();   // 1ب: its file is closed before it goes (deleting it open crashed her brain)
                    try { Downloader.Discard(file); }
                    catch (Exception e) when (e is IOException or UnauthorizedAccessException) { MindLog.Write($"download: not deleted ({e.GetType().Name})"); }
                    Send(new MindMsg { T = "progress", Progress = new DownloadProgress(entry.Id, entry.File, 0, entry.Bytes, 0, "cancelled", "hf") });
                });
                break;
        }
    }

    /// <summary>1ب: a download that did not end by itself says so («كمّلي» works again at once).</summary>
    private void DownloadEnded(string id, string file, long done, long bytes, string from, Exception e)
    {
        bool stopped = e is OperationCanceledException;
        MindLog.Write($"download: {(stopped ? "stopped" : "failed")} ({e.GetType().Name})");
        Send(new MindMsg { T = "progress", Progress = new DownloadProgress(id, file, done, bytes, 0, stopped ? "paused" : "failed", from, stopped ? null : e is IOException or UnauthorizedAccessException ? "io" : "network") });
    }

    /// <summary>The optional CUDA pack (spec §5: ≈ 680 MB, only on his yes): the official llama.cpp CUDA 12.4 build and
    /// its cudart DLLs, each verified against tools/mind/pins.json, unpacked into %LocalAppData%\Sahar\runtime.</summary>
    private void CudaPack(string? op)
    {
        if (op is "pause" or "cancel") { _download.Pause(); return; }
        if (op is not ("start" or "resume")) return;
        var pins = RuntimePins.Load();
        _download.Start(_quit.Token, async ct =>
        {
            try
            {
                var dl = new Downloader(new SocketsHttpHandler { AllowAutoRedirect = false }, () => DateTimeOffset.Now, FreeBytes);
                foreach (var variant in new[] { "cuda", "cudart" })
                {
                    var a = pins.Asset(variant)!;
                    if (a.Sha256 is null) { Send(new MindMsg { T = "progress", Progress = new DownloadProgress("runtime-cuda", a.Name, 0, a.Bytes, 0, "failed", "github", "not-pinned") }); return; }
                    var zip = Path.Combine(MindPaths.Runtime, a.Name);
                    var plan = new DownloadPlan("runtime-cuda", RuntimePins.Url(pins, a), zip, a.Bytes, a.Sha256, DateTimeOffset.Now);
                    var r = File.Exists(zip) ? new DownloadResult("done", a.Bytes) : await dl.RunAsync(plan, new Reporter(p => Send(new MindMsg { T = "progress", Progress = p })), ct);
                    MindLog.Write($"download: cuda {variant} {r.State}");
                    if (r.State != "done") { Send(new MindMsg { T = "progress", Progress = new DownloadProgress("runtime-cuda", a.Name, r.Done, a.Bytes, 0, r.State, "github", r.Error) }); return; }
                    var dir = Path.Combine(MindPaths.Runtime, variant);
                    var tmp = dir + ".unzip";
                    if (Directory.Exists(tmp)) Directory.Delete(tmp, true);
                    System.IO.Compression.ZipFile.ExtractToDirectory(zip, tmp);
                    Directory.CreateDirectory(dir);
                    foreach (var f in Directory.EnumerateFiles(tmp, "*", SearchOption.AllDirectories))
                    {
                        var n = Path.GetFileName(f);
                        if (n == "llama-server.exe" || n.EndsWith(".dll", StringComparison.OrdinalIgnoreCase) || n.StartsWith("LICENSE", StringComparison.OrdinalIgnoreCase))
                            File.Copy(f, Path.Combine(dir, n), overwrite: true);
                    }
                    Directory.Delete(tmp, true);
                    File.Delete(zip);
                }
                Send(new MindMsg { T = "progress", Progress = new DownloadProgress("runtime-cuda", "", 1, 1, 0, "done", "github") });
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                MindLog.Write($"download: cuda unpack failed ({e.GetType().Name})");
                Send(new MindMsg { T = "progress", Progress = new DownloadProgress("runtime-cuda", "", 0, 0, 0, "failed", "github", "io") });
            }
        }, e => DownloadEnded("runtime-cuda", "", 0, 0, "github", e));
    }

    private async Task Bench(bool quick)
    {
        if (_registry.Active is not { } model && _runtime is not ScriptRuntime) { Send(new MindMsg { T = "error", Error = "model-missing" }); return; }
        var id = _registry.Active?.Id ?? "script";
        // Audit 2026-12-12: one measure at a time, never under a turn (a second one disposed the server the first was loading).
        if (!TurnsIdle() || _swap.Active || Interlocked.CompareExchange(ref _benching, 1, 0) != 0) { MindLog.Write("bench: busy"); Send(new MindMsg { T = "error", Error = "busy" }); return; }
        Interlocked.Increment(ref _busy);
        try
        {
            Send(new MindMsg { T = "state", Phase = "loading" });
            if (_runtime is RuntimeHost exact) exact.Exact = true;   // 1ب: the model he asked about, never the small one standing in
            await _runtime.UnloadAsync();   // a cold load is part of the measure
            // 1ب: the exam is her real turn (CI's scripted brain may know fewer tools: the bench's own then).
            var (system, tools) = Runner.Exam(_hello);
            bool real = BenchSuite.Tools.All(t => tools.Any(x => x.Name == t.Name));
            if (!real) (system, tools) = (BenchSuite.SystemPrompt(BenchSuite.Tools), BenchSuite.Tools);
            var schema = MindParts.ToolRegistry(tools).DecisionSchema();
            var r = await BenchRunner.RunAsync(new LazyLlm(_runtime), id, schema, async () =>
                {
                    var ready = await _runtime.WarmAsync(_quit.Token);
                    if (_runtime is RuntimeHost { Serving: var on } && on?.ModelId != id) throw new MindRuntimeException("busy", "another-model");   // 1ب: its marks are its own
                    return ready;
                },
                () => _runtime is RuntimeHost h ? h.Memory() : (0, 0), golden: !quick, null, () => DateTimeOffset.Now, _quit.Token,
                int.TryParse(Environment.GetEnvironmentVariable("SAHAR_MIND_BENCH_ROWS"), out var n) && n > 0 ? n : null, system, tools);
            if (_registry.Find(id) is not null) _registry.SetBench(id, r);
            MindLog.Write(FormattableString.Invariant($"bench: load={r.LoadMs}ms first={r.FirstTokenMs}ms tps={r.TokPerSec} dialect={r.DialectPass}/{r.DialectTotal} tools={r.ToolPass}/{r.ToolTotal} inject={r.InjectPass}/{r.InjectTotal}"));
            Send(new MindMsg { T = "bench-result", Bench = r });
            Send(Models());
        }
        catch (MindRuntimeException e) { MindLog.Write($"bench: failed ({e.Code})"); Send(new MindMsg { T = "error", Error = e.Code }); }
        catch (OperationCanceledException) { MindLog.Write("bench: cancelled"); }
        catch (Exception e) { MindLog.Write($"bench: failed ({e.GetType().Name})"); Send(new MindMsg { T = "error", Error = "bad-output" }); }
        finally { if (_runtime is RuntimeHost exact) exact.Exact = false; Interlocked.Decrement(ref _busy); Volatile.Write(ref _benching, 0); SwitchIfFree(); _lastUse = DateTimeOffset.UtcNow; Send(new MindMsg { T = "state", Phase = "idle" }); }
    }

    private int _benching;   // 1 while a measure runs

    private async Task IdleLoop()
    {
        while (!_quit.IsCancellationRequested)
        {
            try { await Task.Delay(TimeSpan.FromSeconds(Environment.GetEnvironmentVariable("SAHAR_MIND_FAST_IDLE") == "1" ? 2 : 15), _quit.Token); }
            catch (OperationCanceledException) { return; }
            if (!TurnsIdle() || _download.Busy || Volatile.Read(ref _busy) > 0 || _research.Busy || _swap.Active) continue;   // 0.27: never unloaded or gone under a job
            var s = Settings();
            // 1ب: longer on the charger; the small one standing in leaves after 5 minutes, so the big one comes back.
            int minutes = IdlePolicy.Minutes(s.MindUnloadMinutes, Native.OnBattery(), Native.FreeRamMB());
            if (_runtime is RuntimeHost { SteppedIn: true }) minutes = Math.Min(minutes, IdlePolicy.Auto);
            var step = IdlePolicy.Decide(DateTimeOffset.UtcNow, _lastUse, _runtime.Loaded, minutes);
            if (step == IdleStep.Unload && _eyes.KeepsLoaded(DateTimeOffset.UtcNow)) continue;   // 0.24: glances keep her brain up (a reload each costs more)
            if (step == IdleStep.Unload) { await Unload(); _lastUse = DateTimeOffset.UtcNow; continue; }
            if (step == IdleStep.Exit && !s.ReachOn() && !_study.Busy && !_research.Waits && !_ear.On && !_eyes.On && !_voice.Speaking) { MindLog.Write("mind: idle, exiting"); _quit.Cancel(); continue; }   // 0.23: her ear keeps her up; 0.24: her eyes too; 0.30: his door from outside
            if (_judge is { Pending: > 0 } judge && _runtime.Loaded && _runtime is not ScriptRuntime)
            {
                // 2هـ-1 §4.2: nothing is due, so one second look at a «maybe» text while the brain is up and free. Never loads it, never
                // counts as use (_lastUse stays), so the unload still comes on time; _busy holds it up for the call like a bench.
                Interlocked.Increment(ref _busy);
                try { MindLog.Write("security: judged " + (await judge.RunOneAsync(new LazyLlm(_runtime), _quit.Token) switch { true => "yes", false => "no", null => "none" })); }
                catch (OperationCanceledException) { return; }
                catch (Exception) { MindLog.Write("security: judged none"); }   // nothing here may end the idle loop
                finally { Interlocked.Decrement(ref _busy); }
            }
        }
    }

    private async Task WatchParent(int pid)
    {
        try
        {
            using var p = Process.GetProcessById(pid);
            await p.WaitForExitAsync(_quit.Token);
            MindLog.Write("mind: the engine went");
            _quit.Cancel();
        }
        catch (ArgumentException) { _quit.Cancel(); }
        catch (OperationCanceledException) { }
    }

    private static long FreeBytes(string dir)
    {
        try { return new DriveInfo(Path.GetPathRoot(dir)!).AvailableFreeSpace; }
        catch (Exception) { return long.MaxValue; }
    }

    private sealed class Reporter(Action<DownloadProgress> on) : IProgress<DownloadProgress>
    {
        public void Report(DownloadProgress value) => on(value);
    }

    /// <summary>0.28: her brain for the few words of a teaching, loaded when it is first asked.</summary>
    private sealed class WarmLlm(IMindRuntime runtime, Action<MindMsg> send) : ILlm
    {
        public async Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct)
        {
            if (!runtime.Loaded) send(new MindMsg { T = "ready", Ready = await runtime.WarmAsync(ct) });
            return await runtime.Llm.CompleteAsync(request, partial, ct);
        }
    }

    /// <summary>The runtime's LLM, looked up per call (the server's port changes after an unload).</summary>
    private sealed class LazyLlm(IMindRuntime runtime) : ILlm
    {
        public Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct) => runtime.Llm.CompleteAsync(request, partial, ct);
    }
}
