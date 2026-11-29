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
    Action<TimeSpan> HideFor, Action<string> ChatLine, bool TestMode);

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
    private int _chatSince = -1;
    private string? _page;

    /// <summary>Her 2-hour fall-back timer, held here so it lives as long as the door (a timer nobody holds may be collected
    /// and stop: CI 46249924442 never fell back).</summary>
    public Windows.System.DispatcherQueueTimer? FallBackTimer { get; set; }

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
        door.Handle("sahar_chat", Chat);
        door.Handle("sahar_chat_wait", (a, ct) => _chatSince < 0 ? Task.FromResult(Said(LinkWords.NoChat)) : WaitChat(Num(a, "seconds") ?? 60, ct));
        door.Handle("sahar_open", (a, _) => door.OnUi(() =>
            SettingsLauncher.Open(d.TestMode, Arg(a, "page")) ? Said(LinkWords.Done) : Said(LinkWords.NotOpen, ok: false, code: "error")));
        door.Handle("sahar_menu", (a, _) => door.OnUi(() => Menu(Arg(a, "item")!)));
        door.Handle("sahar_motion", (a, _) => door.OnUi(() =>
            Enum.TryParse<MotionKind>(Arg(a, "name"), ignoreCase: false, out var kind) && Enum.IsDefined(kind) && d.PlayMotion(kind)
                ? Said(LinkWords.Done) : Said("motions: " + string.Join(",", Enum.GetNames<MotionKind>()), ok: false, code: "bad-args")));
        door.Handle("sahar_expression", (a, _) => door.OnUi(() =>
        {
            var preset = ExpressionCatalog.All.FirstOrDefault(e => e.Key == Arg(a, "name"));
            if (preset is null) return Said("expressions: " + string.Join(",", ExpressionCatalog.All.Select(e => e.Key)), ok: false, code: "bad-args");
            d.Express(preset.Key);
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
        b.Append(_d.Mind()?.LinkStatus() ?? "brain: none");
        b.Append("\nmotions: " + string.Join(",", Enum.GetNames<MotionKind>()));
        b.Append("\nexpressions: " + string.Join(",", ExpressionCatalog.All.Select(e => e.Key)));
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

    private async Task<LinkReply> Screenshot(JsonElement a, CancellationToken _)
    {
        var surface = Arg(a, "surface");
        var chat = _d.Chat;
        var (hwnd, why) = await _door.OnUi<(nint, string?)>(() => surface switch
        {
            "body" => _d.Hidden() ? (0, LinkWords.NotOpen) : (_d.StageHwnd(), null),
            "menu" => _d.Menu.IsOpen && !_d.Hidden() ? (_d.StageHwnd(), null) : (0, LinkWords.NotOpen),
            "chat" => !chat.IsOpen ? (0, LinkWords.NotOpen) : !chat.InLink ? (0, LinkWords.NotLinkChat) : (-1, null),
            _ => _page is null ? (0, LinkWords.NotOpen) : !LinkPages.IsAllowed(_page) ? (0, LinkWords.Private) : (-2, null),
        });
        if (why is not null) return Said(why, ok: false, code: "refused");
        if (hwnd == -1) hwnd = LinkShots.FindOwned(LinkShots.SurfaceClass, LinkShots.ChatTitle, SettingsLauncher.ExePath);
        if (hwnd == -2) hwnd = LinkShots.FindOwned(LinkShots.SettingsClass, null, SettingsLauncher.ExePath);
        var png = LinkShots.Capture(hwnd);
        if (png is null) return Said(LinkWords.NotOpen, ok: false, code: "refused");
        var size = Png.Size(png)!.Value;
        return new LinkReply(0, true, FormattableString.Invariant($"{surface} {size.Width}x{size.Height}"), Convert.ToBase64String(png));
    }

    /// <summary>A line in «تجربة Claude 🔗» as if typed there (he watches it), then her final line, route and time.</summary>
    private async Task<LinkReply> Chat(JsonElement a, CancellationToken ct)
    {
        var text = Arg(a, "text")!.Trim();
        await _door.OnUi(() =>
        {
            _d.Chat.OpenLink();
            _d.Chat.Mine(text);
            _chatSince = _d.Chat.LinkCount;
            _chatClock.Restart();
            Log.Write($"chat: sent ({text.Length} chars, link)");
            _d.ChatLine(text);
            return true;
        });
        return await WaitChat(60, ct);
    }

    private async Task<LinkReply> WaitChat(int seconds, CancellationToken ct)
    {
        var until = DateTime.UtcNow.AddSeconds(seconds);
        while (true)
        {
            var since = _chatSince;
            var r = await _door.OnUi(() => _d.Chat.LinkSince(since));
            if (r.Done) return Said(r.Text + FormattableString.Invariant($"\n\n— route: {r.Route}, {_chatClock.ElapsedMilliseconds} ms"));
            if (r.Asking) return Said(LinkWords.Waiting);
            if (DateTime.UtcNow >= until) return Said(LinkWords.NoReplyYet);
            await Task.Delay(250, ct);
        }
    }

    /// <summary>One of the menu's current working items (its open card's buttons).</summary>
    private LinkReply Menu(string item)
    {
        if (_d.Hidden()) return Said(LinkWords.NotOpen, ok: false, code: "refused");
        if (!_d.Menu.IsOpen) _d.Menu.Open("link");
        var d = _d.Menu.Describe();
        int at = d.IndexOf("buttons=", StringComparison.Ordinal);
        var ids = at < 0 ? [] : d[(at + 8)..].Split(';', StringSplitOptions.RemoveEmptyEntries).Select(x => x.Split(':')[0]).ToList();
        if (!ids.Contains(item)) return Said("items: " + string.Join(",", ids), ok: false, code: "bad-args");
        _d.Menu.Press(item);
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
