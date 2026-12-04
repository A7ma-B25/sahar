namespace Sahar.Core.Chat;

/// <summary>UI find round 5: the engine log when a yes/no opens in the chat window (its owner: her brain's ask, a card's
/// question, the «أونلاين أحلى» suggestion, a link turn's ask) and how it ended. Fixed codes only, never the question.</summary>
public static class ChatAsks
{
    public const string Mind = "mind", Card = "card", Suggest = "suggest", Link = "link";

    public static string OpenLine(string owner) => $"chat: ask open ({Known(owner, Mind, Card, Suggest, Link)})";

    /// <summary><paramref name="how"/>: yes | no (his tap), timeout, closed (ended without a tap: replaced, forgotten).</summary>
    public static string EndLine(string how) => $"chat: ask end ({Known(how, "yes", "no", "timeout", "closed")})";

    private static string Known(string x, params string[] codes) => codes.Contains(x) ? x : "other";
}
