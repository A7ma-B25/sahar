using System.Globalization;
using Sahar.Core.Find;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Hands;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Open;
using Sahar.Core.Settings;
using Sahar.Engine.Surfaces;
using Sahar.Engine.Diagnostics;
using Sahar.Engine.Mind.Tools;
using Windows.System;

namespace Sahar.Engine.Mind;

// 0.32.1 E2 «دوّري», the engine half. Only his own line starts a find (Core FindGateRules.Start); _finds is the only proof
// the Mind may use her window, and only within that find's caps (FindGateRules.Serve). Page text never reaches a log.
internal sealed partial class MindEngine
{
    /// <summary>Her window and his Chrome (lane C's browser client, lane D's UiaPage). Null = no window yet: a find is refused.</summary>
    internal IFindWindow? FindWindow { get; set; }

    /// <summary>Her search window quits at once (a forget: its folder must go). Null = no window.</summary>
    internal Func<Task>? BrowserQuit { get; set; }

    /// <summary>Spec §12.1: no daily count, only 2 s between two searches (also for A5's site search).</summary>
    private readonly SearchQuota _searches = new(() => DateTimeOffset.Now);
    private readonly Dictionary<string, (FindUse Use, CancellationTokenSource Cts, long Started)> _finds = [];
    private DispatcherQueueTimer? _findWatch;

    /// <summary>His last find (its turn id and request): «ادخلي أعمق» goes on from it; a forget drops it.</summary>
    private (string Id, FindRequest R)? _lastFind;

    /// <summary>Review I6: the «ادخلي أعمق» dig running beside his chat (not <c>_chatTurn</c>); Window = its answer goes to the chat window.</summary>
    private (string Id, bool Window)? _dig;

    /// <summary>Review I4a: «بدك ابحث بكرومك؟» was asked about this question; his next line answers it (one use, 2 min).</summary>
    private (string Question, DateTimeOffset At)? _chromeOffer;

    /// <summary>Set when his line got her answer at once (no turn): the chat window must not wait for one.</summary>
    private bool _answeredNow;

    /// <summary>His line answers «بدك ابحث بكرومك؟»: a yes searches his Chrome with the same question. Any line ends the
    /// offer. True: the line was taken.</summary>
    private bool ChromeOfferTaken(string text, bool link)
    {
        if (_chromeOffer is not { } offer) return false;
        _chromeOffer = null;
        if (link || FindGateRules.ChromeYes(text, offer, DateTimeOffset.Now) is not { } ask) return false;
        Log.Write("find: chrome after blocked (yes)");
        var code = FindStart(ask, _fromWindowNext, _voiceNext, link: false);
        if (code != FindCode.Ok) { _answeredNow = true; FindTell(FindWords.For(code), _fromWindowNext, _voiceNext); }
        return true;
    }

    /// <summary>The offer when find <paramref name="id"/> ended on «محرك البحث وقّفني. بدك ابحث بكرومك؟» (her own search only).</summary>
    private (string Question, DateTimeOffset At)? ChromeAsked(string id, string? text) =>
        text == FindWords.Blocked && _lastFind is { R.Kind: FindKind.Hers or FindKind.Deeper } lf && lf.Id == id ? (lf.R.Question, DateTimeOffset.Now) : null;

    /// <summary>Her line where he wrote: the chat window, the card, or her bubble (and aloud when he spoke).</summary>
    private void FindTell(string words, bool window, bool voice)
    {
        if (window) Chat?.Said(words);
        else if (Menu.IsOpen) Menu.SetReply(words);
        else Speech.Say(words);
        if (voice) SpeakLine(words);
    }

    internal bool FindRunning => _finds.Count > 0;

    /// <summary>A find came before: «ادخلي أعمق» may follow (FindAsk's afterFind).</summary>
    internal bool AfterFind => _lastFind is not null;

    /// <summary>Hermes research is offered now (the Mind lists its tool): «ابحثيلي» stays with Hermes (FindAsk's hermesOffered).</summary>
    internal bool HermesOffered => _toolbox?.Announced.Any(t => t.Name == ResearchTool.Name) == true;

    /// <summary>Starts his find; returns the start code (FindCode). Not ok: nothing was sent, the caller says why.</summary>
    internal string FindNow(FindRequest r, bool window, bool voice, bool link)
    {
        // «ادخلي أعمق»: the question is his last find's (B3), never the words after it.
        if (r.Kind == FindKind.Deeper && _lastFind is { } last) r = last.R with { Kind = FindKind.Deeper };
        return FindStart(r, window, voice, link);
    }

    /// <summary>Starts <paramref name="r"/> as it is (a card's «ادخلي أعمق» brings its own question).</summary>
    private string FindStart(FindRequest r, bool window, bool voice, bool link)
    {
        var s = Settings();
        var code = FindGateRules.Start(s, r.Kind, link, MindReady(), FindWindow is not null, _searches.Take);
        Log.Write(FindGateRules.StartLine(code, KindName(r.Kind)));
        if (code != FindCode.Ok) return code;
        // Review I6: «ادخلي أعمق» digs beside his chat. Any new find replaces a dig still running (only the last find's card shows).
        bool beside = FindGateRules.Beside(r.Kind);
        if (_dig is { } old) { SendMind(new MindMsg { T = "cancel", Id = old.Id }); _turns.Remove(old.Id); Forget(old.Id); }
        if (!beside && _chatTurn is { } running) { SendMind(new MindMsg { T = "cancel", Id = running }); _turns.Remove(running); Forget(running); EndWindowTurn(running); LinkGone(running); }
        var id = "f" + (++_turnSeq).ToString(CultureInfo.InvariantCulture);
        var msg = new MindMsg
        {
            T = "turn", Op = "find", Id = id, Kind = KindName(r.Kind), Text = r.Question, Source = voice ? "voice" : "chat",
            Window = window ? true : null, Brain = window ? s.MindChatBrain : null,
        };
        if (!SendMind(msg)) return FindCode.NoBrain;
        _finds[id] = (new FindUse(r), new CancellationTokenSource(), Environment.TickCount64);
        _lastFind = (id, r);
        _turns[id] = (ActSource.User, Clip(r.Question, 60), "find");
        if (window) TurnIn(id);
        WatchFind();
        if (beside)
        {
            // Not his chat turn: no «عم فكّر…»; she says she goes on in the background, and her answer comes when it is ready.
            _dig = (id, window);
            FindTell(FindWords.Deeper, window, voice);
            return code;
        }
        _chatTurn = id;
        ThinkingFace(true);
        if (voice) VoiceTurnStarted(id);
        if (window) { _windowTurn = id; Chat?.Thinking(true); }
        else Menu.MindThinking(true);
        return code;
    }

    /// <summary>«وقّفي», his next line, the window's stop, a game or full screen, camera or mic, lock, «محلي فقط», a forget:
    /// the Mind cancels (its «cancelled» ends the turn as any chat turn), the window stops within 2 s.</summary>
    internal void FindStop(string why)
    {
        if (_finds.Count == 0) return;
        Log.Write($"find: stopped ({why})");
        foreach (var (id, f) in _finds.ToList())
        {
            f.Cts.Cancel();
            SendMind(new MindMsg { T = "cancel", Id = id });
        }
        _ = FindWindow?.StopAsync();
    }

    /// <summary>The answer card's taps. Call after AttachChat.</summary>
    internal void AttachFind()
    {
        if (Chat is { } hub) hub.FindAction = click => Ui.TryEnqueue(() => Safe(() => FindTap(click)));
    }

    /// <summary>«انسي كل شي» (lane F's mind-stop): a running find stops and nothing of it stays, not even his last question.</summary>
    partial void FindForget() => FindForgetNow();

    private void FindForgetNow()
    {
        FindStop("forget");
        _ = BrowserQuit?.Invoke();   // a stop only ends a job: the window would keep its folder in use for 2 more minutes
        foreach (var id in _finds.Keys.ToList()) FindGone(id);
        _lastFind = null;
        _chromeOffer = null;
    }

    /// <summary>The Mind's answer card for his last find: into the chat, saved like any answer (owner change 5, Chrome too);
    /// under a Chrome answer, the line that nothing is learned from it.</summary>
    private void FindCardIn(MindMsg m)
    {
        if (m.Id is null || m.Id != _lastFind?.Id || Chat is not { } hub || FindCardView.CardFrom(m.Data) is not { } card) return;
        card = card with { Question = _lastFind?.R.Question ?? "" };   // review M7: the card keeps what «ادخلي أعمق» digs
        hub.FindCard(FindCardView.Head(card, english: Settings().Language == UiLanguage.English), card);
        if (_lastFind?.R.Kind is FindKind.Chrome or FindKind.ThisPage) hub.Said(FindWords.ChromeKept);
    }

    /// <summary>A tap on an answer card. «افتح المصدر»: that card's own checked link, opened as his act (web.open,
    /// ActSource.User). «ادخلي أعمق»: five more minutes on that card's own question.</summary>
    private void FindTap(FindClick click)
    {
        if (click.Action == "open" && click.Url is { } url)
        {
            var host = new Uri(url).Host;
            Open(new Sahar.Core.Open.OpenTarget(Sahar.Core.Open.OpenWhat.Link, url), new OpenPick.Url(url, host), null, line => Chat?.Said(line), System.Diagnostics.Stopwatch.StartNew());
            return;
        }
        if (click.Action != "deeper") return;
        // Only a card from an unreleased 0.32.1 build has no question (ids restart, so his last find is no guide).
        if (FindCardView.DeeperAsk(click.Card) is not { } ask) { Log.Write("find: deeper, card has no question"); return; }
        var code = FindStart(ask, window: true, voice: false, link: false);
        if (code != FindCode.Ok) Chat?.Said(FindWords.For(code));   // already in her words for him: no Address.ToYou
    }

    /// <summary>A find turn ended (answered, failed, replaced): its proof goes, and the log says how it ended
    /// (<paramref name="code"/>: the Mind's code; null or «cancelled» = stopped).</summary>
    private void FindGone(string id, string? code = null)
    {
        if (_dig?.Id == id) _dig = null;
        if (!_finds.Remove(id, out var f)) return;
        Log.Write(FindGateRules.EndLine(code, KindName(f.Use.R.Kind), f.Use, Environment.TickCount64 - f.Started));
        f.Cts.Cancel();
        f.Cts.Dispose();
    }

    /// <summary>The Mind asks her window or his Chrome for this find: served only for a find of his, within its caps.</summary>
    private void Browse(MindMsg m)
    {
        var id = m.Id ?? "";
        int n = m.Call ?? 0;
        var op = m.Op ?? "";
        if (!_finds.TryGetValue(id, out var f) || FindGateRules.Serve(f.Use, op) is not { } next)
        {
            Log.Write($"find: browse refused ({OpName(op)})");
            Reply(id, n, false, FindCode.Refused, "");
            return;
        }
        if (FindWindow is not { } w) { Reply(id, n, false, FindCode.NoWindow, ""); return; }
        // The start took the gap for the first search; each later one waits its own 2 s.
        if (op is "search" or "chrome-search" && f.Use.Searches > 0 && _searches.Take() != FindCode.Ok) { Reply(id, n, false, FindCode.Busy, ""); return; }
        _finds[id] = (next, f.Cts, f.Started);
        var ct = f.Cts.Token;
        Task<(bool Ok, string Code, string Text, string? Data)> work = op switch
        {
            "search" => w.SearchAsync(m.Text ?? "", ct).ContinueWith(t => Hits(t), TaskScheduler.Default),
            "chrome-search" => w.ChromeSearchAsync(m.Text ?? "", ct).ContinueWith(t => Hits(t), TaskScheduler.Default),
            "render" => w.RenderAsync(m.Text ?? "", ct).ContinueWith(t =>
                t.IsCompletedSuccessfully && t.Result is { } text ? (true, FindCode.Ok, text, (string?)null) : (false, FindCode.Nothing, "", null), TaskScheduler.Default),
            "chrome-read" => w.ChromeReadAsync(string.IsNullOrEmpty(m.Text) ? null : m.Text, ct).ContinueWith(t =>
                t.IsCompletedSuccessfully ? (t.Result.Code == FindCode.Ok, t.Result.Code, t.Result.Text, (string?)FindGateRules.HitsJson(new(t.Result.Code, [new(t.Result.Url, t.Result.Title, "")])))
                    : (false, FindCode.NoChrome, "", null), TaskScheduler.Default),
            _ => w.StopAsync().ContinueWith(_ => (true, FindCode.Ok, "", (string?)null), TaskScheduler.Default),
        };
        work.ContinueWith(t => Ui.TryEnqueue(() => Safe(() =>
        {
            var (ok, code, text, data) = t.IsCompletedSuccessfully ? t.Result : (false, ct.IsCancellationRequested ? FindCode.Stopped : FindCode.Time, "", null);
            Log.Write($"find: {OpName(op)} {code}");
            Reply(id, n, ok, code, text, data);
        })), TaskScheduler.Default);
    }

    private static (bool, string, string, string?) Hits(Task<SearchReply> t) =>
        t.IsCompletedSuccessfully ? (t.Result.Code == FindCode.Ok, t.Result.Code, "", FindGateRules.HitsJson(t.Result)) : (false, FindCode.Offline, "", null);

    /// <summary>While a find runs: stop it for a game or full screen, camera or mic, the lock, or the web turned off.</summary>
    private void WatchFind()
    {
        if (_findWatch is null)
        {
            _findWatch = Ui.CreateTimer();
            _findWatch.Interval = TimeSpan.FromMilliseconds(500);
            _findWatch.Tick += (_, _) => Safe(() =>
            {
                if (_finds.Count == 0) { _findWatch.Stop(); return; }
                bool web = _finds.Values.All(f => f.Use.R.Kind == FindKind.ThisPage) || WebRule.Ok(Settings());
                if (Director.Where != Sahar.Core.Brain.FullscreenWhere.None) FindStop("fullscreen");
                else if (CameraMic.InUse) FindStop("camera");
                else if (SessionLocked()) FindStop("lock");
                else if (!web) FindStop("local-only");
            });
        }
        _findWatch.Start();
    }

    /// <summary>0.32.1 E4: the brain's «دوّري» or «افتحي» for a line of his with no fixed word. Checked again here: only a
    /// chat or voice turn of his, not Claude's door, nothing untrusted read in it. A found find replaces this turn.</summary>
    private void FromBrain(string id, int n, ToolCall call, string kind)
    {
        if (!FindTools.Allowed(kind, _linkTurns.Contains(id), _tainted.Contains(id)))
        {
            Log.Write($"find: brain call refused ({(call.Tool == FindTools.Find ? "find" : "open")})");
            Reply(id, n, false, FindCode.Refused, ToolTemplates.Failed);
            return;
        }
        if (call.Tool == FindTools.Open)
        {
            // Lane A's own reading: a file, her settings or a bad link is refused as when he types it; a link only if he typed it.
            if (EngineTools.Str(call, "name") is not { Length: > 0 and <= HandsCatalog.NameMax } name
                || FindTools.OpenFor(name, _links.GetValueOrDefault(id) ?? [], _tainted.Contains(id)) is not { } target)
            { Reply(id, n, false, "invalid", ToolTemplates.Failed); return; }
            OpenNow(target, false, line => Reply(id, n, true, null, line));
            return;
        }
        if (EngineTools.Str(call, "question") is not { Length: > 0 and <= HandsCatalog.QueryMax } question) { Reply(id, n, false, "invalid", ToolTemplates.Failed); return; }
        bool chrome = call.Args.TryGetProperty("chrome", out var c) && c.ValueKind == System.Text.Json.JsonValueKind.True;
        var code = FindNow(new FindRequest(chrome ? FindKind.Chrome : FindKind.Hers, question), FromWindow(id), kind == "voice", link: false);
        // 2ج: the fast path's own line («محلي فقط» names «اسمحيلي افتح صفحات الويب»); a failed call's reply is her final line.
        if (code != FindCode.Ok) Reply(id, n, false, code, FindWords.For(code));
    }

    private static string OpName(string op) => op is "search" or "render" or "chrome-search" or "chrome-read" or "stop" ? op : "other";

    private static string KindName(FindKind k) => k switch { FindKind.Chrome => "chrome", FindKind.ThisPage => "page", FindKind.Deeper => "deeper", _ => "hers" };
}
