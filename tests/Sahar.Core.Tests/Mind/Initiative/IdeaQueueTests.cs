using Sahar.Core.Mind.Initiative;

namespace Sahar.Core.Tests.Mind.Initiative;

/// <summary>0.26 (bug 16): the ideas from her day review — at most 3 a day, each used once, gone after 12 hours.</summary>
public class IdeaQueueTests
{
    private static readonly DateTimeOffset T = new(2026, 12, 10, 21, 30, 0, TimeSpan.FromHours(3));

    [Fact]
    public void Ideas_ThreeADay()
    {
        var q = new IdeaQueue();
        q.Add(T, ["a", "b"]);
        q.Add(T.AddHours(1), ["c", "d", "e"]);
        Assert.Equal(["a", "b", "c"], new[] { q.Take(T.AddHours(2))!, q.Take(T.AddHours(2))!, q.Take(T.AddHours(2))! });
        Assert.Null(q.Take(T.AddHours(2)));
        q.Add(T.AddHours(3), ["next day"]);   // 00:30, a new local day
        Assert.Equal("next day", q.Take(T.AddHours(3)));
    }

    [Fact]
    public void Ideas_UsedOnce()
    {
        var q = new IdeaQueue();
        q.Add(T, ["a", " ", ""]);
        Assert.True(q.Any(T));
        Assert.Equal("a", q.Take(T));
        Assert.False(q.Any(T));
        Assert.Null(q.Take(T));
    }

    [Fact]
    public void Ideas_ExpireAfter12h()
    {
        var q = new IdeaQueue();
        q.Add(T, ["a"]);
        Assert.True(q.Any(T.AddHours(11.9)));
        Assert.False(q.Any(T.AddHours(12)));
        Assert.Null(q.Take(T.AddHours(12)));
    }
}
