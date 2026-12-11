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
        Assert.Equal("chat: ask end (box)", ChatAsks.EndLine(ChatAsks.Box));
    }

    /// <summary>Fixwave F2: a waiting question that went to «الصندوق» read «ما جاوبت، فما عملت شي» (timed out) or «ما سمحتلها»
    /// (its turn ended) in the chat, right beside her line saying it is in the box. Its receipt says it is in the box.</summary>
    [Fact]
    public void Receipt_InTheBox_IsNeitherNoNorTimedOut()
    {
        var (icon, text) = ChatAsks.Receipt(ChatAsks.Box);
        Assert.Contains("بالصندوق", text);
        Assert.NotEqual("x", icon);
        Assert.Equal(("check", "سمحتلها"), ChatAsks.Receipt("yes"));
        Assert.Equal(("x", "ما جاوبت، فما عملت شي"), ChatAsks.Receipt("timeout"));
        Assert.Equal(("x", "ما سمحتلها"), ChatAsks.Receipt("no"));
    }

    /// <summary>Fixwave round 2 (N1): every book-backed moment that timed out read «بالصندوق», and a moment whose turn ended
    /// read «ما سمحتلها» though he never refused. The ending follows the request's kind and how it ended.</summary>
    [Theory]
    [InlineData(true, true, false, ChatAsks.Box)]        // a wait's card timed out: it went to the box
    [InlineData(true, false, true, ChatAsks.Box)]        // a wait's turn ended: it went to the box
    [InlineData(false, true, false, "timeout")]          // a moment timed out: «ما جاوبت»
    [InlineData(false, false, true, ChatAsks.Dropped)]   // a moment's turn ended: dropped, not refused
    [InlineData(false, false, false, "closed")]
    public void Ended_FollowsTheKindAndHowItEnded(bool waits, bool timedOut, bool withdrawn, string how) =>
        Assert.Equal(how, ChatAsks.Ended(waits, timedOut, withdrawn));

    [Fact]
    public void Receipt_Dropped_NeitherRefusedNorInTheBox()
    {
        var (_, text) = ChatAsks.Receipt(ChatAsks.Dropped);
        Assert.DoesNotContain("ما سمحتلها", text);
        Assert.DoesNotContain("بالصندوق", text);
        Assert.Equal("chat: ask end (dropped)", ChatAsks.EndLine(ChatAsks.Dropped));
    }
}
