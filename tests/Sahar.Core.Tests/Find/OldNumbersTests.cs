using Sahar.Core.Chat;

namespace Sahar.Core.Tests.Find;

/// <summary>0.32.1: the new kinds go last; chats and logs keep the old numbers.</summary>
public class OldNumbersTests
{
    [Fact]
    public void ChatKind_OldNumbersUnchanged()
    {
        Assert.Equal(0, (int)ChatKind.Empty);
        Assert.Equal(12, (int)ChatKind.ScreenLook);
        Assert.Equal([ChatKind.Open, ChatKind.Find, ChatKind.FindStop], Enum.GetValues<ChatKind>()[13..]);
    }

    [Fact]
    public void ChatLine_OldNumbersUnchanged()
    {
        Assert.Equal(0, (int)ChatLine.Text);
        Assert.Equal(7, (int)ChatLine.Research);
        Assert.Equal(8, (int)ChatLine.Find);
    }
}
