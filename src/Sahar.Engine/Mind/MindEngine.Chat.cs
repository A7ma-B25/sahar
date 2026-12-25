using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Sahar.Core.Chat;
using Sahar.Core.Link;
using Sahar.Core.Menu;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Eyes;
using Sahar.Core.Mind.Approvals;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Initiative;
using Sahar.Core.Mind.Life;
using Sahar.Core.Mind.Log;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Protocol;
using Sahar.Core.Settings;
using Sahar.Core.Text;
using Sahar.Engine.Diagnostics;
using Sahar.Engine.Menu;
using Sahar.Engine.Mind.Tools;
using Windows.System;

namespace Sahar.Engine.Mind;

// STREAM C owns this file (feat/0.14-autonomy): chat routing, the tools mapped to her abilities, the Ask drill, the
// action log, initiative, the header's words.
internal sealed partial class MindEngine
{
    /// <summary>The 0.13 sources as tools (the lead's adapter in App.cs); null = weather/Claude/shelf tools not announced.</summary>
    public IActivityTools? ActivityTools { get; set; }
    /// <summary>The once-a-day download question when he chats and no model is present (default: stream A's).</summary>
    public Action? OfferDownload { get; set; }
    /// <summary>«اكتبلي رد بأسلوبي…» (stream B's <c>DraftAsk.Parse(line) is not null</c>, set at integration): such a line
    /// is a turn with source "draft" (Ruling 6); B shows the draft with «بصوتك» and a copy button. Drafting never sends.</summary>
    public Func<string, bool>? IsDraftAsk { get; set; }
    /// <summary>0.17 (ruling R2): a card line that asks her to write or explain, with online usable: App moves it to the chat window.</summary>
    public Action<string>? MoveToChat { get; set; }

    private EngineTools _tools = null!;
    private (DateTimeOffset At, bool Value) _reminderToday = (DateTimeOffset.MinValue, false);

    /// <summary>0.25: his reminder later today (read from her reminder book at most every 5 minutes).</summary>
    public bool ReminderLaterToday()
    {
        var now = DateTimeOffset.Now;
        if (now - _reminderToday.At >= TimeSpan.FromMinutes(5) || now.Date != _reminderToday.At.Date)
        {
            bool v = false;
            try { v = _tools is not null && _tools.ReminderLaterToday(now); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException) { }
            _reminderToday = (now, v);
        }
        return _reminderToday.Value;
    }
    private Sahar.Core.Mind.Memory.ISecretBox _box = null!;
    private IToolRegistry _registry = null!;
    private readonly IAutonomyPolicy _policy = MindParts.Policy();
    private readonly IInitiativeGate _gate = MindParts.Gate();
    private IActionLog _log = null!;
    /// <summary>2ج day.summary reads what she did today.</summary>
    internal IActionLog ActionLog => _log;
    private AskDrill _ask = null!;
    private DispatcherQueueTimer _initiative = null!;

    /// <summary>The turns she is in: id → who started it and his line (clipped; kept only in the encrypted log).</summary>
    private readonly Dictionary<string, (ActSource Source, string? Line, string Kind)> _turns = [];
    private string? _chatTurn;   // the chat turn the header follows
    private readonly Dictionary<string, string> _ran = [];   // 0.15.0: what the turn's last action really did (Core template)
    private readonly HashSet<string> _acting = [];            // review I2: chat turns that sent a call (no bubble streaming)
    private readonly HashSet<string> _flagged = [];           // 2هـ-1: the tainted turns whose text the scan flagged (their asks are counted)
    private readonly HashSet<string> _tainted = [];           // 0.19 spec §7: turns that already got untrusted tool output
    private readonly Dictionary<string, IReadOnlyList<string>> _links = [];   // 0.23: the https links in his own line
    private BubbleStream? _bubble;                            // review I2: the chat turn's words in her bubble (card closed)
    private int _bubbleClicks;                                // his bubble clicks when this turn first drew there
    private int _turnSeq;
    private DateOnly _offeredOn;
    // initiative
    private DateTimeOffset? _lastLine, _awaitingAnswerSince, _pausedUntil;
    private int _dismissed, _linesToday;
    private DateOnly _linesDay;
    private string _lastGate = "none";
    // 0.15.0: when she may even ask her brain (spaced checks, ≥ 20 min between lines, a cap per hour, no repeated topic).
    private readonly InitiativeSchedule _schedule = new(DateTimeOffset.Now);
    private readonly List<DateTimeOffset> _selfAsks = [];
    private DateTimeOffset _cameraSince = DateTimeOffset.MinValue;
    // the header fact, once a day
    private DateOnly _todayFactDay;
    private bool _todayFactShown;
    // test mode: a fake Mind (the UI stage plays its lines)
    private bool _fake;
    private readonly ConcurrentQueue<string> _sent = new();

    partial void AttachChat()
    {
        _box = MindParts.SecretBox(MindPaths.Personal);
        _tools = new EngineTools(this, ActivityTools, _box, () => _gate.Check(GateInputs()).Open);
        _registry = MindParts.ToolRegistry(_tools.Announced());
        _log = MindParts.ActionLog(_box, name => _tools.Get(name), () => DateTimeOffset.Now);
        NewApprovals();
        ApprovalsStarted();   // 2ب: last run's moments are dropped, its waits sit in the box
        _pausedUntil = LoadPause();
        IsDraftAsk ??= t => Sahar.Core.Mind.Drafts.DraftAsk.Parse(t) is not null;
        Ui.TryEnqueue(() => Safe(_tools.ArmSaved));   // her reminders from before a restart
        _ask = new AskDrill(Ui, Menu, Panel)
        {
            InChat = (q, a) => Chat?.Ask(q, a, Sahar.Core.Chat.ChatAsks.Mind) ?? false,   // 0.16: while the chat window is open the ask goes there
            TimedOutInChat = how => Chat?.AskEnded(how),
            Shown = id => _approvals.Shown(id),   // 2ب: a moment's two minutes start with its card
            // 0.23 bug 18: a link turn's question goes into «تجربة Claude 🔗» (opened on it when he is not on another one).
            InLink = (q, a) =>
            {
                if (Chat is not { } hub) return false;
                if (!hub.IsOpen) hub.OpenLink();
                bool asked = false;
                hub.ForLink(() => asked = hub.Ask(q, a, Sahar.Core.Chat.ChatAsks.Link));
                return asked;
            },
        };
        _ask.Opened += () => Safe(() => { if (_chatTurn is not null) WorkFace(_work.Ask()); });
        OfferDownload ??= OfferDownloadQuestion;
        Surfaces.ChatHub.Clipboard = Copy;
        if (Chat is { } chatHub)
        {
            chatHub.OpenFolder = () => Safe(OpenPictures);   // 0.19: «افتح المجلد» on her picture and voice cards
            // 0.17.2: warm the online connection when the window opens (no chat quota; the Mind throttles it). Only a
            // running Mind (opening the window never starts her brain; a Mind that starts asks OpenRouter's counter anyway).
            chatHub.Opened = () => Safe(() => { if (Sahar.Core.Mind.Online.OnlineChain.Usable(Settings())) SendIfRunning(new MindMsg { T = "online", Op = "warm" }); });
            // 0.41.4 laptop trial: the window's typing never warmed her local brain (the 18 s load waited for «إرسال»).
            chatHub.Typed = () => Safe(() => { if (Ready() && ChatGoesLocal()) WarmUp(); });
            chatHub.SetBrain = v => { Save(x => x with { MindChatBrain = v }); Ui.TryEnqueue(() => Safe(chatHub.Refresh)); };
            // Review I1: a new or deleted conversation: the online brain's pairs go (same box, the Mind reads it fresh).
            chatHub.Deleted = conv => Safe(() => ChatDeleted(conv));
            chatHub.Cleared = () => Safe(() =>
            {
                new Sahar.Core.Mind.Turn.TurnHistory(_box, () => DateTimeOffset.Now, () => Settings().MindEpisodeDays).Clear("online");
                Log.Write("mind: online history cleared");
            });
        }   // review minor: an older draft (no copy of its own) copies too
        ChatHandler = OnChat;
        SettingsChanged += _ => Ui.TryEnqueue(() => Safe(() => Chat?.Refresh()));   // 0.17: the chip follows «العقل أونلاين»
        Received += OnMind;
        Menu.ChatTyped += () => { if (Ready()) WarmUp(); };
        Menu.OpenChanged += open => Safe(() => CardOpenChanged(open));
        Menu.TodayFact = TodayFact;
        CameraMic.Changed += on => { if (on) _cameraSince = DateTimeOffset.Now; };
        Director.NeedsYou += () => Ui.TryEnqueue(() => Safe(ClaudeAsking));
        _initiative = Ui.CreateTimer();
        _initiative.Interval = TimeSpan.FromMinutes(1);
        _initiative.Tick += (_, _) => Safe(() => Initiative(force: false));
        _initiative.Start();
        RegisterLogCommands();
        RegisterApprovalCommands();
        StartMeeting();   // 2د
        if (TestMode) RegisterTestCommands();
        Log.Write($"mind: {_registry.Announced.Count} tools");
    }

    /// <summary>1ج: a reminder's clock stops while the laptop sleeps: they are set again from the time now (App: wake, unlock).</summary>
    public void CheckReminders() => Safe(_tools.ArmSaved);

    /// <summary>The first line to the Mind (spec §3.2): the tools this engine has now. 0.41.4: for a local model that
    /// cannot call tools, LocalTalkOnly (its commands stay with the chat parser) while the online brain keeps them.</summary>
    public MindMsg Hello(bool toolCalls = true)
    {
        var s = Settings();
        return new MindMsg
        {
            T = "hello", Version = "1", Lang = s.Language == UiLanguage.English ? "en" : "ar", Address = new MindAddress(s.UserGender, s.UserName),
            Caps = new MindCaps(s.MindInitiative != InitiativeLevel.Off, s.MindLearnChats && !(_pausedUntil > DateTimeOffset.Now), s.MindVoice),
            Tools = _registry.Announced,
            LocalTalkOnly = toolCalls ? null : true,
        };
    }

    private static void Safe(Action a)
    {
        try { a(); }
        catch (Exception e) { Log.Write($"mind: error {e.GetType().Name}"); }
    }

    private bool MindReady() => _fake || Ready();

    /// <summary>0.41.4: the window's next line would go to her local brain (the router's own rule, no line yet).</summary>
    private bool ChatGoesLocal()
    {
        var s = Settings();
        return Sahar.Core.Mind.Online.BrainRouter.Decide(new Sahar.Core.Mind.Online.RouteInput("chat", true, s.MindChatBrain, s.MindLocalOnly,
            s.MindOnlineConsent, "", Sahar.Core.Mind.Online.OnlineChain.Usable(s))).Brain == Sahar.Core.Mind.Online.BrainChoice.Local;
    }

    /// <summary>0.16: the turn he started from the chat window (its words, thinking and errors go back there, and closing
    /// the card never cancels it).</summary>
    private string? _windowTurn;

    /// <summary>A line from the chat window: like the card's row, but her answer comes back to the window.</summary>
    public bool TakeWindowChat(ChatCommand c, string text, bool link = false)
    {
        if (link)
        {
            // 0.21 review I4: Claude's line, as typed in «تجربة Claude 🔗» (no suggestion, never a draft, never his).
            _linkNext = true;
            try { return TakeWindowChat(c, text); }
            finally { _linkNext = false; }
        }
        if (!_linkNext && _brainOnce is null) Chat?.DropSuggest();   // 1ج: his new line, not the one she asked about
        // 0.17 spec §9: with the chip on «محلي», a writing line gets one suggestion per conversation (never a silent switch).
        var s = Settings();
        if (!_linkNext && _brainOnce is null && c.Kind == ChatKind.Unknown && s.MindChatBrain == "local" && OnlineChain.Usable(s) && Intents.Writing(text)
            && !Intents.Action(text) && IsDraftAsk?.Invoke(text) != true && Chat is { } ch && ch.Here is { } asked && ch.SuggestOnce()
            && ch.Ask(Address.For(Address.You, SuggestLine), yes => Ui.TryEnqueue(() => Safe(() =>
            {
                Log.Write($"mind: online suggested ({(yes ? "yes" : "no")})");
                _brainOnce = yes ? "online" : "local";
                try { ch.In(asked, () => TakeWindowChat(c, text)); }   // where he wrote it, wherever he is by now
                finally { _brainOnce = null; }
            })), Sahar.Core.Chat.ChatAsks.Suggest, "إي، أونلاين", "لا، محلي", TimeSpan.FromMinutes(2)))
            return true;
        _fromWindowNext = true;   // review I3: the card's «عم فكّر…» is not for this turn
        try { if (!TakeChat(c, text)) return false; }
        finally { _fromWindowNext = false; }
        if (_answeredNow) { _answeredNow = false; return true; }   // review I4a: already answered, no turn to wait for
        _windowTurn = _chatTurn;
        if (_windowTurn is { } w) TurnIn(w);
        Chat?.Thinking(true);
        return true;
    }

    private bool _fromWindowNext;

    /// <summary>1ج: the conversation each window turn was asked in: her answer goes there, wherever he is by then.</summary>
    private readonly Dictionary<string, string> _turnConv = [];

    /// <summary>1ج: he deleted the conversation: what she was still working on for it ends, and nothing of it lands elsewhere.</summary>
    private void ChatDeleted(string conv)
    {
        foreach (var id in _turnConv.Where(t => t.Value == conv).Select(t => t.Key).ToList())
        {
            SendMind(new MindMsg { T = "cancel", Id = id });
            if (_dig?.Id == id) _dig = null;
            _turns.Remove(id);
            if (id == _chatTurn) { EndWork(); ThinkingFace(false); _chatTurn = null; }
            Forget(id);
            EndWindowTurn(id);
            LinkGone(id);
            Log.Write("mind: turn ended (its conversation was deleted)");
        }
    }

    private void TurnIn(string id)
    {
        if (Chat?.Here is { } conv) _turnConv[id] = conv;
    }

    // ---- 0.21 review I4, I1, M3: Claude's turns ----

    /// <summary>The next line is Claude's (from the link's sahar_chat).</summary>
    private bool _linkNext;
    /// <summary>Turns of «تجربة Claude 🔗» (Claude's, or his own line typed there): their words go to that conversation, their
    /// actions always ask him and are never logged as his.</summary>
    private readonly HashSet<string> _linkTurns = [];
    private readonly HashSet<string> _linkTool = [];
    /// <summary>The turn Claude's last line started, and its end (her final line and its route), once it ended.</summary>
    public string? LinkTurnId { get; private set; }
    private (string Text, string Route)? _linkEnd;

    /// <summary>Her brain waits for his yes/no (on the card, in the chat or in her bubble).</summary>
    public bool Asking => _ask.Where is not null;

    /// <summary>A turn of hers is running (Claude's line waits: his turn is never cancelled by Claude's).</summary>
    public bool TurnRunning => _chatTurn is not null || _ask.Where is not null;

    /// <summary>Where Claude's turn <paramref name="id"/> stands: ended (her line, route), waiting on his yes/no, or still going.</summary>
    public (bool Done, bool Asking, string? Text, string Route) LinkReply(string id)
    {
        if (id != LinkTurnId) return (true, false, LinkWords.Busy, "replaced");
        if (_linkEnd is { } end) return (true, false, end.Text, end.Route);
        return (false, _ask.Where is not null || Chat?.AskPending == true || Menu.Asking, null, "");
    }

    /// <summary>Her words as he reads them; review M2: in a link turn she talks to Claude (no agreement with him).</summary>
    private string To(string? id, string text) => id is not null && _linkTurns.Contains(id) ? text : Address.For(Address.You, text);

    private void LinkEnded(string id, string text, string? brain)
    {
        if (id != LinkTurnId) return;
        _linkEnd = (text, _linkTool.Contains(id) ? "tool" : brain ?? "local");
    }

    private void LinkGone(string id)
    {
        if (id == LinkTurnId && _linkEnd is null) _linkEnd = (LinkWords.Busy, "replaced");
        _linkTurns.Remove(id);
        _linkTool.Remove(id);
        _turnConv.Remove(id);
    }
    /// <summary>His answer to the suggestion, for the one line it was about.</summary>
    private string? _brainOnce;
    private const string SuggestLine = "هيدا بيطلع أحلى أونلاين، بدّك جاوبك أونلاين؟";

    /// <summary>0.17 spec §8 → 0.23 «عقلها الظاهر» (Mark I spec §7): her work faces while a chat turn runs — thinking,
    /// the hand's own face (searching, reading, running), asking, then done or stopped for a moment — only over her own
    /// face, never an event's.</summary>
    private readonly Sahar.Core.Expressions.WorkFlow _work = new();
    private bool _workShown;

    private void ThinkingFace(bool on)
    {
        if (on) WorkFace(_work.Start(DateTimeOffset.Now));
        else WorkFace(null);
    }

    private void WorkFace(Sahar.Core.Expressions.WorkState? state, bool end = false)
    {
        if (state is not { } ws)
        {
            if (!_workShown) return;
            _workShown = false;
            // Review: «off» goes back to the director's own face — a real Claude Code face that came meanwhile stays.
            if (Director.CurrentKey == "claude-working") return;
            Express("", false);
            return;
        }
        if (!_workShown && !Director.OwnFace) return;   // 0.22: her heart's face is her own face too; an event's face stays
        _workShown = !end;
        Express(Sahar.Core.Expressions.WorkFaces.For(ws), end);   // done / stopped pass after a moment
    }

    /// <summary>The chat turn ended: done (a real action worked), stopped (failed, declined, cancelled) or her own face.</summary>
    private void EndWork(bool cancelled = false)
    {
        var end = _work.End(cancelled);
        if (end is { } e && (_workShown || Director.OwnFace)) WorkFace(e, end: true);
        else WorkFace(null);
    }

    /// <summary>Review I3: a window turn ended (answered, replaced, failed): its «عم تكتب…» goes and nothing points at it.</summary>
    private void EndWindowTurn(string id)
    {
        if (id != _windowTurn) return;
        _windowTurn = null;
        Chat?.Thinking(false);
    }

    private bool FromWindow(string? id) => id is not null && id == _windowTurn;

    private bool SendMind(MindMsg m)
    {
        if (_fake)
        {
            _sent.Enqueue(Brief(m));
            while (_sent.Count > 40) _sent.TryDequeue(out _);
            return true;
        }
        return Send(m);
    }

    // ---- chat (spec §3.3: the fast path first) ----

    /// <summary>A line the fast path did not run goes to her brain: free words, greetings, a timer out of range. Clean
    /// commands stay instant and are logged as she runs them.</summary>
    private bool OnChat(ChatCommand c, string text)
    {
        bool link = _linkNext || (_fromWindowNext && Chat?.InLink == true);
        if (!link && _brainOnce is null) Chat?.DropSuggest();   // 1ج: spoken or on her card too
        if (ChromeOfferTaken(text, link)) return true;   // review I4a: his «إي» to «بدك ابحث بكرومك؟»
        // 0.22 heart: he talked to her (or Claude did, in «تجربة Claude 🔗»); another assistant's name is playful jealousy.
        // The line itself never reaches her heart or the log: only these event names.
        if (link) Feel("link.chat");
        else { Feel("talked"); if (Sahar.Core.Heart.HeartWords.OtherAssistant(text)) Feel("other.assistant"); }
        if (!link && !_voiceNext) MaybeCorrection(text);   // 0.23: a typed line that sets her last hearing right teaches her ear
        if (_awaitingAnswerSince is not null && !_linkNext) { _awaitingAnswerSince = null; _dismissed = 0; }   // he answered her
        bool draft = LinkTurns.MayDraft(link, MindReady() && IsDraftAsk?.Invoke(text) == true);   // 0.21 review I2
        var s0 = Settings();
        bool online = OnlineChain.Usable(s0);
        // 2ج spec §5.3: a brain that can take the line decides; the fast path is only for when neither can.
        // 12/12 laptop trial: a chat-only brain (no tools, by its bench) never takes a command: the parser runs it.
        bool free = draft || !ChatCommands.FastPath(c.Kind, c.OutOfRange, ChatCommands.BrainActs(MindReady() || (_fromWindowNext && online), ActiveModel()?.Ability, Script is not null));
        if (!free)
        {
            bool hushBefore = Dnd.On;
            if (!link) Ui.TryEnqueue(() => Safe(() => LogFastPath(c, text, hushBefore)));   // 0.21 review M3: not his
            return false;
        }
        // 0.17 (ruling R2): writing or explaining from the card → the chat window (never online from the card itself).
        if (!_fromWindowNext && !draft && online && s0.MindChatBrain != "local" && MoveToChat is { } move && Intents.Writing(text) && !Intents.Action(text))
        {
            Log.Write("mind: card line moved to the chat window (writing)");
            move(text);
            return true;
        }
        // 0.17: the chat window can talk online even before her local brain is there (actions still need it).
        if (!MindReady() && !(_fromWindowNext && online))
        {
            var today = DateOnly.FromDateTime(DateTime.Now);
            if (!link && c.Kind == ChatKind.Unknown && _offeredOn != today && !Settings().MindEnabled)
            {
                _offeredOn = today;
                Ui.TryEnqueue(() => Safe(() => OfferDownload?.Invoke()));   // after today's reply
            }
            return false;
        }
        var id = "c" + (++_turnSeq).ToString(CultureInfo.InvariantCulture);
        if (_linkNext && _chatTurn is not null) return false;   // review I4: Claude's line never replaces a turn (the door said «مشغولة»)
        if (_chatTurn is { } running) { SendMind(new MindMsg { T = "cancel", Id = running }); _turns.Remove(running); Forget(running); EndWindowTurn(running); LinkGone(running); }
        var source = draft ? "draft" : _voiceNext ? "voice" : "chat";   // 0.23: he spoke it — her reply is spoken too
        var turnMsg = new MindMsg { T = "turn", Id = id, Source = source, Text = text, Situation = Moment() };
        if (_fromWindowNext) turnMsg = turnMsg with { Window = true, Brain = _brainOnce ?? s0.MindChatBrain, Link = link ? true : null };   // 0.21: «تجربة Claude 🔗» is never learned from
        if (!SendMind(turnMsg)) return false;
        OutsideEnd(Sahar.Core.Mind.Reach.OutsideDoor.Busy);   // 0.30 review I2: the Mind cancels it without a word; his phone hears now
        if (link) _linkTurns.Add(id);
        if (_linkNext) { LinkTurnId = id; _linkEnd = null; }
        // 0.23: web.open acts alone only on a link he gave; 0.32.1: or the site his «افتحي» line named
        _links[id] = link ? [] : [.. Sahar.Core.Mind.Hands.HandsRules.Links(text), .. Sahar.Core.Mind.Hands.HandsRules.SiteLinks(text)];
        ThinkingFace(true);   // 0.17 spec §8: her body answers before any word
        if (_voiceNext) VoiceTurnStarted(id);
        _turns[id] = (ActSource.User, Clip(text, 60), source);
        _chatTurn = id;
        if (!_fromWindowNext) Menu.MindThinking(true);
        else Menu.MindThinking(false);   // a card turn it replaced was thinking
        Log.Write($"mind: turn {source}");
        return true;
    }

    /// <summary>The fast path ran a command: «شو عملت اليوم» gets its line (with undo while it applies).</summary>
    private void LogFastPath(ChatCommand c, string text, bool hushBefore)
    {
        var why = Clip(text, 60);
        switch (c.Kind)
        {
            case ChatKind.Timer when Timer.Running && ChatReply.TimerLength(c) is { } t:
                Append("timer.start", Call("timer.start", t.TotalSeconds % 60 == 0 ? $$"""{"minutes":{{(int)t.TotalMinutes}}}""" : $$"""{"seconds":{{(int)t.TotalSeconds}}}"""),
                    ActSource.User, why, ActionOutcome.Done,
                    TimerTokenNow());
                break;
            case ChatKind.Note when c.Text is not null && Notes.Store.Latest(1) is [var n]:
                Append("note.save", Call("note.save", """{"text":"x"}"""), ActSource.User, why, ActionOutcome.Done,
                    "note:" + n.At.UtcTicks.ToString(CultureInfo.InvariantCulture) + ":" + n.Text);
                break;
            case ChatKind.Hush when Dnd.On && !hushBefore:
                Append("hush.on", c.HushFor is { } h ? Call("hush.on", $$"""{"minutes":{{(int)h.TotalMinutes}}}""") : Call("hush.on", "{}"),
                    ActSource.User, why, ActionOutcome.Done, Dnd.Remaining is { } left
                        ? "hush:" + (DateTimeOffset.UtcNow + left).ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture) : "hush:off");
                break;
            case ChatKind.Sleep:
                Append("sleep.hide", Call("sleep.hide", """{"minutes":60}"""), ActSource.User, why, ActionOutcome.Done, null);
                break;
            case ChatKind.Game when c.Game is { } g:
                Append("game.start", Call("game.start", $$"""{"game":"{{g switch { Sahar.Core.Games.GameKind.Chase => "chase", Sahar.Core.Games.GameKind.HideSeek => "hide", Sahar.Core.Games.GameKind.Ball => "ball", _ => "stars" }}}"}"""),
                    ActSource.User, why, ActionOutcome.Done, null);
                break;
            case ChatKind.Move:
                Append("move.play", Call("move.play", $$"""{"move":"{{(c.Move == Sahar.Core.Motion.MotionKind.Dance ? "dance" : c.Move == Sahar.Core.Motion.MotionKind.Stretch ? "stretch" : "hop")}}"}"""),
                    ActSource.User, why, ActionOutcome.Done, null);
                break;
        }
    }

    private string? TimerTokenNow() =>
        Timer.Remaining is { } left ? "timer:" + (DateTimeOffset.UtcNow + left).ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture) : null;

    private static ToolCall Call(string tool, string args) => new(tool, JsonDocument.Parse(args).RootElement.Clone());

    private ActionEntry Append(string tool, ToolCall call, ActSource source, string? why, ActionOutcome outcome, string? undo, string? summary = null)
    {
        var e = _log.Append(tool, summary ?? ToolTemplates.Done(call), source, why, outcome, undo);
        if (outcome is ActionOutcome.Done or ActionOutcome.AskedYes && _doneDay == DateOnly.FromDateTime(DateTime.Now)) _doneToday++;
        return e;
    }

    private DateOnly _doneDay;
    private int _doneToday;

    private static string? Clip(string? s, int max) => s is null ? null : s.Length <= max ? s.Trim() : s[..max].Trim() + "…";

    private void CardOpenChanged(bool open)
    {
        if (open) return;
        // 0.15.0 (owner: «mind: cancel (card closed)» ×4): a closed card — Esc, a click away, or a game or move that
        // closes it — no longer stops her reply: it goes on in her bubble (ReplyRoute). A new line still replaces it.
        if (_chatTurn is not null && !ReplyRoute.CardCloseCancels) Log.Write("mind: card closed, reply goes on in her bubble");
        if (_todayFactShown) { _todayFactDay = DateOnly.FromDateTime(DateTime.Now); _todayFactShown = false; }
    }

    /// <summary>The once-a-day fact, only with her brain there (it is about what her brain did). The count is read from
    /// the box once a day and kept up to date by her own appends, never on every redraw.</summary>
    private HeaderFact? TodayFact()
    {
        if (!MindReady()) return null;
        var today = DateOnly.FromDateTime(DateTime.Now);
        if (_todayFactDay == today && !_todayFactShown) return null;
        if (_doneDay != today) { _doneDay = today; _doneToday = ActionLogView.DoneToday(_log, DateTimeOffset.Now); }
        int n = _doneToday;
        if (n == 0) return null;
        _todayFactShown = true;
        return new HeaderFact("today", ActionLogView.DoneLine(n), "settings");
    }

    // ---- what the Mind says ----

    private void OnMind(MindMsg m)
    {
        // 0.21 review I4: a link turn's words land in «تجربة Claude 🔗», and 1ج: his own in the conversation he asked in,
        // whatever his window shows now.
        var conv = m.Id is not { } id ? null : _linkTurns.Contains(id) ? Sahar.Core.Chat.ChatStore.LinkId : _turnConv.GetValueOrDefault(id);
        if (conv is not null && Chat is { } hub) hub.In(conv, () => OnMindNow(m));
        else OnMindNow(m);
    }

    private void OnMindNow(MindMsg m)
    {
        switch (m.T)
        {
            case "state" when m.Id is not null && m.Id == _chatTurn && FromWindow(m.Id):
                Chat?.Thinking(m.Phase == "thinking");
                break;
            case "partial" when m.Id is not null && m.Id == _chatTurn && FromWindow(m.Id) && m.Text is { } windowPartial:
                ThinkingFace(false);
                Chat?.Partial(windowPartial.Length == 0 ? "" : Address.For(Address.You, ChatWords(windowPartial)));
                break;
            case "say" when m.Final == false && m.Kind == "note" && m.Id is not null && m.Id == _chatTurn && FromWindow(m.Id):
                // 0.17: «خلّصت طلبات الأونلاين لليوم» before her local answer (0.20: or «لحظة، عم حضّر الرسمة…» while she
                // waits for Pollinations): a line of its own; the turn goes on.
                Chat?.Said(To(m.Id, ChatWords(m.Text ?? "")), brain: "local");
                Chat?.Thinking(true);
                Log.Write("mind: a note before her answer (told)");
                break;
            case "state" when m.Id is not null && m.Id == _chatTurn:
                if (m.Phase == "thinking") Menu.MindThinking(true);
                else if (m.Phase == "idle") Menu.MindThinking(false);   // review X1: «عم فكّر…» always ends
                break;
            case "partial" when m.Id is not null && m.Id == _chatTurn && m.Text is { } partial:
                var words = Words(partial);
                if (ReplyRoute.Where(Menu.IsOpen, MenuCard.FitsHeader(words)) == ReplyPlace.Header) Menu.MindStream(words);
                else if (!Menu.IsOpen)
                {
                    // 0.15.0: the card closed, her words go on in her bubble — short ones only, never for a turn that acts,
                    // and not after he clicked it away (review I2).
                    _bubble ??= new BubbleStream();
                    bool first = !_bubble.Shown;
                    if (_bubble.Partial(words, _acting.Contains(m.Id), BubbleDismissed()) is { } shown)
                    {
                        if (first) _bubbleClicks = Speech.Clicks;
                        Speech.Say(Address.For(Address.You, shown));
                    }
                }
                break;
            case "call":
                HandleCall(m);
                break;
            case "browse":   // 0.32.1: the Mind's find asks her window or his Chrome
                Browse(m);
                break;
            case "find-card":   // 0.32.1: the checked answer as a card
                FindCardIn(m);
                break;
            case "tool-out" when m.Id is { } outId:
                ToolOut(outId, m);
                break;
            case "say":
                Said(m);
                break;
            case "error" when m.Id is not null:
                Log.Write($"mind: turn error {m.Error}");
                var dug = _dig?.Id == m.Id ? _dig : null;
                FindGone(m.Id, m.Error);   // 0.32.1: a find's error ends it (its cancel: «stopped»)
                if (m.Id == _outsideTurn)
                {
                    if (m.Error != "timeout") OutsideEnd(m.Error is "cancelled" or "busy" ? Sahar.Core.Mind.Reach.OutsideDoor.Busy : ChatReply.KnownError(m.Error) ?? Sahar.Core.Mind.Reach.OutsideDoor.Late);
                    break;
                }
                if (dug is { } lost && ChatReply.ForError(m.Error) is { } digLine)   // 1ب: «ادخلي أعمق» never just disappears
                {
                    if (lost.Window) Chat?.Said(To(m.Id, digLine)); else Speech.Say(To(m.Id, digLine));
                }
                if (m.Id == _chatTurn) EndWork(cancelled: m.Error is not ("model-missing" or "load-failed" or "oom" or "busy"));
                if (m.Id == _chatTurn && FromWindow(m.Id))
                {
                    if (ChatReply.ForError(m.Error) is { } errLine) Chat?.Said(To(m.Id, errLine));
                    if (m.Error != "timeout") LinkEnded(m.Id, ChatReply.KnownError(m.Error) ?? "error: " + (m.Error ?? "failed"), "error");
                    if (m.Error != "timeout") { EndWindowTurn(m.Id); _chatTurn = null; }   // review I3: a timeout's line follows
                }
                else if (m.Id == _chatTurn)
                {
                    Menu.MindThinking(false);
                    if (ChatReply.ForError(m.Error) is { } errLine)
                    {
                        var learning = Address.For(Address.You, errLine);
                        if (Menu.IsOpen) Menu.SetReply(learning); else Speech.Say(learning);   // review (a): the card may be closed
                    }
                    if (m.Error != "timeout") _chatTurn = null;   // a timeout's line follows
                }
                if (m.Error != "timeout") { _turns.Remove(m.Id); Forget(m.Id); LinkGone(m.Id); }
                break;
            case "draft" when m.Id is not null && m.Id == _chatTurn:   // stream B shows it («بصوتك» + copy)
                EndWork();   // 1ج: the draft ends its turn like any answer
                _turns.Remove(m.Id);
                _chatTurn = null;
                if (m.Id == _windowTurn) _windowTurn = null;   // the draft card ends «عم تكتب…» itself
                Forget(m.Id);
                LinkGone(m.Id);
                Menu.MindThinking(false);
                break;
            case "propose":
                Log.Write($"mind: proposal ({m.Kind})");
                break;
            case "online-back":
                OnlineBack();
                break;
            case "outside" or "reach-status":   // 0.30
                OnReach(m);
                break;
        }
    }

    /// <summary>Her words as he reads them: Arabic-Indic digits in Arabic (her Digits rule); the gender agreement is
    /// applied where they are drawn.</summary>
    private string Words(string text) => Settings().Language == UiLanguage.English ? text : Digits.Shown(text);

    /// <summary>0.17 review I4: in the chat window her digits stay as written in code, links and Latin words (range(10),
    /// v1.2, gpt-4o); prose numbers still read Arabic.</summary>
    private string ChatWords(string text) => Settings().Language == UiLanguage.English ? text : Digits.ForChat(text);

    private void Said(MindMsg m)
    {
        var id = m.Id ?? "";
        _turns.TryGetValue(id, out var turn);
        if (turn.Kind == "find") FindGone(id, m.Error ?? Sahar.Core.Find.FindCode.Ok);   // 0.32.1: her last line ends the find (the window's road too)
        var text = Words(m.Text ?? "");
        if (m.Mood == "distress") { _pausedUntil = DateTimeOffset.Now.AddHours(24); SavePause(); }   // spec §7.4: no initiative for a day, across restarts
        if (m.Mood == "distress" && !_linkTurns.Contains(id)) Feel("his.distress");   // 0.22 heart §7.5: her negatives drop, tenderness rises
        if (turn.Kind == "initiative")
        {
            _turns.Remove(id);
            if (text.Trim().Length == 0) { Log.Write("mind: initiative, nothing to say"); return; }
            var gate = _gate.Check(GateInputs());
            if (!gate.Open) { _lastGate = gate.ClosedBy ?? "closed"; Log.Write($"mind: initiative line dropped ({_lastGate})"); return; }   // the moment passed
            if (_schedule.Repeats(text, DateTimeOffset.Now)) { Log.Write("mind: initiative line dropped (repeat)"); return; }   // a topic she raised lately
            _schedule.Spoke(DateTimeOffset.Now, text, Settings().MindInitiative);
            _lastLine = DateTimeOffset.Now;
            _awaitingAnswerSince = _lastLine;
            _linesToday++;
            Log.Write($"mind: initiative line ({text.Length} chars)");
            Speech.Say(text, comment: true);
            SpeakOwn(text);   // 0.23 §10.2: aloud too, unless hushed, fullscreen, a video, a call, quiet hours or the adhan
            OwnDecisions.Add(_log, "line", text);   // 0.31
            return;
        }
        if (id == _outsideTurn) { if (m.Final != false) OutsideEnd(Address.For(Address.You, ChatWords(m.Text ?? ""))); return; }   // 0.30: back to his phone, never drawn here
        // Review I4a: her line asks «بدك ابحث بكرومك؟» (a blocked search of hers): his next line may answer it.
        var asked = turn.Kind == "find" ? ChromeAsked(id, m.Text) : null;
        if (_dig is { } dig && dig.Id == id)
        {
            // Review I6: the «ادخلي أعمق» answer, beside whatever he said since («بقلّك بس خلّص»).
            _chromeOffer = asked ?? _chromeOffer;
            _turns.Remove(id);
            Forget(id);
            var digLine = dig.Window ? ChatWords(m.Text ?? "") : Words(m.Text ?? "");
            Log.Write($"mind: dig said ({digLine.Length} chars)");
            if (digLine.Length == 0) return;
            if (dig.Window) Chat?.Said(To(id, digLine), brain: m.Brain == "online" ? "online" : "local");
            else Speech.Say(To(id, digLine));
            return;
        }
        _ran.Remove(id, out var ran);
        if (id == _chatTurn) EndWork();
        if (id != _chatTurn) { _turns.Remove(id); Forget(id); LinkGone(id); Log.Write("mind: said dropped (late)"); return; }   // a replaced turn's late words
        _chatTurn = null;
        _turns.Remove(id);
        if (asked is not null) _chromeOffer = asked;
        if (FromWindow(id))
        {
            _windowTurn = null;
            text = ChatWords(m.Text ?? "");
            if (text.Length == 0) { Chat?.Thinking(false); LinkEnded(id, "-", m.Brain); LinkGone(id); Log.Write("mind: said dropped (empty)"); return; }
            Log.Write($"mind: said to the chat ({text.Length} chars, {(m.Brain == "online" ? "online" : "local")})");
            var said = To(id, text);
            Chat?.Said(said, brain: m.Brain == "online" ? "online" : "local");
            LinkEnded(id, said, m.Brain == "online" ? "online" : "local");
            LinkGone(id);
            return;
        }
        Menu.MindThinking(false);
        if (text.Length == 0) { Forget(id); Log.Write("mind: said dropped (empty)"); return; }
        if (id == _written && Chat is { } written)   // not said aloud: her bubble would lose it in seconds
        {
            var kept = To(id, ChatWords(m.Text ?? ""));
            Forget(id);
            written.Said(kept, brain: "local");
            return;
        }
        // 0.15.0: the card closed meanwhile (a game or a move closes it): a long reply becomes the short line of what ran.
        var line = ReplyRoute.Final(text, ran is null ? null : Words(ran), Menu.IsOpen);
        var place = ReplyRoute.Where(Menu.IsOpen, MenuCard.FitsHeader(line));
        bool dismissed = BubbleDismissed();
        Forget(id);
        Log.Write($"mind: said ({line.Length} chars, {(place == ReplyPlace.Header ? "card" : Menu.IsOpen ? "bubble" : "bubble, card closed")}{(line != text ? ", confirmation" : "")}{(place == ReplyPlace.Bubble && dismissed ? ", he clicked it away" : "")})");
        if (place == ReplyPlace.Header) Menu.SetReply(line);
        else if (new BubbleStream().Final(line, dismissed) is { } shown) Speech.Say(Address.For(Address.You, shown));
    }

    /// <summary>0.26 (spec §4.7): the net is back — «رجع النت ✨» in her bubble when her moment allows; otherwise it is
    /// dropped (the next answer coming from online says it anyway).</summary>
    private void OnlineBack()
    {
        var gate = _gate.Check(GateInputs());
        if (!gate.Open) { Log.Write($"mind: back online, line dropped ({gate.ClosedBy ?? "closed"})"); return; }
        Log.Write("mind: back online, said");
        Speech.Say(Words(Sahar.Core.Mind.Online.OnlineTurn.BackLine), comment: true);
    }

    /// <summary>Review I2: he clicked this turn's bubble away since it first drew there.</summary>
    private bool BubbleDismissed() => _bubble is { Shown: true } && Speech.Clicks != _bubbleClicks;

    /// <summary>A chat turn ended (said, error, replaced): its per-turn state goes (review g).</summary>
    private void Forget(string id)
    {
        _ran.Remove(id);
        _acting.Remove(id);
        _tainted.Remove(id);
        _flagged.Remove(id);
        _links.Remove(id);
        _turnConv.Remove(id);
        FindGone(id);   // 0.32.1
        TurnGone(id);   // 2ب: its asks are dropped (moments) or go to the box (waits)
        if (id == _chatTurn || _chatTurn is null) _bubble = null;
    }

    private Sahar.Core.Security.SecurityTally? _securityTally;

    /// <summary>2هـ-1: a call in a turn whose outside text was flagged had to ask him (or was refused): one more on the day's
    /// count. Numbers only; a tally that fails never breaks the guard path.</summary>
    private void CountAsked()
    {
        try { Tally().Asked(); }
        catch (Exception e) { Log.Write($"security: tally not counted ({e.GetType().Name})"); }
    }

    private Sahar.Core.Security.SecurityTally Tally() => _securityTally ??= new(new SecretBox(MindPaths.Jobs, KeyWrap.Default), () => DateTimeOffset.Now);

    /// <summary>2هـ-1 <c>security.week</c>: the week's one line; a tally that cannot be read (or throws) says so.</summary>
    internal string SecurityWeekLine()
    {
        IReadOnlyList<Sahar.Core.Security.SecurityDay>? days = null;
        try { days = Tally().Days(); }
        catch (Exception e) { Log.Write($"security: tally unreadable ({e.GetType().Name})"); }
        return Sahar.Core.Security.SecurityWeek.Answer(days, DateOnly.FromDateTime(DateTime.Now));
    }

    // ---- calls: the engine validates and decides (spec §3.7) ----

    private void HandleCall(MindMsg m)
    {
        var id = m.Id ?? "";
        int n = m.Call ?? 0;
        // not ours, a draft (words only), or a find (0.32.1: page text is read with no tools)
        if (!_turns.TryGetValue(id, out var turn) || Guard.TurnRefuses(turn.Kind)) { Reply(id, n, false, "refused", ToolTemplates.Failed); return; }
        if (id == _chatTurn) _acting.Add(id);
        ToolCall call;
        try { call = new ToolCall(m.Tool ?? "", JsonDocument.Parse(m.Data ?? "{}").RootElement.Clone(), m.Why); }
        catch (JsonException) { Reply(id, n, false, "invalid", ToolTemplates.BadOutput); return; }
        if (call.Tool is FindTools.Find or FindTools.Open) { FromBrain(id, n, call, turn.Kind); return; }
        var source = turn.Source;
        bool link = _linkTurns.Contains(id);
        bool tainted = _tainted.Contains(id);
        var ctx = Context(turn.Kind);
        // 2أ: the guard's steps live in Core (Guard.Check), same order, same strings; the engine hands in what it reads.
        var g = Guard.Check(_registry, _policy, call, new GuardInput(
            turn.Kind, source, tainted, link, turn.Line, ctx, _tools.HisTimerRunning,
            MusicPauseForCall: ctx.CallStarting && call.Tool == "music.control" && EngineTools.Str(call, "op") == "pause",
            GateClosedBy: () => _gate.Check(GateInputs()) is { Open: false } closed ? closed.ClosedBy ?? "" : null,
            LinkFromHim: url => Sahar.Core.Mind.Hands.HandsRules.FromHim(url, _links.GetValueOrDefault(id) ?? [], tainted)) { LocalOnly = Settings().MindLocalOnly });
        if (g.Error is { } error)
        {
            Log.Write($"mind: call refused ({g.Check})");
            Reply(id, n, false, error, ToolTemplates.BadOutput);
            return;
        }
        var spec = g.Spec!;
        ctx = ctx with { Tainted = tainted, Line = link ? null : turn.Line };
        var d = new AutonomyDecision(g.Verdict, g.Reason, g.PointTo);
        if (d.Verdict is Verdict.Ask or Verdict.Refuse && _flagged.Contains(id)) CountAsked();
        var why = source == ActSource.User ? turn.Line : Clip(call.Why, 80);
        if (link) _linkTool.Add(id);
        void Rec(ActionOutcome how, string? summary = null)
        {
            if (!link) Append(call.Tool, call, source, why, how, null, summary);   // 0.21 review M3: Claude's are not his
        }
        Log.Write($"mind: call {LogName(call.Tool)} {d.Verdict.ToString().ToLowerInvariant()}{(d.Reason is { } r ? $" ({r})" : "")}");
        if (spec.MindSide && d.Verdict != Verdict.Refuse)
        {
            // 0.19: an MCP or media tool runs in the Mind: the engine's yes is an answer{yes}; his «لا» a refusal.
            void Go(ActionOutcome how)
            {
                Rec(how);
                SendMind(new MindMsg { T = "answer", Id = id, Call = n, Yes = true, Brain = ToolGrants.Leave(spec, how) });   // 25/12: his leave for an online research goes with his yes only
            }
            if (d.Verdict == Verdict.Act) { Go(ActionOutcome.Done); return; }
            var ask = ToolTemplates.Ask(spec, call);   // 0.19 review: the question shows what goes to the tool
            bool remember = ToolGrants.Remember(spec, link, ctx.Tainted);   // 0.27: a picture or a clip asks him once
            var shown = remember ? ask + "\n" + ToolTemplates.AskOnce : ask;
            var mindAsk = OpenApproval(id, call, spec, turn, link, tainted, shown);   // 2ب: always a moment (it runs in the Mind)
            var (mindAnswer, mindTimedOut) = Answered(mindAsk, id, n, yes => Safe(() =>
            {
                if (yes)
                {
                    Go(ActionOutcome.AskedYes);
                    if (mindAsk is not null) _approvals.Settle(mindAsk.Id, ApprovalState.Done);   // the engine's part ran: the yes went to the Mind
                    if (remember) SendMind(new MindMsg { T = "tools", Op = "media-grant", Model = spec.Name == MediaTools.Image.Name ? "image" : "voice", Text = "always" });
                }
                else
                {
                    Rec(ActionOutcome.AskedNo, "سألتك: " + ask);
                    if (id == _chatTurn) _work.Ran(false, false);
                    Reply(id, n, false, "asked-no", ToolTemplates.AskedNo);
                }
            }));
            _ask.Ask(shown, mindAnswer, link, mindAsk?.Id, mindTimedOut, whole: spec.AsksOnline);
            return;
        }
        switch (d.Verdict)
        {
            case Verdict.Act:
                Run(id, n, call, source, why, ActionOutcome.Done, link);
                break;
            case Verdict.Ask:
                if (source == ActSource.Self) _selfAsks.Add(DateTimeOffset.Now);
                var question = d.Reason == "his-timer"
                    ? (call.Tool == "timer.start" ? "بغيّر مؤقتك؟ (" + ToolTemplates.Done(call) + ")" : "بوقّف مؤقتك؟")
                    : ToolTemplates.Question(call);
                var asked = OpenApproval(id, call, spec, turn, link, tainted, question);
                var (answer, timedOut) = Answered(asked, id, n, yes => Safe(() =>
                {
                    if (yes) Run(id, n, call, source, why, ActionOutcome.AskedYes, link, asked?.Id);
                    else
                    {
                        Rec(ActionOutcome.AskedNo, "سألتك: " + question);
                        if (d.Reason == "trust-ask" && Trust.KindOf(call) is { } kind) _trustAsked.No(kind, DateTimeOffset.Now);   // 0.31
                        if (id == _chatTurn) _work.Ran(false, false);
                        Reply(id, n, false, "asked-no", ToolTemplates.AskedNo);
                    }
                }));
                _ask.Ask(question, answer, link, asked?.Id, timedOut, asked?.Kind == ApprovalKind.Wait);
                break;
            default:
                var line = d.PointTo ?? ToolTemplates.Failed;
                Rec(ActionOutcome.Refused, (source == ActSource.User ? "ما عملتها: " : "ما عملتها لحالي: ") + ToolTemplates.Done(call));
                Reply(id, n, false, "refused", line);
                break;
        }
    }

    private void Run(string id, int n, ToolCall call, ActSource source, string? why, ActionOutcome done, bool link = false, string? approval = null)
    {
        if (_tools.Get(call.Tool) is not { } tool) { Ran(approval, ToolOutcome.Fail("unavailable", ToolTemplates.Unavailable)); Reply(id, n, false, "unavailable", ToolTemplates.Unavailable); return; }
        _tools.Source = source;
        if (id == _chatTurn) WorkFace(_work.Call(call.Tool));   // 0.23: what she does now shows on her face
        tool.RunAsync(call).ContinueWith(t => Ui.TryEnqueue(() => Safe(() =>
        {
            var o = t.IsCompletedSuccessfully ? t.Result : ToolOutcome.Fail("failed", ToolTemplates.Failed);
            if (id == _chatTurn && _work.Ran(o.Ok, tool.Spec.ReadOnly) is { } back && _workShown) WorkFace(back);
            if (o.Ok && Sahar.Core.Mind.Hands.HandsCatalog.ReadsUntrusted(call.Tool)) _tainted.Add(id);   // his files' names, his clipboard: untrusted
            if (o.Ok && id == _voiceTurn && EyesWords.StaysWritten(call.Tool)) _written = id;
            Log.Write($"mind: ran {LogName(call.Tool)} {(o.Ok ? "ok" : o.Error ?? "failed")}");
            if (!tool.Spec.ReadOnly && !link)
                Append(call.Tool, call, source, why, o.Ok ? done : ActionOutcome.Failed, o.UndoToken,
                    done == ActionOutcome.AskedYes ? o.Summary : o.Ok ? o.Summary : "ما زبطت: " + ToolTemplates.Done(call));
            if (o.Ok && !tool.Spec.ReadOnly && id == _chatTurn) _ran[id] = o.Summary;   // her short line if the card closes
            if (!tool.Spec.ReadOnly) Feel(o.Ok ? "task.done" : "task.failed");   // 0.22 heart: a task of hers worked or not
            Ran(approval, o);   // 2ب: Approved → Done or Failed
            Reply(id, n, o.Ok, o.Error, o.Summary, o.Data);
        })), TaskScheduler.Default);
    }

    /// <summary>0.19: what a Mind-side tool returned, shown in the chat window as the tool's (a text card, her picture,
    /// her voice clip); text marks the turn tainted. Logged: the tool name, the kind and ok/code only.</summary>
    private void ToolOut(string id, MindMsg m)
    {
        var tool = m.Tool ?? "";
        var kind = m.Kind ?? "none";
        if (kind == "text" && m.Text is { Length: > 0 }) _tainted.Add(id);
        Log.Write($"mind: tool-out {LogName(tool)} {kind} {(m.Ok == true ? "ok" : m.Error ?? "failed")}");
        // 0.22 heart; 0.27: research only started (curiosity) — its end has its own events (MindEngine.Jobs.cs)
        if (tool == ResearchTool.Name) { if (m.Ok == true) Feel(Sahar.Core.Jobs.JobWatch.Start); }
        else Feel(m.Ok == true ? "task.done" : "task.failed");
        if (Chat is not { } chat) return;
        if (kind == "text" && m.Text is { Length: > 0 } text) chat.Card(Sahar.Core.Chat.ChatLine.Tool, tool, text);
        else if (m.Ok == true && m.Data is { } file && MediaTools.IsMediaFile(file))
            chat.Card(kind == "voice" ? Sahar.Core.Chat.ChatLine.Voice : Sahar.Core.Chat.ChatLine.Image, tool, file);
    }

    /// <summary>«افتح المجلد»: Pictures\Sahar in Explorer.</summary>
    private static void OpenPictures()
    {
        var dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyPictures), "Sahar");
        Directory.CreateDirectory(dir);
        var explorer = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");   // never one found on PATH
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(explorer) { ArgumentList = { dir }, UseShellExecute = false });
        Log.Write("mind: pictures folder opened");
    }

    /// <summary>0.19 review: an MCP tool as her log names it — the server's index, never its slug (his server's name).</summary>
    private string LogName(string tool) => McpSchema.LogName(tool, _toolbox?.Servers.Select(s => s.Slug).ToList() ?? []);

    /// <summary>0.19: her tools (the Mind's tools-status): the engine validates and decides MCP and media calls too.</summary>
    partial void ToolsSeen(ToolsInfo info)
    {
        if (_tools is null) return;   // before the chat side is attached
        _registry = MindParts.ToolRegistry([.. _tools.Announced(), .. info.Announced.Where(t => t.MindSide)]);
        Log.Write($"mind: {_registry.Announced.Count} tools ({info.Announced.Count} of hers)");
    }

    private void Reply(string id, int n, bool ok, string? error, string text, string? data = null) =>
        SendMind(new MindMsg { T = "tool-result", Id = id, Call = n, Ok = ok, Error = ok ? null : error ?? "failed", Text = text, Data = data });

    private readonly Sahar.Core.Mind.Autonomy.TrustAsked _trustAsked = new();

    /// <summary>The state the policy reads (spec §3.7 ctx), from her senses.</summary>
    private AutonomyContext Context(string kind)
    {
        var now = DateTimeOffset.Now;
        _selfAsks.RemoveAll(t => now - t > TimeSpan.FromHours(1));
        var (_, onBattery, percent) = Battery();
        return new AutonomyContext(
            Away: Idle.Away, Locked: false, Fullscreen: Director.Where != Sahar.Core.Brain.FullscreenWhere.None, CameraMic: CameraMic.InUse,
            AdhanQuiet: Director.Adhan, Typing: SinceKeyboard() < TimeSpan.FromSeconds(InitiativeGate.TypingSeconds), MenuOpen: Menu.IsOpen,
            OnBattery: onBattery, BatteryPercent: percent, SelfActionsOn: Settings().MindSelfActions, Trust: k => Sahar.Core.Mind.Autonomy.Trust.Of(Settings(), k),
            SaidNo: k => _trustAsked.SaidNo(k, now),
            ForConfirmedGoalOrRoutine: kind == "routine", CallStarting: CameraMic.InUse && now - _cameraSince < TimeSpan.FromSeconds(30),
            SelfAsksThisHour: _selfAsks.Count);
    }

    /// <summary>The battery (no battery = a desktop on mains: never "on battery").</summary>
    private static unsafe (bool Has, bool OnBattery, int Percent) Battery()
    {
        SYSTEM_POWER_STATUS s;
        if (Native.GetSystemPowerStatus(&s) == 0 || (s.BatteryFlag & 128) != 0 || s.BatteryLifePercent == 255) return (false, false, 100);
        return (true, s.ACLineStatus != 1, s.BatteryLifePercent);
    }

    // ---- the moment (spec §3.9) and initiative (§3.8) ----

    private Situation Moment(bool initiative = false)
    {
        var (has, onBattery, percent) = Battery();
        var claude = ActivityTools?.ClaudeStatus();
        var inputs = new SituationInputs(DateTimeOffset.Now)
        {
            NextPrayer = Prayer.Next(), TimerLeft = Timer.Remaining, Hushed = Dnd.On, MusicPlaying = Media.MusicPlaying,
            ClaudeWorking = claude?.Working ?? 0, ClaudeWaiting = claude?.Waiting ?? 0, Weather = ActivityTools?.WeatherNow(),
            BatteryPercent = percent, Charging = !onBattery, HasBattery = has,
            // 0.22 heart §6: her heart in one line, and (for her own line) the topic her heart proposes.
            Feelings = Heart?.View().Feelings ?? "هادية",
            Topic = initiative ? InitiativeTopic() : null,
            HerLinesToday = LinesToday(),
            DiaryNotesToday = DiaryNotesToday(),   // 0.26.1 (#3): the count only
            Seen = initiative ? SightSeen() : null,   // 0.24: what her eyes saw, for her own (local) line only
        };
        return SituationRules.From(inputs, Settings());
    }

    /// <summary>0.26.1 (#3): how many notes she wrote in her diary today — the journal's count, nothing of its text; 0 if it will not open.</summary>
    private static int DiaryNotesToday()
    {
        // 0.27: mind-eval (a temp home only) asks her real brain with a diary written today, as on his laptop.
        if (Environment.GetEnvironmentVariable("SAHAR_MIND_HOME") is { Length: > 0 } && int.TryParse(Environment.GetEnvironmentVariable("SAHAR_EVAL_DIARY"), out var n)) return n;
        try { return JournalStore.Open(MindPaths.Life, KeyWrap.Default).NoteCount(DateOnly.FromDateTime(DateTime.Now)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or MindStoreException) { return 0; }
    }

    /// <summary>0.26 bug 16: a reason to speak — her heart's topic, an idea from her journal, or her eyes seeing him stuck.</summary>
    private bool InitiativeReason() => Heart?.HasTopic == true || _ideas.Any(DateTimeOffset.Now) || _sight.Stuck;

    /// <summary>Her own line's topic: her heart's first (spent once taken), else an idea from her journal (used once).</summary>
    private string? InitiativeTopic()
    {
        if (Heart?.TakeTopic() is { } topic) return Sahar.Core.Heart.HeartView.TopicWords(topic, Settings().UserGender == Gender.Female);
        return _ideas.Take(DateTimeOffset.Now) is { } idea ? "فكرة خطرتلك من دفترك: " + idea : null;
    }

    private int LinesToday()
    {
        var today = DateOnly.FromDateTime(DateTime.Now);
        if (_linesDay != today) { _linesDay = today; _linesToday = 0; }
        return _linesToday;
    }

    private InitiativeInputs GateInputs()
    {
        var now = DateTimeOffset.Now;
        if (_awaitingAnswerSince is { } since && now - since > TimeSpan.FromMinutes(10)) { _awaitingAnswerSince = null; _dismissed++; }   // no answer: a dismissal
        var s = Settings();
        var (_, onBattery, percent) = Battery();
        var key = Director.CurrentKey;
        double typing = SinceKeyboard() is var k && k == TimeSpan.MaxValue ? double.MaxValue : k.TotalSeconds;
        return new InitiativeInputs(now, s.MindInitiative, Idle.Away, false, typing,
            Busy: Timer.Running || _chatTurn is not null || _ask.Where is not null,
            Fullscreen: Director.Where != Sahar.Core.Brain.FullscreenWhere.None, CameraMic: CameraMic.InUse, Dnd: Dnd.On, QuranPlaying: Quran.Playing,
            AdhanQuiet: Director.Adhan, QuietHours: QuietNow(s, now), MenuOpen: Menu.IsOpen, Hidden: Director.Hidden, GameOrShowRunning: Games.Running,
            ClaudeWaiting: key == "claude-permission", TimerDoneShowing: key == "timer-done",
            MinutesToPrayer: Prayer.Next() is { } p ? p.Left.TotalMinutes : null, MinutesSincePrayer: null,
            LastLine: _lastLine, DismissedInARow: _dismissed, LinesToday: LinesToday(), OnAc: !onBattery, BatteryPercent: percent, PausedUntil: _pausedUntil);
    }

    private static bool QuietNow(SaharSettings s, DateTimeOffset now)
    {
        if (s.QuietFrom is not { } from || s.QuietTo is not { } to) return false;
        var t = TimeOnly.FromDateTime(now.LocalDateTime);
        return from <= to ? t >= from && t < to : t >= from || t < to;
    }

    /// <summary>Each minute: if the gate opens and her brain is there, she may say something (often nothing).</summary>
    private string Initiative(bool force)
    {
        if (!force && !MindReady()) return _lastGate = "no-mind";   // nothing to ask without her brain
        var level = Settings().MindInitiative;
        // 0.26 bug 16: she asks her brain only with a reason (her heart's topic, an idea from her journal, him stuck).
        if (!force && !_schedule.MayCheck(DateTimeOffset.Now, level, InitiativeReason())) return _lastGate = "schedule";   // 0.15.0: not every minute
        var v = _gate.Check(GateInputs());
        _lastGate = v.Open ? "open" : v.ClosedBy ?? "closed";
        if (!v.Open && !force) return _lastGate;
        if (!MindReady()) return _lastGate = "no-mind";
        var id = "i" + (++_turnSeq).ToString(CultureInfo.InvariantCulture);
        if (!SendMind(new MindMsg { T = "turn", Id = id, Source = "initiative", Situation = Moment(initiative: true) })) return _lastGate = "no-mind";
        _turns[id] = (ActSource.Self, null, "initiative");
        _schedule.Asked(DateTimeOffset.Now, level);
        Log.Write($"mind: turn initiative (next check {_schedule.NextCheck:HH:mm})");
        return _lastGate;
    }

    /// <summary>Claude Code asks for permission: she only tells him (0.13 notify-only); «شو عملت اليوم» says so.</summary>
    private void ClaudeAsking()
    {
        if (Director.CurrentKey != "claude-permission") return;
        _log.Append("claude.permission", "Claude بدّه إذنك", ActSource.Self, null, ActionOutcome.Refused, null);
        Log.Write("mind: claude permission (notified only)");
    }

    // ---- the distress pause, kept across restarts (spec §7.4) ----

    private const string PauseFile = "autonomy-pause";

    private DateTimeOffset? LoadPause()
    {
        try
        {
            var b = _box.Read(PauseFile);
            if (b is { Length: > 0 } && long.TryParse(Encoding.UTF8.GetString(b), NumberStyles.Integer, CultureInfo.InvariantCulture, out long ms))
            {
                var until = DateTimeOffset.FromUnixTimeMilliseconds(ms);
                return until > DateTimeOffset.Now ? until : null;
            }
        }
        catch (Exception e) { Log.Write($"chat: pause unreadable ({e.GetType().Name})"); }
        return null;
    }

    private void SavePause()
    {
        try { _box.Write(PauseFile, Encoding.UTF8.GetBytes((_pausedUntil ?? DateTimeOffset.MinValue).ToUnixTimeMilliseconds().ToString(CultureInfo.InvariantCulture))); }
        catch (Exception e) { Log.Write($"mind: pause not kept ({e.GetType().Name})"); }
    }

    // ---- «شو عملت اليوم» for the settings app (production) ----

    private void RegisterLogCommands()
    {
        Pipe.Register("mind-log", r =>
        {
            var day = r.Args?.TryGetValue("day", out var d) == true ? d : "today";
            var json = ActionLogView.Json(ActionLogView.Pick(_log, day, DateTimeOffset.Now),
                e => e.UndoToken is { } t && _tools.Get(e.Tool) is { } tool && tool.CanUndo(t));
            return new PipeReply(true, "json64=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(json)));
        });
        Pipe.Register("mind-undo", r =>
        {
            bool ok = r.Args?.TryGetValue("id", out var id) == true && _log.Undo(id);
            Log.Write(ok ? "mind: undone" : "mind: undo too late");
            return new PipeReply(true, ok ? "ok=true" : "ok=false");
        });
        Pipe.Register("mind-feedback", r =>
        {
            if (r.Args?.TryGetValue("id", out var id) != true || r.Args?.TryGetValue("value", out var v) != true
                || !int.TryParse(v, NumberStyles.Integer, CultureInfo.InvariantCulture, out int value)) return new PipeReply(false, "bad feedback");
            _log.Feedback(id!, value);
            return new PipeReply(true, "ok=true");
        });
    }

    // ---- test mode: the UI stage plays the Mind's lines ----

    private static string Brief(MindMsg m) =>
        $"{m.T}:{m.Id}:{m.Source ?? ""}:{m.Call?.ToString(CultureInfo.InvariantCulture) ?? ""}:{(m.Ok is { } ok ? (ok ? "ok" : "no") : "")}:{m.Error ?? ""}";

    private void RegisterTestCommands()
    {
        Pipe.Register("mind-test-fake", r =>
        {
            _fake = r.Args?.TryGetValue("on", out var on) != true || on == "true";
            if (r.Args?.TryGetValue("askSeconds", out var a) == true && double.TryParse(a, NumberStyles.Float, CultureInfo.InvariantCulture, out double sec))
                _ask.Timeout = TimeSpan.FromSeconds(sec);
            _sent.Clear();
            return new PipeReply(true, $"fake={(_fake ? "true" : "false")}");
        });
        // One Mind line, base64 (the stage writes it as the Mind would): {"v":1,"t":"call",…}
        Pipe.Register("mind-test-msg", r =>
        {
            var line = r.Args?.TryGetValue("line64", out var b) == true ? Encoding.UTF8.GetString(Convert.FromBase64String(b)) : "";
            if (MindWire.Decode(line) is not { } m) return new PipeReply(false, "bad line");
            Raise(m);
            return new PipeReply(true, AutonomyDescribe());
        });
        Pipe.Register("mind-test-sent", _ => new PipeReply(true, "sent=" + string.Join(';', _sent)));
        Pipe.Register("mind-test-initiative", r => new PipeReply(true, "gate=" + Initiative(force: r.Args?.TryGetValue("force", out var f) == true && f == "true")));
        Pipe.Register("debug-autonomy", _ => new PipeReply(true, AutonomyDescribe()));
    }

    private string AutonomyDescribe()
    {
        var tools = string.Join(',', _registry.Announced.Select(t => t.Name));
        return $"chatTurn={_chatTurn ?? "-"} windowTurn={_windowTurn ?? "-"} ask={_ask.Where ?? "none"} ask64={Convert.ToBase64String(Encoding.UTF8.GetBytes(_ask.Text ?? ""))} " +
            $"{Menu.MindDescribe()} gate={_lastGate} linesToday={LinesToday()} dismissed={_dismissed} logToday={ActionLogView.Pick(_log, "today", DateTimeOffset.Now).Count} " +
            $"timer={(Timer.Running ? "true" : "false")} hush={(Dnd.On ? "true" : "false")} game={(Games.Running ? "true" : "false")} tools={tools}";
    }
}
