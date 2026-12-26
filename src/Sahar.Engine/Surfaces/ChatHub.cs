using System.Globalization;
using Sahar.Core.Chat;
using Sahar.Core.Find;
using Sahar.Core.Geometry;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Settings;
using Sahar.Core.Surfaces;
using Sahar.Engine.Diagnostics;
using Windows.System;
using D = Sahar.Core.Text.Digits;

namespace Sahar.Engine.Surfaces;

/// <summary>
/// The chat window (0.16; V15Chats, owner rulings 1–2): he on the left, she on the right; her streamed words, receipts,
/// drafts («بصوتك» + «انسخها») and inline asks; the conversation list grouped by day. History lives encrypted in her
/// SecretBox (<see cref="ChatStore"/>), follows MindEpisodeDays, and is wiped by «انسي كل شي». Nothing of it is logged
/// (kinds and lengths only), notified or shown in the tray.
/// </summary>
internal sealed class ChatHub
{
    public const string Surface = "chat";
    private static readonly TimeSpan Continue = TimeSpan.FromHours(6);
    private readonly DispatcherQueue _ui;
    private readonly SurfaceClient _client;
    private readonly Func<RectF> _body;
    private readonly Func<SaharSettings> _settings;
    private readonly Func<DateTimeOffset> _now;
    private readonly Func<ISecretBox> _box;
    private ChatStore _store;
    private string? _conv;
    private string _view = "thread";
    private bool _open, _typing;
    private string? _partial;
    private int _seq;
    private readonly HashSet<int> _copied = [];
    private (string Conv, int Index, Action<bool> Answer, string Owner)? _ask;
    private string? _busyConv;   // 1ج: the conversation her «عم تكتب…» belongs to
    private (string Yes, string No) _askLabels = ("إي", "لا");
    private readonly Dictionary<int, Func<string, bool>> _copy = [];

    /// <summary>A line he sent from the window: App runs it like the card's chat row, with her answer coming back here.</summary>
    public Action<string>? Send { get; set; }
    /// <summary>0.17 review I1: «حكي جديد» or a deleted conversation — the online brain forgets its pairs.</summary>
    public Action? Cleared { get; set; }
    /// <summary>1ج: he deleted this conversation (a turn still running for it ends).</summary>
    public Action<string>? Deleted { get; set; }
    /// <summary>0.17 review: long text (to explain or rewrite) when online can answer; her small local brain gets the start.</summary>
    private int Max => Sahar.Core.Mind.Online.OnlineChain.Usable(_settings()) ? 8000 : 500;

    /// <summary>0.17: his tap on the brain chip (online | local), saved by the Mind's engine side.</summary>
    public Action<string>? SetBrain { get; set; }
    private readonly HashSet<string> _suggested = [];

    /// <summary>0.17 spec §9: the «أونلاين أحلى» suggestion, at most once per conversation.</summary>
    public bool SuggestOnce() => _suggested.Add(_conv ?? "new");

    /// <summary>The settings or the Mind's status changed (the chip shows or hides).</summary>
    public void Refresh() { if (_open) Push(); }

    /// <summary>0.17.2: the window just opened (the Mind warms the online connection before his first line).</summary>
    public Action? Opened { get; set; }
    /// <summary>0.41.4: he typed in the window (at most once per half minute): her local brain may load now.</summary>
    public Action? Typed { get; set; }

    /// <summary>He was answered while the window was closed: her content-free say bubble («ردّيت عليك»).</summary>
    public Action? AnsweredWhileClosed { get; set; }
    /// <summary>He closed the window with Esc (its «سكّر» button is no «stop»).</summary>
    public Action? Escaped { get; set; }

    public bool IsOpen => _open;
    public int Drafts { get; private set; }
    public bool Saving => _store.Saving;

    public ChatHub(DispatcherQueue ui, SurfaceClient client, Func<RectF> body, Func<SaharSettings> settings, Func<ISecretBox>? box = null, Func<DateTimeOffset>? now = null)
    {
        (_ui, _client, _body, _settings) = (ui, client, body, settings);
        _now = now ?? (() => DateTimeOffset.Now);
        _box = box ?? (() => MindParts.SecretBox(MindPaths.Personal));
        _store = NewStore();
        try { _store.Prune(); } catch (Exception e) { Log.Write($"chat: prune failed ({e.GetType().Name})"); }
        // Review I5: past the days it goes while she runs for weeks too, not only at her start.
        _prune = ui.CreateTimer();
        _prune.Interval = TimeSpan.FromHours(6);
        _prune.Tick += (_, _) => Prune();
        _prune.Start();
        _partialTimer = ui.CreateTimer();
        _partialTimer.IsRepeating = false;
        _partialTimer.Tick += (_, _) => { if (_partialGate.Take(_now())) SendPartial(); };
    }

    private readonly DispatcherQueueTimer _prune;

    private ChatStore NewStore() => new(_box(), _now, () => _settings().MindEpisodeDays) { KeptAside = () => Log.Write("chat: kept aside") };

    // ---- opening ----

    /// <summary>Opens beside her on her monitor: the conversation of the last 6 hours, or the empty state.</summary>
    public void Open(bool fresh = false)
    {
        // 0.21 review I4: his window never continues «تجربة Claude 🔗» by itself (only his tap on it in «كل الحكي»).
        if (!_open && _conv == ChatStore.LinkId) _conv = null;
        if (!fresh && _conv is null && _store.LastOwn() is { } last && _now() - last.Last < Continue) _conv = last.Id;
        if (fresh) _conv = null;
        _view = "thread";
        Show();
    }

    private void Show(bool focus = true)
    {
        if (_open) { Push(); if (focus) _client.Focus(Surface); return; }
        _open = true;
        int seq = 0;
        seq = _client.Show(Surface, "chat", "window", Model(), _body(), e => Event(seq, e));
        _seq = seq;
        Log.Write("chat: open");
        try { Opened?.Invoke(); } catch (Exception e) { Log.Write($"chat: opened hook failed ({e.GetType().Name})"); }
    }

    public void Close()
    {
        if (!_open) return;
        _open = false;
        _client.Hide(Surface, _seq);
        Log.Write("chat: closed");
    }

    private void Event(int seq, SurfaceEvent e)
    {
        if (seq != _seq) return;
        try
        {
            switch (e.Kind)
            {
                case "closed" or "failed":
                    _open = false;
                    if (e.Kind == "failed") Log.Write("chat: no window (host missing)");
                    break;
                case "close":
                    if (e.Value == "esc") Escaped?.Invoke();
                    Close();
                    break;
                case "typed": Typed?.Invoke(); break;
                case "send" when !string.IsNullOrWhiteSpace(e.Value):
                    var text = e.Value!.Trim();
                    if (text.Length > Max) text = text[..Max];
                    if (_view != "thread") _view = "thread";
                    Mine(text);
                    Log.Write($"chat: sent ({text.Length} chars)");
                    Send?.Invoke(text);
                    break;
                case "all": _view = _view == "list" ? "thread" : "list"; Push(); break;
                case "new": _conv = null; _view = "thread"; Cleared?.Invoke(); Push(); break;
                case "open" when e.Value is { } id: _conv = id; _view = "thread"; Push(); break;
                case "rename" when e.Value is { } v && v.Split('\n', 2) is [var rid, var title]: _store.Rename(rid, title); Push(); break;
                case "delete" when e.Value is { } did:
                    if (_store.Delete(did))   // review M2: not struck (it cannot be read this moment) = the window keeps it
                    {
                        if (_conv == did) _conv = null;
                        if (did != ChatStore.LinkId) { _deleted.Add(did); Deleted?.Invoke(did); }
                        Cleared?.Invoke();
                        Log.Write("chat: conversation deleted");
                    }
                    Push();
                    break;
                case "copy" when e.Value is { } mid && int.TryParse(mid.TrimStart('m'), out int i): CopyDraft(i); break;
                case "ask" when e.Value is { } a: AnswerAsk(a); break;
                case "open-folder": OpenFolder?.Invoke(); break;
                case "research" when e.Value is { } rv: ResearchEvent(rv); break;
                case "find" when e.Value is { } fv: FindEvent(fv); break;
                case "team" when e.Value is { } tv: TeamEvent(tv); break;
                case "live-stop" when _live is { } live: LiveStop?.Invoke(live.Run); break;
                case "brain" when e.Value is "online" or "local":
                    SetBrain?.Invoke(e.Value);
                    Log.Write($"chat: brain {e.Value}");
                    break;
            }
        }
        catch (Exception x) { Log.Write($"chat: error {x.GetType().Name}"); }
    }

    // ---- 0.21 «باب Claude»: the link conversation ----

    /// <summary>The open conversation is «تجربة Claude 🔗» (its turns are never learned from).</summary>
    public bool InLink => Here == ChatStore.LinkId;

    /// <summary>Opens the window on the link conversation (he watches what Claude says). 0.21 review I4: never over a window
    /// he has open on another conversation (false then).</summary>
    public bool OpenLink()
    {
        if (_open && _conv != ChatStore.LinkId) return false;
        _conv = ChatStore.LinkId;
        _view = "thread";
        Show(focus: false);   // Claude's line never takes his keyboard
        return true;
    }

    /// <summary>0.21 review I4: while a link turn's words come back, they go to «تجربة Claude 🔗» whatever he has open.</summary>
    public void ForLink(Action a) => In(ChatStore.LinkId, a);

    /// <summary>1ج: what <paramref name="a"/> writes goes to this conversation, whatever he has open: her answer stays where he asked.</summary>
    public void In(string conv, Action a)
    {
        if (_deleted.Contains(conv)) return;   // he deleted it meanwhile: nothing of it goes anywhere
        var old = _target;
        _target = conv;
        try { a(); }
        finally { _target = old; }
    }

    private readonly HashSet<string> _deleted = [];
    private string? _target;

    /// <summary>The conversation a line written now goes to; null = a new one.</summary>
    public string? Here => _target ?? _conv;

    /// <summary>1ج: he may stop looking at a question behind his other windows (App sets it).</summary>
    public Func<bool> InFront { get; set; } = () => true;

    /// <summary>A line goes to the conversation named by <see cref="In"/> or to the one shown.</summary>
    private string Write(ChatEntry m)
    {
        if (_target is { } t && (t == ChatStore.LinkId || _store.Load(t).Count > 0)) return _store.Append(t, m);
        return _conv = _store.Append(_conv, m);
    }

    /// <summary>What is written now belongs to a conversation he is not looking at.</summary>
    private bool Elsewhere => _target is { } t && t != _conv;
    /// <summary>Her «عم تكتب…» and live words, only in their own conversation.</summary>
    private bool Row => _typing && _busyConv == _conv;

    /// <summary>What she was writing here is done; a turn running in another conversation keeps its row.</summary>
    private void RowDone()
    {
        if (_busyConv != Here) return;
        _typing = false;
        _partial = null;
        _partialTimer.Stop();
    }

    /// <summary>0.21 review I3: the window shows the link conversation's thread (never «كل الحكي»).</summary>
    public bool OnLinkThread => _open && _conv == ChatStore.LinkId && _view == "thread";

    /// <summary>What the window shows (compared before and after a screenshot: any change drops the picture).</summary>
    public string ShownKey => $"{_open}|{_conv}|{_view}|{_seq}";

    public bool Typing => _typing;
    public bool AskPending => _ask is not null;

    /// <summary>Lines in the link conversation so far (the mark a link chat waits from).</summary>
    public int LinkCount => _store.Load(ChatStore.LinkId).Count;

    /// <summary>0.21 review I4: her fast-path line in the link conversation after <paramref name="since"/> (a command she ran
    /// at once, never a turn), or null.</summary>
    public string? LinkLineAfter(int since) =>
        _store.Load(ChatStore.LinkId).Skip(Math.Max(0, since)).LastOrDefault(m => m.Who == ChatWho.Her && m.Kind is ChatLine.Text or ChatLine.Receipt)?.Text;

    // ---- what goes in ----

    public void Mine(string text) => Write(new ChatEntry(_now(), ChatWho.Me, ChatLine.Text, text));

    public void Thinking(bool on)
    {
        _typing = on;
        if (on) _busyConv = Here;
        else { _partial = null; _partialTimer.Stop(); }
        if (_open) Push();
    }

    /// <summary>Her words so far. Review I8: only the words go (never the whole model, no store reads), at most ~10 a
    /// second; the last one always arrives (a trailing send).</summary>
    public void Partial(string words)
    {
        bool first = !_typing || _partial is null;
        (_partial, _typing, _busyConv) = (words, true, Here);
        if (!_open || !Row) return;
        if (first) { _partialGate.Take(_now()); Push(); return; }   // the typing row appears with the full model
        if (_partialGate.Take(_now())) { SendPartial(); return; }
        if (_partialTimer.IsRunning) return;
        _partialTimer.Interval = _partialGate.Wait(_now()) is var w && w > TimeSpan.Zero ? w : TimeSpan.FromMilliseconds(1);
        _partialTimer.Start();
    }

    private readonly Throttle _partialGate = new(TimeSpan.FromMilliseconds(100));
    private DispatcherQueueTimer _partialTimer = null!;

    private void SendPartial()
    {
        if (!_open || !Row || _partial is null) return;
        _client.Update(Surface, _seq, JModel.Of("chat-partial").S("partial", _partial).T("typing", true), mode: "partial");
    }

    /// <summary>Her answer to a line he sent here (or the fast path's reply), with an optional receipt line.</summary>
    public void Said(string text, string? receipt = null, string? receiptIcon = null, string? brain = null)
    {
        RowDone();
        var m = new ChatEntry(_now(), ChatWho.Her, receipt is null ? ChatLine.Text : ChatLine.Receipt,
            receipt is null ? text : text + "\n" + receiptIcon + "\u0001" + receipt) { Brain = brain };
        Write(m);
        Landed();
    }

    /// <summary>Her answer is written: the window shows it; closed, or on another conversation (1ج), she tells him she answered.</summary>
    private void Landed()
    {
        if (_open) Push();
        if (!_open || Elsewhere && _target != ChatStore.LinkId) AnsweredWhileClosed?.Invoke();
    }

    /// <summary>0.19: «افتح المجلد» on a picture or voice card (the engine opens Pictures\Sahar).</summary>
    public Action? OpenFolder { get; set; }

    /// <summary>0.19: a tool's own words (<see cref="ChatLine.Tool"/>), her picture or her voice clip, from <paramref name="tool"/>.
    /// The window opens for it (like a draft).</summary>
    public void Card(ChatLine kind, string tool, string text)
    {
        Write(new ChatEntry(_now(), ChatWho.Her, kind, text) { Tool = tool });
        if (_open) Push();
        else if (_target == ChatStore.LinkId) OpenLink();
        else OpenHere();
    }

    // ---- 0.27 Jarvis: research lines and the result card ----

    /// <summary>A button on a research card («اختار هاد», «ابحثي أعمق بهاد», «احفظ التقرير», «افتح المصدر»).</summary>
    public Action<ResearchClick>? ResearchAction { get; set; }

    /// <summary>The result card (spec §1.4) in his latest conversation of his own. The window does not open for it: she says
    /// «خلصت البحث» instead (spec §12), and the card is there when he opens it.</summary>
    public void ResearchCard(string head, Sahar.Core.Jobs.ResearchCardData card)
    {
        WriteOwn(new ChatEntry(_now(), ChatWho.Her, ChatLine.Research, head) { Tool = Sahar.Core.Mind.Tools.ResearchTool.Name, Data = Sahar.Core.Jobs.JobWire.Card(card) });
        if (_open) Push();
    }

    /// <summary>Ruling 3: the result card of this job is already in his chat.</summary>
    public bool HasResearch(string jobId) => Sahar.Core.Jobs.ResearchCardData.InChat(_store, jobId);

    /// <summary>0.28: the pages of a result were asked again — its card in the thread is updated. The card as it was, or null when
    /// it is not in his chat.</summary>
    public Sahar.Core.Jobs.ResearchCardData? UpdateResearch(string jobId, Func<Sahar.Core.Jobs.ResearchCardData, Sahar.Core.Jobs.ResearchCardData> change)
    {
        if (Sahar.Core.Jobs.ResearchCardData.ConversationOf(_store, jobId) is not { } conv) return null;
        var msgs = _store.Load(conv);
        for (int i = msgs.Count - 1; i >= 0; i--)
        {
            if (msgs[i].Kind != ChatLine.Research || Sahar.Core.Jobs.JobWire.CardFrom(msgs[i].Data) is not { Ask: null } card || card.JobId != jobId) continue;
            _store.ReplaceAt(conv, i, x => x with { Data = Sahar.Core.Jobs.JobWire.Card(change(card)) });
            if (_open) Push();
            return card;
        }
        return null;
    }

    /// <summary>«افتح النتيجة» on the «شغلي» page: his chat opens on the conversation holding this job's result card; false when
    /// there is none (the page says so).</summary>
    public bool OpenResearch(string jobId)
    {
        if (Sahar.Core.Jobs.ResearchCardData.ConversationOf(_store, jobId) is not { } conv) return false;
        Open();
        _conv = conv;
        _view = "thread";
        Push();
        return true;
    }

    /// <summary>Her fixed line about a job (the local brain, «بكرا», «فشلت لأنو…») in his latest conversation; no window, no
    /// «ردّيت عليك» bubble (the engine decides what she says out loud).</summary>
    public void JobLine(string text)
    {
        WriteOwn(new ChatEntry(_now(), ChatWho.Her, ChatLine.Text, text));
        if (_open) Push();
    }

    /// <summary>His conversation the job lines go to: the one shown (never «تجربة Claude 🔗»); his window open on a new, empty one —
    /// that one, so he sees it; else his latest.</summary>
    private void WriteOwn(ChatEntry m)
    {
        if (_open && _view == "thread" && _conv is null) { _conv = _store.Append(null, m); return; }   // 2هـ-2 CI: the line went to an old one he was not looking at
        _store.Append(_conv is { } c && c != ChatStore.LinkId ? c : _store.LastOwn()?.Id, m);
    }

    private void ResearchEvent(string value)
    {
        // m<index>:<action>:<arg> — only a card in the conversation shown; the URL and the job come from the stored card, never the page
        if (_conv is not { } conv || value.Split(':', 3) is not [var mid, var action, var arg]
            || !int.TryParse(mid.TrimStart('m'), NumberStyles.None, CultureInfo.InvariantCulture, out int index)) return;
        var msgs = _store.Load(conv);
        if (index >= msgs.Count || msgs[index].Kind != ChatLine.Research || Sahar.Core.Jobs.JobWire.CardFrom(msgs[index].Data) is not { } card) return;
        ResearchAction?.Invoke(new ResearchClick(action, arg, card, change =>
        {
            _store.ReplaceAt(conv, index, x => x with { Data = Sahar.Core.Jobs.JobWire.Card(change(Sahar.Core.Jobs.JobWire.CardFrom(x.Data) ?? card)) });
            if (_open) Push();
        }));
    }

    // ---- 2د: the department's report card ----

    /// <summary>A button on the department's card: <c>open</c> | <c>wrong</c> | <c>why</c> (arg: his words).</summary>
    public Action<TeamClick>? TeamAction { get; set; }

    /// <summary>The summary card (head, then his run's lines) in his latest conversation of his own; no window opens for it.</summary>
    public void TeamCard(string head, Sahar.Core.Teams.TeamCardData card)
    {
        WriteOwn(new ChatEntry(_now(), ChatWho.Her, ChatLine.Team, head) { Data = Sahar.Core.Teams.TeamWire.Card(card) });
        if (_open) Push();
    }

    private (string Run, string Text)? _live;

    /// <summary>«القلب»: who of the seven works now, above where he writes; null: nobody. Not kept with the chat.</summary>
    public void Live(string? run, string? text)
    {
        _live = run is not null && text is not null ? (run, text) : null;
        if (_open) Push();
    }

    /// <summary>His «وقّف» beside the live line (the run's id, the engine's own).</summary>
    public Action<string>? LiveStop { get; set; }

    private void TeamEvent(string value)
    {
        // m<index>:<action>:<arg> — the run and the file come from the stored card, never the page
        if (_conv is not { } conv || value.Split(':', 3) is not [var mid, var action, var arg]
            || !int.TryParse(mid.TrimStart('m'), NumberStyles.None, CultureInfo.InvariantCulture, out int index)) return;
        var msgs = _store.Load(conv);
        if (index >= msgs.Count || msgs[index].Kind != ChatLine.Team || Sahar.Core.Teams.TeamWire.CardFrom(msgs[index].Data) is not { } card) return;
        TeamAction?.Invoke(new TeamClick(action, arg, card, change =>
        {
            _store.ReplaceAt(conv, index, x => x with { Data = Sahar.Core.Teams.TeamWire.Card(change(Sahar.Core.Teams.TeamWire.CardFrom(x.Data) ?? card)) });
            if (_open) Push();
        }));
    }

    // ---- 0.32.1: the web answer card ----

    /// <summary>A tap on a web answer card («افتح المصدر», «ادخلي أعمق»).</summary>
    public Action<FindClick>? FindAction { get; set; }

    /// <summary>Her web answer as a card, in the conversation he asked in. Saved like any answer (owner change 5: one from
    /// his Chrome too); the page's text is not, only the card's short quotes.</summary>
    public void FindCard(string head, FindCardData card)
    {
        RowDone();
        Write(new ChatEntry(_now(), ChatWho.Her, ChatLine.Find, head) { Data = FindCardView.Card(card) });
        Landed();
    }

    private void FindEvent(string value)
    {
        // m<index>:<action>:<arg> — only a card in the conversation shown; the link comes from the stored card, never the page
        if (_conv is not { } conv || value.Split(':', 3) is not [var mid, var action and ("open" or "deeper"), var arg]
            || !int.TryParse(mid.TrimStart('m'), NumberStyles.None, CultureInfo.InvariantCulture, out int index)) return;
        var msgs = _store.Load(conv);
        if (index >= msgs.Count || msgs[index].Kind != ChatLine.Find || FindCardView.CardFrom(msgs[index].Data) is not { } card) return;
        var url = action == "open" ? FindCardView.SourceUrl(card, arg) : null;
        if (action == "open" && url is null) { Log.Write("chat: find source not opened"); return; }
        FindAction?.Invoke(new FindClick(action, card, url));
    }

    /// <summary>«بصوتك»: her draft card in the thread (the window opens for it). She never sends it.</summary>
    public void Draft(string text, string label, Func<string, bool> copy)
    {
        RowDone();
        var conv = Write(new ChatEntry(_now(), ChatWho.Her, ChatLine.Draft, text) { Answer = label });
        _copy[_store.Load(conv).Count - 1] = copy;
        Drafts++;
        if (_open) Push(); else OpenHere();
    }

    private void OpenHere()
    {
        _conv = Here;
        Open();
    }

    private void CopyDraft(int index)
    {
        if (_conv is null) return;
        var msgs = _store.Load(_conv);
        if (index < 0 || index >= msgs.Count || msgs[index].Kind != ChatLine.Draft) return;
        var copy = _copy.GetValueOrDefault(index) ?? Clipboard;
        bool ok = copy(msgs[index].Text);
        Log.Write($"chat: draft {(ok ? "copied" : "not copied")} ({msgs[index].Text.Length} chars)");
        if (!ok) return;
        _copied.Add(index);
        Push();
        _ui.Once(TimeSpan.FromSeconds(2), () => { _copied.Remove(index); if (_open) Push(); });
    }

    /// <summary>Fallback copy (Unicode text) when the draft came without one.</summary>
    public static Func<string, bool> Clipboard { get; set; } = _ => false;

    /// <summary>An ask goes inline (not to the bubble) while he can see it there (<see cref="ChatAsks.Takes"/>); else false.</summary>
    /// <param name="timeout">Review minor: an ask nobody else times out (the update and download questions) ends as «لا»
    /// after this, so its caller is never left waiting.</param>
    /// <param name="owner">Who asks (<see cref="ChatAsks"/>: mind, card, suggest, link): a log code only.</param>
    public bool Ask(string question, Action<bool> answer, string owner, string yes = "إي", string no = "لا", TimeSpan? timeout = null)
    {
        if (!ChatAsks.Takes(owner, _open && (_view == "thread" || owner == ChatAsks.Link), _ask is not null, InFront(), Elsewhere)) return false;
        _askLabels = (yes, no);
        var askConv = Write(new ChatEntry(_now(), ChatWho.Her, ChatLine.Ask, question));
        var ask = (askConv, _store.Load(askConv).Count - 1, answer, owner);
        _ask = ask;
        Log.Write(ChatAsks.OpenLine(owner));
        Push();
        if (timeout is { } after) _ui.Once(after, () => { if (_ask == ask) { EndAsk("timeout"); answer(false); } });
        return true;
    }

    private void AnswerAsk(string value)
    {
        // review minor: only the ask that is live, in the conversation shown (an old one in another chat never answers it)
        if (_ask is not { } a || a.Conv != _conv || value.Split(':') is not [var mid, var ans] || mid != "m" + a.Index.ToString(CultureInfo.InvariantCulture)) return;
        bool yes = ans == "yes";
        _ask = null;
        Log.Write(ChatAsks.EndLine(yes ? "yes" : "no"));
        _store.ReplaceAt(a.Conv, a.Index, m => m with { Answer = yes ? "yes" : "no", At = m.At });
        Push();
        a.Answer(yes);
    }

    /// <summary>The ask ended without a tap: <paramref name="how"/> timeout («لا»: «ما جاوبت، فما عملت شي»), box (2ب: it
    /// waits in «الصندوق»), dropped (2ب: its turn ended) or closed («لا»).</summary>
    public void AskEnded(string how)
    {
        if (_ask is not { } a || a.Owner is ChatAsks.Card or ChatAsks.Suggest) return;   // 1ج: those two end by themselves
        EndAsk(how);
    }

    /// <summary>1ج: his new line came over the «أونلاين أحلى» suggestion: it goes, and the line it was about does not run.</summary>
    public void DropSuggest()
    {
        if (_ask is { Owner: ChatAsks.Suggest }) EndAsk(ChatAsks.Dropped);
    }

    private void EndAsk(string how)
    {
        if (_ask is not { } a) return;
        _ask = null;
        Log.Write(ChatAsks.EndLine(how));
        _store.ReplaceAt(a.Conv, a.Index, m => m with { Answer = how is "timeout" or ChatAsks.Box or ChatAsks.Dropped ? how : "no" });
        if (_open) Push();
    }

    /// <summary>Ahmed's decision 2: «رجّعيها» on «عنك» brings a struck conversation back into the list (this store holds
    /// the list, so the settings app asks here). false = not struck.</summary>
    public bool Restore(string id)
    {
        if (!_store.Restore(id)) return false;
        _deleted.Remove(id);
        if (_open) Push();
        return true;
    }

    /// <summary>0.41 «امسح نهائياً»: a struck conversation goes for good (this store holds the list). false = not struck.</summary>
    public bool Purge(string id) => _store.Purge(id);

    /// <summary>0.41 «فضّي الأرشيف»: struck and old conversations go, old messages leave the ones that stay. Null = refused.</summary>
    public ChatPurge? PurgeArchive()
    {
        var done = _store.PurgeArchive();
        if (done is { Messages: > 0 } && _open) Push();
        return done;
    }

    /// <summary>«انسي كل شي», first half: nothing more is written until the box is new.</summary>
    public void Pause() => _store = new ChatStore(new NoBox(), _now, () => _settings().MindEpisodeDays);

    /// <summary>«انسي كل شي» done: a fresh box, an empty window at once.</summary>
    public void Forget()
    {
        _store = NewStore();
        _conv = null;
        if (_ask is not null) Log.Write(ChatAsks.EndLine("closed"));
        _ask = null;
        _copy.Clear();
        _view = "thread";
        if (_open) Push();
        Log.Write("chat: forgot");
    }

    /// <summary>1أ, her exit: a line the box refused is tried once more.</summary>
    public void Flush()
    {
        if (!_store.Flush()) Log.Write("chat: some lines could not be saved");
    }

    public void Prune()
    {
        try { _store.Prune(); } catch (Exception e) { Log.Write($"chat: prune failed ({e.GetType().Name})"); }
        if (_open) Push();
    }

    private sealed class NoBox : ISecretBox
    {
        public byte[]? Read(string name) => null;
        public void Write(string name, ReadOnlySpan<byte> data) => throw new MindStoreException("forgotten");
        public void Delete(string name) { }
    }

    // ---- the model ----

    private void Push()
    {
        if (!_open) return;
        _client.Update(Surface, _seq, Model());
    }

    private bool Arabic => _settings().Language != UiLanguage.English;
    private string Num(string s) => Arabic ? D.Shown(s) : s;

    private string Clock(DateTimeOffset at, bool suffix)
    {
        var l = at.ToLocalTime();
        int h = l.Hour % 12 == 0 ? 12 : l.Hour % 12;
        return Num($"{h}:{l.Minute:00}") + (suffix ? (l.Hour < 12 ? " ص" : " م") : "");
    }

    private static readonly string[] Months = ["كانون التاني", "شباط", "آذار", "نيسان", "أيار", "حزيران", "تموز", "آب", "أيلول", "تشرين الأول", "تشرين التاني", "كانون الأول"];
    private static readonly string[] Weekdays = ["الأحد", "الاتنين", "التلاتا", "الأربعا", "الخميس", "الجمعة", "السبت"];

    private string DayLabel(DateTime day)
    {
        var today = _now().ToLocalTime().Date;
        if (day == today) return "اليوم";
        if (day == today.AddDays(-1)) return "مبارح";
        return Num(day.Day.ToString(CultureInfo.InvariantCulture)) + " " + Months[day.Month - 1];
    }

    private string ListTime(DateTimeOffset at)
    {
        var day = at.ToLocalTime().Date;
        var today = _now().ToLocalTime().Date;
        if (day == today) return Clock(at, false);
        if (day == today.AddDays(-1)) return "مبارح";
        if (day > today.AddDays(-7)) return Weekdays[(int)day.DayOfWeek];
        return DayLabel(day);
    }

    internal JModel Model()
    {
        var you = Address.ToYou;
        var j = JModel.Of("chat").S("view", _view).S("conv", _conv ?? "").S("name", Sahar.Core.HerName.Pet).N("max", Max).T("typing", Row).S("partial", Row ? _partial : null);
        j.O("labels").S("all", "كل الحكي").S("new", "حكي جديد").S("close", "سكّر").S("typing", "عم تكتب…").S("send", you("ابعت"))
            .S("composer", $"احكي مع {Sahar.Core.HerName.Pet}").S("placeholder", you("احكي معي…")).S("newBelow", "جديد").S("back", "رجوع").S("dialog", $"الحكي مع {Sahar.Core.HerName.Pet}").End();
        if (_live is { } now) j.O("live").S("text", now.Text).S("stop", you("وقّف")).End();
        // 0.17 spec §8: the brain chip, only when online can answer (hidden, not disabled, otherwise).
        var st = _settings();
        bool chip = Sahar.Core.Mind.Online.OnlineChain.Usable(st);
        j.O("brain").T("show", chip).S("value", st.MindChatBrain == "local" ? "local" : "online").S("online", "أونلاين").S("local", "محلي")
            .S("hint", st.MindChatBrain == "local" ? "عم جاوب من عقلي المحلي" : "عم جاوب أونلاين، والأفعال من عقلي المحلي").End();
        var info = _conv is null ? null : _store.List().FirstOrDefault(c => c.Id == _conv);
        j.S("status", info?.Title ?? "حكي جديد");
        var msgs = _conv is null ? [] : _store.Load(_conv);
        if (_view == "thread" && msgs.Count == 0 && !Row) j.S("view", "empty");
        // the thread: days → groups (one side, within 5 minutes) → messages
        j.A("days");
        DateTime? day = null;
        bool inGroup = false, inDay = false;
        ChatWho? who = null;
        DateTimeOffset groupAt = default;
        for (int i = 0; i < msgs.Count; i++)
        {
            var m = msgs[i];
            var d = m.At.ToLocalTime().Date;
            bool newDay = day != d;
            bool newGroup = newDay || who != m.Who || m.At - groupAt > TimeSpan.FromMinutes(5) || m.Kind == ChatLine.Draft;
            if (newGroup && inGroup) { j.End().S("time", Clock(groupAt, d != _now().ToLocalTime().Date)).End(); inGroup = false; }
            if (newDay)
            {
                if (inDay) { j.End().End(); }
                j.Item().S("label", DayLabel(d)).A("groups");
                inDay = true;
                day = d;
            }
            if (newGroup)
            {
                j.Item().S("who", m.Who == ChatWho.Me ? "me" : "her").A("msgs");
                inGroup = true;
                who = m.Who;
            }
            groupAt = m.At;
            Message(j, m, i);
        }
        if (inGroup) j.End().S("time", Clock(groupAt, day != _now().ToLocalTime().Date)).End();
        if (inDay) j.End().End();
        j.End();
        // the empty state
        j.O("empty").S("title", "لسا ما حكينا").S("hint", you("احكيلي شو بدك، أو جرّب وحدة من هدول:")).A("starters")
            .Item().S("icon", "clock").S("text", "شغّلي مؤقت ربع ساعة").End()
            .Item().S("icon", "pen").S("text", "اكتبلي رد بأسلوبي").End()
            .Item().S("icon", "moon").S("text", "إيمتى الصلاة الجاية؟").End()
            .End().End();
        // the list
        int days = Math.Clamp(_settings().MindEpisodeDays, 1, 3650);
        j.O("list").S("title", "حكينا").S("sure", "أكيد؟").S("deleteYes", "إي، شيله").S("no", "لا").S("rename", "سمّيه").S("del", "شيله").T("unsaved", !_store.Saving)
            .S("footer", _store.Saving ? Num($"محفوظ عندك بس، ومقفول. بعد {days} يوم بخبّيه عن عيني، بس بيضل محفوظ لحتى تقلّي \"انسي كل شي\".") : "ما قدرت احفظ الحكي هلق.");
        j.A("sections");
        var today = _now().ToLocalTime().Date;
        foreach (var group in _store.List().GroupBy(c => c.Last.ToLocalTime().Date == today ? 0 : c.Last.ToLocalTime().Date > today.AddDays(-7) ? 1 : 2))
        {
            j.Item().S("title", group.Key switch { 0 => "اليوم", 1 => "هالأسبوع", _ => "أقدم" }).A("rows");
            foreach (var c in group)
                j.Item().S("id", c.Id).S("title", c.Title).S("last", Line(c.LastLine)).S("time", ListTime(c.Last)).T("sel", c.Id == _conv).End();
            j.End().End();
        }
        j.End().End();
        return j;
    }

    private static string Line(string text)
    {
        var one = text.Split('\n')[0].Trim();
        return one.Length <= 60 ? one : one[..60] + "…";
    }

    private void Message(JModel j, ChatEntry m, int i)
    {
        string id = "m" + i.ToString(CultureInfo.InvariantCulture);
        j.Item().S("id", id);
        switch (m.Kind)
        {
            case ChatLine.Draft:
                j.S("kind", "draft").S("text", m.Text).O("draft").S("label", m.Answer ?? "بصوتك").S("copy", "انسخها").S("copiedLabel", "نسختها")
                    .S("note", Address.ToYou("ما ببعتها لحدا، إنت بتلصقها")).T("copied", _copied.Contains(i)).End();
                break;
            case ChatLine.Ask:
                // review minor: an ask that is no longer live (her restart, another one since) shows as unanswered, inactive
                bool live = _ask is { } la && la.Conv == _conv && la.Index == i;
                var answer = m.Answer ?? (live ? null : "timeout");
                j.S("kind", "ask").S("text", m.Text).O("ask").S("yes", _askLabels.Yes).S("no", _askLabels.No).T("answered", answer is not null).End();
                if (answer is { } a)
                {
                    var (icon, said) = ChatAsks.Receipt(a);
                    j.O("receipt").S("icon", icon).S("text", Address.ToYou(said) + (a == "yes" ? " · " + Clock(m.At, false) : "")).End();
                }
                break;
            case ChatLine.Tool:
                var label = m.Tool is { } tn && tn.StartsWith("mcp.", StringComparison.Ordinal) ? Sahar.Core.Mind.Tools.ToolTemplates.McpParts(tn).Tool : m.Tool ?? "";
                j.S("kind", "tool").S("text", m.Text).O("tool").S("label", "من " + Sahar.Core.Mind.Tools.ToolTemplates.Iso(label)).End();
                break;
            case ChatLine.Image:
                j.S("kind", "image").S("src", "https://sahar-pictures.example/" + Uri.EscapeDataString(m.Text)).S("alt", "صورة رسمتها").S("open", "افتح المجلد");
                break;
            case ChatLine.Voice:
                j.S("kind", "voice").S("src", "https://sahar-pictures.example/" + Uri.EscapeDataString(m.Text)).S("label", "ملف صوتي").S("play", "شغّل").S("open", "افتح المجلد");
                break;
            case ChatLine.Research when Sahar.Core.Jobs.JobWire.CardFrom(m.Data) is { } card:
                j.S("kind", "research").S("text", m.Text);
                Sahar.Core.Jobs.ResearchCardView.Write(j, card, id);
                break;
            case ChatLine.Team when Sahar.Core.Teams.TeamWire.CardFrom(m.Data) is { } tc:
                j.S("kind", "team").S("text", m.Text);
                Sahar.Core.Teams.TeamCardView.Write(j, tc, id);
                break;
            case ChatLine.Find when FindCardView.CardFrom(m.Data) is { } fc:
                j.S("kind", "find").S("text", m.Text);
                FindCardView.Write(j, fc, id, english: !Arabic);
                break;
            case ChatLine.Receipt:
                var parts = m.Text.Split('\n', 2);
                var r = parts.Length == 2 ? parts[1].Split('\u0001', 2) : ["", ""];
                j.S("kind", "text").S("text", parts[0]).O("receipt").S("icon", r[0].Length > 0 ? r[0] : "clock").S("text", r.Length > 1 ? r[1] : "").End();
                break;
            default:
                j.S("kind", "text").S("text", m.Text);
                break;
        }
        // 0.17: her lines carry a tiny badge of the brain that wrote them (once online was used at all).
        if (m.Who == ChatWho.Her && m.Kind is ChatLine.Text or ChatLine.Receipt && m.Brain is { } b) j.S("brain", b == "online" ? "أونلاين" : "محلي").S("brainId", b);
        j.End();
    }

    public string Describe() =>
        $"open={(_open ? "true" : "false")} view={_view} conv={(_conv is null ? "none" : "some")} count={(_conv is null ? 0 : _store.Load(_conv).Count)} " +
        $"chats={_store.List().Count} saving={(_store.Saving ? "true" : "false")} typing={(_typing ? "true" : "false")} drafts={Drafts} " +
        $"chip={(Sahar.Core.Mind.Online.OnlineChain.Usable(_settings()) ? _settings().MindChatBrain : "hidden")} lastBrain={LastBrain()}";

    private string LastBrain() => _conv is null ? "none" : _store.Load(_conv).LastOrDefault(m => m.Who == ChatWho.Her && m.Kind != ChatLine.Ask)?.Brain ?? "none";
}

/// <summary>0.32.1 a tap on a web answer card: <see cref="Action"/> open | deeper; <see cref="Url"/> the checked link of the
/// source to open (https, public host, this card's own), null for deeper.</summary>
internal sealed record FindClick(string Action, FindCardData Card, string? Url);
