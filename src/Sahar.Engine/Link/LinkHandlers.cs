using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using Sahar.Core.Expressions;
using Sahar.Core.Imaging;
using Sahar.Core.Link;
using Sahar.Core.Motion;
using Sahar.Core.Settings;
using Sahar.Engine.Diagnostics;
using Sahar.Engine.Host;
using Sahar.Engine.Menu;
using Sahar.Engine.Surfaces;

namespace Sahar.Engine.Link;

/// <summary>What the link's handlers may reach of her (and nothing else: no settings writer, no store, no tools page).</summary>
internal sealed record LinkDeps(
    Func<SaharSettings> Settings, Func<bool> Hidden, Func<string> Expression, MenuCard Menu, ChatHub Chat,
    Func<Mind.MindEngine?> Mind, Func<nint> StageHwnd, Func<MotionKind, bool> PlayMotion, Action<string> Express,
    Action<TimeSpan> HideFor, Action<string> ChatLine, bool TestMode, Func<bool> Capturable, Func<string>? Heart = null);

/// <summary>
/// 0.21 «باب Claude» spec §4: one handler per catalog tool, registered on <see cref="LinkServer"/> (which has already
/// checked the level and the arguments in Core). Read: status, perf, logs, screenshots of her own windows. Try: a line in
/// «تجربة Claude 🔗», a settings page, a menu item, a motion or expression, the media «جرّب», show/hide. Nothing here
/// writes settings, keys, servers, grants, memory or files.
/// </summary>
internal sealed class LinkHandlers
{
    private readonly LinkServer _door;
    private readonly LinkDeps _d;
    private readonly DateTimeOffset _started = DateTimeOffset.Now;
    private readonly Stopwatch _chatClock = new();
    private string? _chatTurn;          // review I4: the turn Claude's last line started (its reply is matched to it)
    private bool _chatAsked;
    private string? _page;
    private DateTimeOffset _lastOpen = DateTimeOffset.MinValue;

    /// <summary>Review I10: one sahar_chat waits about 25 s; then sahar_chat_wait (each call under 30 s).</summary>
    public const int ChatWait = 25;

    /// <summary>Her 2-hour fall-back timer, held here so it lives as long as the door (a timer nobody holds may be collected
    /// and stop: CI 46249924442 never fell back).</summary>
    public Windows.System.DispatcherQueueTimer? FallBackTimer { get; set; }
    /// <summary>Review I10: the 30 s «طلع» timer, held here for the same reason.</summary>
    public Windows.System.DispatcherQueueTimer? GoneTimer { get; set; }

    /// <summary>The settings app's page on screen (its own report); only an id of the shown pages is kept.</summary>
    public string? SettingsPage
    {
        get => _page;
        set => _page = value is not null && SettingsBridge.Pages.Contains(value) ? value : null;
    }

    public LinkHandlers(LinkServer door, LinkDeps d)
    {
        (_door, _d) = (door, d);
        door.Handle("sahar_status", (_, _) => door.OnUi(Status));
        door.Handle("sahar_perf", Perf);
        door.Handle("sahar_logs", (a, _) => Task.FromResult(Logs(a)));
        door.Handle("sahar_screenshot", Screenshot);
        door.Handle("sahar_windows", (_, _) => door.OnUi(() => Said(LinkWindowList.Text(SettingsLauncher.ExePath))));   // 0.23 bug 13: + pointer, z, who is under it
        // 0.22 heart §9: her heart's state and «ليش؟» (numbers and event names only), to check and tune it.
        door.Handle("sahar_heart", (_, _) => door.OnUi(() => d.Heart is { } heart ? Said(heart()) : Said(LinkWords.NotOpen, ok: false, code: "error")));
        // 0.27 Jarvis (spec §15): her research jobs, JobInfo only (states, counts, codes; never his question). Never starts her brain.
        door.Handle("sahar_jobs", (_, _) => door.OnUi(() => Said(d.Mind()?.LinkJobs() ?? LinkJobs.Text([], mindUp: false, listed: false))));
        door.Handle("sahar_chat", Chat);
        door.Handle("sahar_chat_wait", (a, ct) => _chatTurn is null && !_chatAsked ? Task.FromResult(Said(LinkWords.NoChat))
            : WaitChat(Math.Clamp(Num(a, "seconds") ?? ChatWait, 1, ChatWait), ct));
        door.Handle("sahar_open", (a, _) => door.OnUi(() =>
        {
            // Review M10: at most one every 3 s, and never his keyboard focus.
            var now = DateTimeOffset.Now;
            if (now - _lastOpen < TimeSpan.FromSeconds(3)) return Said(LinkWords.TooSoon, ok: false, code: "refused");
            _lastOpen = now;
            return SettingsLauncher.Open(d.TestMode, Arg(a, "page"), focus: false) ? Said(LinkWords.Done) : Said(LinkWords.NotOpen, ok: false, code: "error");
        }));
        door.Handle("sahar_menu", (a, _) => door.OnUi(() => Menu(Arg(a, "item")!)));
        // Review M6: only the «فرجيني حركاتك» names (Core checked them already; this is the same list).
        door.Handle("sahar_motion", (a, _) => door.OnUi(() =>
            LinkNames.Motion(Arg(a, "name")) is { } kind && d.PlayMotion(kind)
                ? Said(LinkWords.Done) : Said(LinkWords.NotOpen, ok: false, code: "error")));
        door.Handle("sahar_expression", (a, _) => door.OnUi(() =>
        {
            var name = Arg(a, "name");
            if (!LinkNames.IsExpression(name)) return Said("expressions: " + string.Join(",", LinkNames.Expressions), ok: false, code: "bad-args");
            d.Express(name!);
            return Said(LinkWords.Done);
        }));
        door.Handle("sahar_tool_check", ToolCheck);
        door.Handle("sahar_show", (_, _) => door.OnUi(() => { d.HideFor(TimeSpan.Zero); return Said(LinkWords.Done); }));
        door.Handle("sahar_hide", (_, _) => door.OnUi(() => { d.HideFor(TimeSpan.FromHours(1)); return Said(LinkWords.Done); }));
    }

    private static LinkReply Said(string text, bool ok = true, string? code = null) => new(0, ok, text, Code: code);

    private static string? Arg(JsonElement a, string k) =>
        a.ValueKind == JsonValueKind.Object && a.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static int? Num(JsonElement a, string k) =>
        a.ValueKind == JsonValueKind.Object && a.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : null;

    private LinkReply Status()
    {
        var s = _d.Settings();
        var level = LinkLevels.Effective(s, DateTimeOffset.Now);
        var up = DateTimeOffset.Now - _started;
        var chat = _d.Chat;
        var b = new StringBuilder();
        b.Append($"version: {Sahar.Core.CoreInfo.Version}\n");
        b.Append(FormattableString.Invariant($"uptime: {(int)up.TotalHours}h{up.Minutes:00}m\n"));
        b.Append($"door: {level.ToString().ToLowerInvariant()}");
        if (level == LinkLevel.Try && s.LinkTryUntil is { } until) b.Append(CultureInfo.InvariantCulture, $" (until {until.ToLocalTime():HH:mm})");
        b.Append('\n');
        b.Append($"shown: {(_d.Hidden() ? "hidden" : "yes")} expression={_d.Expression()} menu={(_d.Menu.IsOpen ? "open" : "closed")} chat={(chat.IsOpen ? (chat.InLink ? "link" : "other") : "closed")}\n");
        var ms = _d.Menu.State();
        b.Append($"timer={(ms.TimerRunning ? "running" : "off")} hush={(ms.HushOn ? "on" : "off")} quran={(ms.QuranPlaying ? "playing" : "off")}\n");
        b.Append(_d.Mind()?.LinkStatus() ?? "brain: none");
        b.Append("\nmotions: " + string.Join(",", LinkNames.Motions));
        b.Append("\nexpressions: " + string.Join(",", LinkNames.Expressions));
        b.Append("\nmenu: " + string.Join(",", LinkMenu.Working(ms, _d.Menu.Visible, _d.Menu.SettingsAvailable())));
        b.Append("\npages: " + string.Join(",", LinkPages.Allowed));
        return Said(b.ToString());
    }

    private async Task<LinkReply> Perf(JsonElement _, CancellationToken __)
    {
        await _door.OnUi(() => { Diagnostics.Perf.Write(); return true; });
        var text = Tail(Path.Combine(Log.Folder, Sahar.Core.Diagnostics.PerfCounters.File), 400);
        return Said(text.Length > 0 ? text : "-");
    }

    /// <summary>Her own three logs only (they never hold typed text, titles, file names or his name).</summary>
    private static LinkReply Logs(JsonElement a)
    {
        var mindHome = Environment.GetEnvironmentVariable("SAHAR_MIND_HOME") is { Length: > 0 } h ? h : Log.Folder;
        var file = Arg(a, "source") switch
        {
            "mind" => Path.Combine(mindHome, "mind.log"),
            "settings" => Path.Combine(Log.Folder, "settings.log"),
            _ => Log.FilePath,
        };
        var text = Tail(file, Num(a, "lines") ?? 100);
        return Said(text.Length > 0 ? text : "-");
    }

    private static string Tail(string path, int lines)
    {
        try
        {
            if (!File.Exists(path)) return "";
            using var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            if (f.Length > 256 * 1024) f.Seek(-256 * 1024, SeekOrigin.End);
            using var r = new StreamReader(f, Encoding.UTF8);
            return string.Join('\n', r.ReadToEnd().Split('\n').TakeLast(lines + 1)).Trim();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return ""; }
    }

    /// <summary>Review I3, I5, M5: what may be photographed is decided in Core before, and checked again after, the picture
    /// is drawn; anything that changed in between drops it. The settings window is asked itself which page it draws.</summary>
    private async Task<LinkReply> Screenshot(JsonElement a, CancellationToken _)
    {
        var surface = Arg(a, "surface") ?? "";
        var chat = _d.Chat;
        bool settings = surface == "settings";
        nint hwnd = settings ? LinkShots.FindOwned(LinkShots.SettingsClass, null, SettingsLauncher.ExePath) : 0;
        // Review I5: a window that does not say which page it draws (drawing one, hung, an old app) is private.
        string? page = settings && hwnd != 0 ? LinkShots.SettingsPage(hwnd) ?? "-" : null;
        var before = await _door.OnUi(() => (Why: Why(surface, page), Key: Key(surface)));
        if (before.Why is { } why) return Said(why, ok: false, code: "refused");
        if (!settings) hwnd = surface == "chat" ? LinkShots.FindOwned(LinkShots.SurfaceClass, LinkShots.ChatTitle, SettingsLauncher.ExePath) : await _door.OnUi(_d.StageHwnd);
        var png = LinkShots.Capture(hwnd);
        if (png is null) return Said(LinkWords.NotOpen, ok: false, code: "refused");
        string? pageAfter = settings ? LinkShots.SettingsPage(hwnd) ?? "-" : null;
        var after = await _door.OnUi(() => (Why: Why(surface, pageAfter), Key: Key(surface)));
        if (after.Why is { } late) return Said(late, ok: false, code: "refused");
        if (after.Key != before.Key || pageAfter != page) return Said(LinkWords.NotOpen, ok: false, code: "refused");   // it changed under the picture
        var size = Png.Size(png)!.Value;
        return new LinkReply(0, true, FormattableString.Invariant($"{surface} {size.Width}x{size.Height}"), Convert.ToBase64String(png));
    }

    private string? Why(string surface, string? page) =>
        LinkScreens.Why(surface, _d.Capturable(), _d.Hidden(), _d.Menu.IsOpen, _d.Chat.OnLinkThread, _d.Chat.IsOpen, page);

    /// <summary>What the surface shows (a change between before and after drops the picture).</summary>
    private string Key(string surface) => surface switch
    {
        "chat" => _d.Chat.ShownKey,
        "menu" => _d.Menu.IsOpen + "|" + _d.Hidden() + "|" + _d.Menu.Asking,
        "body" => _d.Hidden().ToString(),
        _ => "",
    };

    /// <summary>A line in «تجربة Claude 🔗» as if typed there (he watches it), then her final line, route and time.</summary>
    /// <summary>A line in «تجربة Claude 🔗» as if typed there (he watches it), then her final line, route and time. Review I4:
    /// never over his window open on another conversation, never while a turn of hers runs (his is never cancelled), and
    /// the answer is the one to this line's own turn.</summary>
    private async Task<LinkReply> Chat(JsonElement a, CancellationToken ct)
    {
        var text = Arg(a, "text")!.Trim();
        var start = await _door.OnUi<(string? Busy, string? Turn, string? Fast)>(() =>
        {
            var chat = _d.Chat;
            var mind = _d.Mind();
            if ((LinkTurns.Busy(chat.IsOpen, chat.InLink, mind?.TurnRunning == true, chat.Typing, chat.AskPending, _d.Menu.Asking)
                ?? (chat.OpenLink() ? null : "window")) is { } why)
            {
                Log.Write($"chat: link busy ({why})");   // which check held it (UI find round 4), a code only
                return (LinkWords.Busy, null, null);
            }
            int since = chat.LinkCount;
            chat.ForLink(() => chat.Mine(text));
            _chatClock.Restart();
            Log.Write($"chat: sent ({text.Length} chars, link)");
            var before = mind?.LinkTurnId;
            _d.ChatLine(text);   // the fast path answers now; or her brain takes a turn
            var turn = mind?.LinkTurnId;
            if (turn is not null && turn != before) return (null, turn, null);
            return (null, null, chat.LinkLineAfter(since + 1) ?? "-");
        });
        if (start.Busy is { } busy) return Said(busy, ok: false, code: "refused");
        _chatAsked = true;
        _chatTurn = start.Turn;
        if (start.Fast is { } fast) return Said(fast + FormattableString.Invariant($"\n\n— route: fast, {_chatClock.ElapsedMilliseconds} ms"));
        return await WaitChat(ChatWait, ct);
    }

    private async Task<LinkReply> WaitChat(int seconds, CancellationToken ct)
    {
        if (_chatTurn is not { } turn) return Said(LinkWords.NoChat);
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (true)
        {
            var r = await _door.OnUi(() => _d.Mind()?.LinkReply(turn));
            if (r is not { } now) return Said(LinkWords.NotOpen, ok: false, code: "error");
            if (now.Done) return Said(now.Text + FormattableString.Invariant($"\n\n— route: {now.Route}, {_chatClock.ElapsedMilliseconds} ms"));
            if (now.Asking) return Said(LinkWords.Waiting);
            if (DateTime.UtcNow >= until) return Said(LinkWords.NoReplyYet + " — sahar_chat_wait");
            await Task.Delay(250, ct);
        }
    }

    /// <summary>0.21.1: one of the menu's working commands, pressed through its command path (never by clicking a card
    /// that closes as soon as Claude's window is in front). A list item (timer, play…) answers its options.</summary>
    private LinkReply Menu(string item)
    {
        // Review C1: never while she waits for his yes/no (on the card, in the chat, or her brain's ask), and only her own
        // items (Core's list: never ask-*, send, chat or the fact line).
        if (_d.Menu.Asking || _d.Chat.AskPending || _d.Mind()?.Asking == true) return Said(LinkWords.Asking, ok: false, code: "refused");
        if (!LinkMenu.IsAllowed(item)) return Said(LinkWords.Unknown, ok: false, code: "bad-args");
        if (_d.Hidden()) return Said(LinkWords.NotOpen, ok: false, code: "refused");
        var state = _d.Menu.State();
        var working = LinkMenu.Working(state, _d.Menu.Visible, _d.Menu.SettingsAvailable());
        if (!working.Contains(item))
        {
            var options = LinkMenu.Options(item, state);
            return options is { Count: > 0 }
                ? Said($"{item} opens a list: press one of {string.Join(",", options.Where(working.Contains))}", ok: false, code: "bad-args")
                : Said("items: " + string.Join(",", working), ok: false, code: "bad-args");
        }
        _d.Menu.Command(item);
        return Said(LinkWords.Done);
    }

    private async Task<LinkReply> ToolCheck(JsonElement a, CancellationToken ct)
    {
        var kind = Arg(a, "kind")!;
        var before = await _door.OnUi(() => _d.Mind()?.ToolTest(kind));
        if (before is null || !await _door.OnUi(() => _d.Mind()?.ToolCheck(kind) == true)) return Said(LinkWords.NotOpen, ok: false, code: "error");
        for (int i = 0; i < 120; i++)
        {
            await Task.Delay(250, ct);
            var now = await _door.OnUi(() => _d.Mind()?.ToolTest(kind));
            if (now is { } n && n.Seq != before.Value.Seq && n.Code is { } code && code != "checking") return Said($"{kind}: {code}");
        }
        return Said(LinkWords.NoReplyYet);
    }
}
