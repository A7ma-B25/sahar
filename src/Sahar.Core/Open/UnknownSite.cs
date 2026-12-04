using Sahar.Core.Find;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Hands;
using Sahar.Core.Text;

namespace Sahar.Core.Open;

/// <summary>0.32.1 A5 (spec §12.4): «افتحي X» for a site not in her hidden list. One search; the first https public hit
/// that is surely that site, opened at its front page. A Latin name: one part of the host (dashes dropped) is exactly the
/// name, so «paypa1.com» or «paypal-login.xyz» never win for «paypal». An Arabic name has no Latin host: the title holds it
/// and the hit is the site's front page. Null = not sure (she opens the search page instead). Pure.</summary>
public static class UnknownSite
{
    public static string? Best(string name, IReadOnlyList<SearchHit> hits)
    {
        bool arabic = name.Any(ch => ch is >= '؀' and <= 'ۿ');
        var said = arabic ? ArabicFold.Fold(name) : new string([.. name.ToLowerInvariant().Where(char.IsAsciiLetterOrDigit)]);
        if (said.Count(char.IsLetterOrDigit) < 3) return null;
        foreach (var h in hits)
        {
            if (HandsRules.HttpsUrl(h.Url) is not { } url || !UrlGuard.PublicHost(url)) continue;
            var u = new Uri(url);
            bool sure = arabic
                ? u.AbsolutePath == "/" && u.Query.Length == 0 && ArabicFold.Fold(h.Title).Contains(said, StringComparison.Ordinal)
                : u.Host.ToLowerInvariant().Split('.').Any(part => part.Replace("-", "") == said);
            if (sure) return $"https://{u.Host}/";
        }
        return null;
    }
}
