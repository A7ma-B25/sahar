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
}

/// <summary>0.21 review M6: only the «فرجيني حركاتك» names — her play moves and her expressions (never an internal kind
/// such as Goodbye or StartupEntry, never a number).</summary>
public static class LinkNames
{
    public static IReadOnlyList<string> Motions { get; } = Showcase.PlayPicks.Select(k => k.ToString()).ToList();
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
    /// screen first (his own grants are his, not Claude's).</summary>
    public static Verdict Decide(Verdict v, bool link, ToolSource source) =>
        !link ? v : source == ToolSource.Mcp ? Verdict.Refuse : v == Verdict.Act ? Verdict.Ask : v;

    /// <summary>She talks to Claude, not to him (no name of his, no gendered address).</summary>
    public static MindAddress Address(MindAddress? his, bool link) =>
        link ? new MindAddress(Settings.Gender.Unknown, "Claude") : his ?? new MindAddress(Settings.Gender.Unknown, null);

    /// <summary>The tools a link turn may see: no MCP tool at all; the picture and voice always ask him.</summary>
    public static IReadOnlyList<ToolSpec> Tools(IReadOnlyList<ToolSpec> tools, bool link) =>
        !link ? tools : tools.Where(t => t.Source != ToolSource.Mcp).Select(t => t.Source == ToolSource.Media ? t with { Grant = ToolGrant.Ask } : t).ToList();

    /// <summary>Claude may start a line only when his window is not on another conversation and nothing is running (his
    /// turn is never cancelled by Claude's).</summary>
    public static bool MayChat(bool windowOpen, bool windowOnLink, bool turnRunning) => !turnRunning && (!windowOpen || windowOnLink);
}

/// <summary>0.21 review I10: one quiet line per real visit — no line for a reconnect within 30 s, and «طلع» only after 30 s
/// away.</summary>
public sealed class LinkPresence
{
    public static readonly TimeSpan Quiet = TimeSpan.FromSeconds(30);
    private DateTimeOffset? _left;
    private bool _away = true;   // nothing said yet: the first connect says hello

    /// <summary>A client connected: true when she says she sees Claude.</summary>
    public bool Connected(DateTimeOffset now)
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

/// <summary>0.21 review M1: Sahar.Link talks only to her own engine — the pipe's server process must run Sahar.Engine.exe
/// from Sahar.Link's own folder (never a pipe another program made first).</summary>
public static class LinkTrust
{
    public const string EngineExe = "Sahar.Engine.exe";

    public static bool Server(string? serverExe, string linkFolder)
    {
        if (string.IsNullOrEmpty(serverExe) || string.IsNullOrEmpty(linkFolder)) return false;
        try
        {
            var want = System.IO.Path.GetFullPath(System.IO.Path.Combine(linkFolder, EngineExe));
            return string.Equals(System.IO.Path.GetFullPath(serverExe), want, StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is ArgumentException or NotSupportedException or System.IO.PathTooLongException) { return false; }
    }
}
