using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Protocol;

namespace Sahar.Core.Mind.Tools;

/// <summary>0.32.1 E4 (spec §12.2): a line of his with no fixed word reaches «دوّري» and «افتحي» through the brain. Offered
/// only in a turn of his own line (typed or spoken on the laptop), never with page text in it, never from Claude's door,
/// Telegram, a routine, an initiative or a find turn. The engine checks every call again (<see cref="Allowed"/>). Pure.</summary>
public static class FindTools
{
    public const string Find = "web.find", Open = "app.find.open";

    private static readonly IReadOnlyList<ToolSpec> Both =
    [
        new(Find, "دوري بالنت وجاوبيه مع روابط (question = سؤالو بكلماتو؛ chrome = true بس إذا طلب بكرومو)",
            [new("question", ArgType.String, MaxLength: Hands.HandsCatalog.QueryMax), new("chrome", ArgType.Bool, Required: false)], ActionClass.A),
        new(Open, "افتحي برنامج أو موقع بالاسم يلي قالو", [new("name", ArgType.String, MaxLength: Hands.HandsCatalog.NameMax)], ActionClass.A),
    ];

    public static IReadOnlyList<ToolSpec> ToolsFor(MindMsg turn, bool pageText) =>
        turn.Source is "chat" or "voice" && turn.Link != true && turn.Outside != true && turn.Op is null && !pageText ? Both : [];

    /// <summary>The engine's check of a call: <paramref name="kind"/> is how the turn started; <paramref name="tainted"/> =
    /// it already read something untrusted (a page, a file name, his clipboard).</summary>
    public static bool Allowed(string kind, bool link, bool tainted) => kind is "chat" or "voice" && !link && !tainted;

    /// <summary>What the brain's «افتحي» may open: read as his «افتحي name» (Lane A), but a link only when he typed it in
    /// this turn (0.23 spec §5, <see cref="Hands.HandsRules.FromHim"/>). Null = refused.</summary>
    public static Sahar.Core.Open.OpenTarget? OpenFor(string name, IReadOnlyList<string> hisLinks, bool tainted) =>
        Sahar.Core.Open.OpenAsk.Parse("افتحي " + name) is { } t && (t.What != Sahar.Core.Open.OpenWhat.Link || Hands.HandsRules.FromHim(t.Text, hisLinks, tainted)) ? t : null;
}
