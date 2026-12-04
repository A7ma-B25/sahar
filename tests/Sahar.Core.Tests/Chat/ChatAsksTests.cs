using Sahar.Core.Chat;

namespace Sahar.Core.Tests.Chat;

public class ChatAsksTests
{
    /// <summary>UI find round 5 (CI 47325599081): the door said «مشغولة» (chat: link busy (ask)) for 20 s and nothing named the
    /// yes/no that held it. The chat's ask now logs who opened it and how it ended: fixed codes, never the question.</summary>
    [Fact]
    public void Lines_NameTheOwnerAndTheEnd_CodesOnly()
    {
        Assert.Equal("chat: ask open (mind)", ChatAsks.OpenLine(ChatAsks.Mind));
        Assert.Equal("chat: ask open (card)", ChatAsks.OpenLine(ChatAsks.Card));
        Assert.Equal("chat: ask open (suggest)", ChatAsks.OpenLine(ChatAsks.Suggest));
        Assert.Equal("chat: ask open (link)", ChatAsks.OpenLine(ChatAsks.Link));
        Assert.Equal("chat: ask open (other)", ChatAsks.OpenLine("بدك نزّل عقلي؟"));
        foreach (var end in new[] { "yes", "no", "timeout", "closed" }) Assert.Equal($"chat: ask end ({end})", ChatAsks.EndLine(end));
        Assert.Equal("chat: ask end (other)", ChatAsks.EndLine("https://x.example/"));
    }
}
