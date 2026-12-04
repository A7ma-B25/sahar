using Sahar.Core.Jobs;
using Sahar.Core.Mind.Hands;

namespace Sahar.Core.Open;

/// <summary>0.32.1 A3: what «افتحي X» opens. Order: his link → an app with exactly that name → the site table → an app whose
/// name holds his word whole (never a name that only starts like it: «وورد» is not WordPad) → unknown. «موقع …» skips apps;
/// <c>apps</c> null = the Start menu list is not ready (sites still open). Pure.</summary>
public abstract record OpenPick
{
    public sealed record App(string Name) : OpenPick;
    public sealed record Url(string Address, string Said) : OpenPick;
    public sealed record Unknown(string Name) : OpenPick;

    public static OpenPick Choose(OpenTarget t, IReadOnlyList<string>? apps)
    {
        if (t.What == OpenWhat.Link)
            return HandsRules.HttpsUrl(t.Text) is { } link && UrlGuard.PublicHost(link) ? new Url(link, new Uri(link).Host) : new Unknown(t.Text);
        var list = t.What == OpenWhat.AppOrSite ? apps : null;
        if (list is not null && Exact(t.Text, list) is { } app) return new App(app);
        if (Sites.Url(t.Text) is { } site) return new Url(site, t.Text);
        if (list is not null && HandsRules.MatchWhole(t.Text, list) is { } loose) return new App(loose);
        return new Unknown(t.Text);
    }

    /// <summary>The one app named as he said it (or by another of its names); with two, the one spelled the same.</summary>
    private static string? Exact(string said, IReadOnlyList<string> apps)
    {
        var hits = apps.Where(a => HandsRules.IsApp(said, a)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        if (hits.Count == 1) return hits[0];
        var same = hits.Where(a => Text.ArabicFold.Fold(a) == Text.ArabicFold.Fold(said)).ToList();
        return same.Count == 1 ? same[0] : null;
    }
}
