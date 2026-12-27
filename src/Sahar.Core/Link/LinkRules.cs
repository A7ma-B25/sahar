using Sahar.Core.Life;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Motion;

namespace Sahar.Core.Link;

/// <summary>0.21 review C1: the menu items Claude may press. Never her yes/no (<c>ask-*</c>), never his half-typed line
/// (<c>send</c>, <c>chat</c>), never the fact line, his notes or his clipboard history.</summary>
public static class LinkMenu
{
    public static IReadOnlyList<string> Allowed { get; } =
    [
        "play", "dnd", "hide", "timer", "listen", "settings", "back",
        "game-chase", "game-hide", "game-ball", "game-stars", "play-random",
        "dnd-30", "dnd-60", "dnd-120", "dnd-on",
        "timer-5", "timer-15", "timer-25", "timer-45", "timer-cancel",
        "music", "music-prev", "music-toggle", "music-next", "quran", "quran-stop",
    ];

    public static bool IsAllowed(string? id) => id is not null && Allowed.Contains(id, StringComparer.Ordinal);

    /// <summary>0.21.1: the items that open a list on the card (pressing one does nothing by itself).</summary>
    public static IReadOnlyList<string>? Options(string head, Menu.MenuState s) =>
        Menu.MenuCatalog.Drill(head, s) is { } d ? d.Options.Select(o => o.Id).Where(IsAllowed).ToList() : null;

    /// <summary>0.21.1: the commands that work now — the leaves of the shown items (a drill's options, the hushed tile,
    /// «بغفى شوي», settings when it can open), only from <see cref="Allowed"/>. Pressed straight through the menu's command
    /// path, never by clicking a card that Claude's window in front would close.</summary>
    public static IReadOnlyList<string> Working(Menu.MenuState s, IReadOnlySet<string> visible, bool settingsAvailable)
    {
        var ids = new List<string>();
        void Leaves(string id)
        {
            if (Menu.MenuCatalog.Drill(id, s) is not { } d) { ids.Add(id); return; }
            foreach (var o in d.Options) Leaves(o.Id);
        }
        foreach (var id in new[] { "play", "dnd", "hide", "timer", "listen" })
            if (visible.Contains(id)) Leaves(id);
        if (settingsAvailable) ids.Add("settings");
        return ids.Where(IsAllowed).Distinct().ToList();
    }
}

/// <summary>0.21 review M6: only the «فرجيني حركاتك» names — her play moves and her expressions (never an internal kind
/// such as Goodbye or StartupEntry, never a number).</summary>
public static class LinkNames
{
    public static IReadOnlyList<string> Motions { get; } =
        [.. Showcase.PlayPicks.Select(k => k.ToString()), .. HeartMoves.All.Select(m => m.Kind.ToString()),   // 0.22: her heart's moves too
         .. SheetMoves.All.Select(m => m.Kind.ToString())];   // 0.25: the sheets' moves
    public static IReadOnlyList<string> Expressions { get; } =
        Showcase.Steps.Where(s => s.Kind == ShowcaseKind.Expression).Select(s => s.Id).ToList();

    public static MotionKind? Motion(string? name) =>
        name is not null && Motions.Contains(name, StringComparer.Ordinal) ? Enum.Parse<MotionKind>(name) : null;

    public static bool IsExpression(string? name) => name is not null && Expressions.Contains(name, StringComparer.Ordinal);
}

/// <summary>0.21 review I1, I2, I4, M2, M3: how a line of «تجربة Claude 🔗» differs from his own.</summary>
public static class LinkTurns
{
    /// <summary>A link line is never a draft (his style, his messages, his name).</summary>
    public static bool MayDraft(bool link, bool draftAsk) => !link && draftAsk;

    /// <summary>Her decision for a call in a link turn: his MCP servers never; anything she would just do, she asks him on
    /// screen first (his own grants are his, not Claude's). 24/12: under «محلي فقط» only his own words are the leave for a research, never
    /// Claude's.</summary>
    public static Verdict Decide(Verdict v, bool link, ToolSource source, bool localOnly = false) =>
        !link ? v : source == ToolSource.Mcp || source == ToolSource.Hermes && localOnly ? Verdict.Refuse : v == Verdict.Act ? Verdict.Ask : v;

    /// <summary>She talks to Claude, not to him (no name of his, no gendered address).</summary>
    public static MindAddress Address(MindAddress? his, bool link) =>
        link ? new MindAddress(Settings.Gender.Unknown, "Claude") : his ?? new MindAddress(Settings.Gender.Unknown, null);

    /// <summary>The tools a link turn may see: no MCP tool at all, nothing that brings back his content (Claude is online:
    /// 2ج spec §2, not even with his yes); the picture and voice always ask him. 2د spec §2: no department run and no exam
    /// («طلب شغل من باب Claude» is not a goal), nor the seven: of what runs long in her Mind, only research.start.</summary>
    public static IReadOnlyList<ToolSpec> Tools(IReadOnlyList<ToolSpec> tools, bool link) =>
        !link ? tools : tools.Where(t => t.Source != ToolSource.Mcp && !t.HisContent && (t.Source != ToolSource.Hermes || t.Name == ResearchTool.Name)).Select(t => t.Source == ToolSource.Media ? t with { Grant = ToolGrant.Ask } : t).ToList();

    /// <summary>Claude may start a line only when his window is not on another conversation and nothing is running (his
    /// turn is never cancelled by Claude's).</summary>
    public static bool MayChat(bool windowOpen, bool windowOnLink, bool turnRunning) => !turnRunning && (!windowOpen || windowOnLink);

    /// <summary>UI find round 4: what holds Claude's line («مشغولة»), as a log code: his window on his own conversation, a
    /// turn of hers, her typing row, a yes/no in the chat or on her card; null: it may go now.</summary>
    public static string? Busy(bool windowOpen, bool windowOnLink, bool turnRunning, bool typing, bool chatAsk, bool cardAsk) =>
        !MayChat(windowOpen, windowOnLink, false) ? "window" : turnRunning ? "turn" : typing ? "typing" : chatAsk ? "ask" : cardAsk ? "card" : null;
}

/// <summary>0.21 review I10: one quiet line per real visit — no line for a reconnect within 30 s, and «طلع» only after 30 s
/// away.</summary>
public sealed class LinkPresence
{
    public static readonly TimeSpan Quiet = TimeSpan.FromSeconds(30);
    private DateTimeOffset? _left;
    private bool _away = true;   // nothing said yet: the first connect says hello

    /// <summary>A client connected: true when she says she sees Claude.</summary>
    public bool Connected()
    {
        bool say = _away;
        _left = null;
        _away = false;
        return say;
    }

    public void Left(DateTimeOffset now) => _left = now;

    /// <summary>Called now and then: true once, when Claude has been gone 30 s.</summary>
    public bool Gone(DateTimeOffset now)
    {
        if (_left is not { } at || now - at < Quiet) return false;
        _left = null;
        _away = true;
        return true;
    }
}

/// <summary>0.21 review I3, I5, M5: whether a surface may be photographed now (null) or her refusal.</summary>
public static class LinkScreens
{
    public static string? Why(string surface, bool capturable, bool hidden, bool menuOpen, bool chatOnLinkThread, bool chatOpen,
        string? settingsPage)
    {
        if (!capturable) return LinkWords.NoCapture;
        return surface switch
        {
            "body" => hidden ? LinkWords.NotOpen : null,
            "menu" => menuOpen && !hidden ? null : LinkWords.NotOpen,
            "chat" => !chatOpen ? LinkWords.NotOpen : chatOnLinkThread ? null : LinkWords.NotLinkChat,
            _ => settingsPage is null ? LinkWords.NotOpen : LinkPages.IsAllowed(settingsPage) ? null : LinkWords.Private,
        };
    }
}

/// <summary>0.21 review M1, 0.21.1: Sahar.Link talks only to her own engine — the pipe's server process must run
/// Sahar.Engine.exe from her install location (the MCPB extension runs Sahar.Link from Claude's own extensions folder)
/// or from Sahar.Link's own folder (the portable zip, a hand-made setup). Never a pipe another program made first.</summary>
public static class LinkTrust
{
    public const string EngineExe = "Sahar.Engine.exe";

    /// <summary>HKCU: Inno Setup's uninstall key for her AppId; its <c>InstallLocation</c> is her folder.</summary>
    public static string UninstallKey => @"Software\Microsoft\Windows\CurrentVersion\Uninstall\" + Update.UpdateRules.InstallerAppId + "_is1";

    /// <summary>Her install folder: the uninstall key's InstallLocation, else the setup's default
    /// <c>%LOCALAPPDATA%\Programs\Sahar</c>.</summary>
    public static string InstallFolder(string? installLocation, string localAppData) =>
        !string.IsNullOrWhiteSpace(installLocation) ? installLocation.Trim() : System.IO.Path.Combine(localAppData, "Programs", "Sahar");

    public static bool Server(string? serverExe, string linkFolder, string? installFolder) =>
        Is(serverExe, linkFolder) || Is(serverExe, installFolder);

    private static bool Is(string? serverExe, string? folder)
    {
        if (string.IsNullOrEmpty(serverExe) || string.IsNullOrWhiteSpace(folder)) return false;
        try
        {
            var want = System.IO.Path.GetFullPath(System.IO.Path.Combine(folder, EngineExe));
            return string.Equals(System.IO.Path.GetFullPath(serverExe), want, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or System.IO.PathTooLongException) { return false; }
    }
}
