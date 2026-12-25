using Sahar.Engine.Diagnostics;
using Sahar.Engine.Menu;
using Sahar.Engine.Surfaces;
using Windows.System;

namespace Sahar.Engine.Mind;

/// <summary>
/// Her one-tap questions (spec §3.7 "Ask UI"): in the card's header when the card is open (keys 1/2), otherwise in a
/// bubble above her (V15Lists «عقلها بيسأل»), or inline in the chat while the chat window is open (0.16). One at a time (others wait their turn); no answer within 2 minutes,
/// a closed card or a dismissed bubble is «لا» — the default never changes anything.
/// </summary>
internal sealed class AskDrill(DispatcherQueue ui, MenuCard menu, Panel panel)
{
    public static readonly TimeSpan Wait = TimeSpan.FromMinutes(2);
    private readonly record struct Item(string Question, Action<bool> Answer, bool Link, string? Key, Action? TimedOut, bool Waits, bool Whole);
    private readonly Queue<Item> _waiting = new();
    private DispatcherQueueTimer? _timer;
    private Item? _item;
    private Action<bool>? _current;
    private int _gen;

    /// <summary>0.16: the chat window is open — the question goes into it (inline «إي» / «لا»); returns false when not open.
    /// The chat calls the answer back itself.</summary>
    public Func<string, Action<bool>, bool>? InChat { get; set; }

    /// <summary>0.23 bug 18: a question from a link turn goes into «تجربة Claude 🔗» (its own conversation), never her
    /// header or her bubble; false when the chat cannot take it.</summary>
    public Func<string, Action<bool>, bool>? InLink { get; set; }

    /// <summary>"header", "bubble" or "chat" while a question is open, else null (tests and debug-mind).</summary>
    public string? Where { get; private set; }
    public string? Text { get; private set; }

    /// <summary>Test mode: how long a question waits (the UI stage shortens it).</summary>
    public TimeSpan Timeout { get; set; } = Wait;

    /// <summary>How a chat ask ended without his tap (<see cref="Sahar.Core.Chat.ChatAsks.Ended"/>): timeout («ما جاوبت»),
    /// box (2ب: a waiting question went to «الصندوق»), dropped (a moment's turn ended) or closed.</summary>
    public Action<string>? TimedOutInChat { get; set; }

    /// <summary>2ب: a question with a key is on screen now (its approval's two minutes start here).</summary>
    public Action<string>? Shown { get; set; }

    /// <param name="key">2ب: the approval id, so <see cref="Withdraw"/> can take the question away.</param>
    /// <param name="timedOut">2ب: a recorded request's timeout goes here instead of «لا» (a wait moves to the book, a moment expires).</param>
    /// <param name="waits">2ب: a waiting request (its timeout or ended turn sends it to «الصندوق»).</param>
    public void Ask(string question, Action<bool> answer, bool link = false, string? key = null, Action? timedOut = null, bool waits = false, bool whole = false)
    {
        var item = new Item(question, answer, link, key, timedOut, waits, whole);
        if (_current is not null) { _waiting.Enqueue(item); return; }
        Show(item);
    }

    /// <summary>2ب: the question for <paramref name="key"/> goes away unanswered (its turn ended); a queued one never shows.
    /// The chat's ending follows its kind (a wait went to «الصندوق», a moment was dropped).</summary>
    public void Withdraw(string key)
    {
        if (_item?.Key == key && _current is not null) { Finish(false, withdrawn: true); return; }
        var keep = _waiting.Where(i => i.Key != key).ToList();
        _waiting.Clear();
        foreach (var i in keep) _waiting.Enqueue(i);
    }

    /// <summary>0.23: the ask is open now (the work face «عندها سؤال»).</summary>
    public event Action? Opened;

    private void Show(Item item)
    {
        var (question, answer, link, _, _, _, whole) = item;
        if (whole && menu.IsOpen) menu.Close();   // 25/12: the header has no room for all of it, and he answers by what he reads
        int gen = ++_gen;
        _item = item;
        _current = answer;
        Text = question;
        void Done(bool yes)
        {
            if (gen != _gen || _current is null) return;
            Finish(yes);
        }
        if (link && InLink is { } inLink && inLink(question, yes => ui.TryEnqueue(() => Done(yes))))
        {
            Where = "chat";
        }
        else if (menu.IsOpen)
        {
            Where = "header";
            menu.MindAsk(question, Done);
        }
        else if (InChat is { } chat && chat(question, yes => ui.TryEnqueue(() => Done(yes))))
        {
            Where = "chat";
        }
        else
        {
            Where = "bubble";
            Cards.Ask(panel, "ask", question, "إي", "لا", yes => ui.TryEnqueue(() => Done(yes)));
        }
        _timer ??= ui.CreateTimer();
        _timer.Stop();
        _timer.IsRepeating = false;
        _timer.Interval = Timeout;
        _timer.Tick += OnTimeout;
        _timer.Start();
        Log.Write($"mind: ask ({Where}{(link ? ", link" : "")})");
        if (item.Key is { } key) Shown?.Invoke(key);
        Opened?.Invoke();
    }

    private void OnTimeout(DispatcherQueueTimer t, object o)
    {
        t.Tick -= OnTimeout;
        if (_current is null) return;
        Log.Write(_item is { Waits: true, TimedOut: not null } ? "mind: ask timed out (to box)" : "mind: ask timed out (no)");
        Finish(false, timedOut: true);
    }

    private void Finish(bool yes, bool timedOut = false, bool withdrawn = false)
    {
        var answer = _current!;
        var onTimeout = timedOut ? _item?.TimedOut : null;   // a recorded request's own timeout (to the box, or expired)
        bool waits = _item?.Waits == true;
        _current = null;
        _item = null;
        if (_timer is not null) { _timer.Stop(); _timer.Tick -= OnTimeout; }
        if (Where == "header") menu.MindAskEnd();
        else if (Where == "bubble" && panel.Name == "ask") panel.Done();
        else if (Where == "chat") TimedOutInChat?.Invoke(Sahar.Core.Chat.ChatAsks.Ended(waits, timedOut, withdrawn));
        Where = null;
        Text = null;
        _gen++;
        if (withdrawn) Log.Write("mind: ask withdrawn");
        else if (onTimeout is null) Log.Write(yes ? "mind: ask answered yes" : "mind: ask answered no");
        try { if (onTimeout is not null) onTimeout(); else if (!withdrawn) answer(yes); }
        catch (Exception e) { Log.Write($"mind: ask error {e.GetType().Name}"); }
        if (_waiting.Count > 0) Show(_waiting.Dequeue());
    }
}
