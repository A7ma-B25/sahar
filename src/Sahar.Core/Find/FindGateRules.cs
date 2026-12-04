using Sahar.Core.Chat;
using Sahar.Core.Jobs;
using Sahar.Core.Open;
using Sahar.Core.Settings;

namespace Sahar.Core.Find;

/// <summary>0.32.1 E2: one find of his and what its window was asked for so far.</summary>
public sealed record FindUse(FindRequest R, int Searches = 0, int Renders = 0, int Reads = 0);

/// <summary>0.32.1 E1, E2: where his line goes, who may start a find, and what the Mind may ask the window for. Pure.</summary>
public static class FindGateRules
{
    /// <summary>ok, or why not. Order: Claude's door → «محلي فقط» (not for the page in front of him: nothing is opened or
    /// sent) → the window → her brain → the 2 s gap, taken last so a refused start never uses it.</summary>
    public static string Start(SaharSettings s, FindKind kind, bool link, bool mindReady, bool windowReady, Func<string> take)
    {
        if (link) return FindCode.Refused;
        if (kind != FindKind.ThisPage && !WebRule.Ok(s)) return FindCode.LocalOnly;
        if (!windowReady) return FindCode.NoWindow;
        if (!mindReady) return FindCode.NoBrain;
        return kind == FindKind.ThisPage ? FindCode.Ok : take();
    }

    /// <summary>A <c>browse</c> op of the Mind for this find, counted; null = over its caps or not its kind (refused).</summary>
    public static FindUse? Serve(FindUse u, string op)
    {
        int searches = u.R.Kind == FindKind.Deeper ? 4 : u.R.Kind == FindKind.Hers ? FindLimits.Queries : 0;
        return (op, u.R.Kind) switch
        {
            ("stop", _) => u,
            ("search", _) when u.Searches < searches => u with { Searches = u.Searches + 1 },
            ("render", _) when u.Renders < searches => u with { Renders = u.Renders + 1 },
            ("chrome-search", FindKind.Chrome) when u.Searches < 1 => u with { Searches = 1 },
            ("chrome-read", FindKind.Chrome) when u.Reads < FindLimits.ChromePages => u with { Reads = u.Reads + 1 },
            ("chrome-read", FindKind.ThisPage) when u.Reads < 1 => u with { Reads = 1 },
            _ => null,
        };
    }

    /// <summary>His whole line, after <see cref="ChatCommands.Parse"/>: «افتحي …», a find, or «وقّفي» while a find runs.
    /// Only a line the parser left free (or a greeting with more in it) changes; an old command keeps its kind.
    /// <paramref name="find"/> and <paramref name="stop"/> are FindAsk's answers (lane B3).</summary>
    public static ChatCommand Route(ChatCommand c, string line, FindRequest? find, bool stop)
    {
        if (c.Kind is not (ChatKind.Unknown or ChatKind.Greeting)) return c;
        if (stop) return c with { Kind = ChatKind.FindStop };
        if (OpenAsk.Parse(line) is { } open) return c with { Kind = ChatKind.Open, Open = open };
        return find is null ? c : c with { Kind = ChatKind.Find, Find = find };
    }
}
