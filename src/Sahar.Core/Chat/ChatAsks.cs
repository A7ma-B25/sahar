namespace Sahar.Core.Chat;

/// <summary>UI find round 5: the engine log when a yes/no opens in the chat window (its owner: her brain's ask, a card's
/// question, the «أونلاين أحلى» suggestion, a link turn's ask) and how it ended. Fixed codes only, never the question.</summary>
public static class ChatAsks
{
    public const string Mind = "mind", Card = "card", Suggest = "suggest", Link = "link";
    /// <summary>2ب: how a waiting question ended when it went to «الصندوق» (its card timed out or its turn ended).</summary>
    public const string Box = "box";
    /// <summary>2ب: a moment whose turn ended before his tap (he never refused; nothing ran).</summary>
    public const string Dropped = "dropped";

    /// <summary>How a chat ask ended without his tap: a waiting request's timeout or ended turn sends it to the box; a
    /// moment's timeout is «ما جاوبت»; a moment whose turn ended is dropped; anything else (his tap) is closed.</summary>
    public static string Ended(bool waits, bool timedOut, bool withdrawn) =>
        !timedOut && !withdrawn ? "closed" : waits ? Box : timedOut ? "timeout" : Dropped;

    /// <summary>The receipt under an ended ask (<paramref name="answer"/>: yes | no | timeout | box | dropped); the engine agrees the
    /// words at render (Address.ToYou) and adds the time to a yes.</summary>
    public static (string Icon, string Text) Receipt(string answer) => answer switch
    {
        "yes" => ("check", "سمحتلها"),
        "timeout" => ("x", "ما جاوبت، فما عملت شي"),
        Box => ("clock", "بالصندوق، ناطرة جوابك"),
        Dropped => ("x", "انلغى السؤال، فما عملت شي"),
        _ => ("x", "ما سمحتلها"),
    };

    /// <summary>1ج: the chat window takes a question only where he sees it: open, in front, on the conversation it belongs to. A
    /// question already waiting there keeps its place (this one goes above her). A link turn's question keeps its own rule: it
    /// goes into «تجربة Claude 🔗».</summary>
    public static bool Takes(string owner, bool open, bool pending, bool front, bool elsewhere) =>
        open && !pending && (owner == Link || front && !elsewhere);

    public static string OpenLine(string owner) => $"chat: ask open ({Known(owner, Mind, Card, Suggest, Link)})";

    /// <summary><paramref name="how"/>: yes | no (his tap), timeout, closed (ended without a tap: replaced, forgotten), box, dropped.</summary>
    public static string EndLine(string how) => $"chat: ask end ({Known(how, "yes", "no", "timeout", "closed", Box, Dropped)})";

    private static string Known(string x, params string[] codes) => codes.Contains(x) ? x : "other";
}
