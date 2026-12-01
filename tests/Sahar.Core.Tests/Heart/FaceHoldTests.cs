using Sahar.Core.Heart;

namespace Sahar.Core.Tests.Heart;

/// <summary>0.26.1 (#5): her face holds a feeling for at least a minute; the heart's numbers are not touched.</summary>
public sealed class FaceHoldTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 1, 20, 33, 49, TimeSpan.FromHours(3));

    [Fact]
    public void SixFlipsIn16s_ChangesAtMostOnce()
    {
        var hold = new FaceHold(TimeSpan.FromSeconds(60), 0.15f);
        // The owner's log: surprised, laughing, surprised, hot, surprised, hot (20:33:49 .. 20:34:05).
        (string Face, int Sec)[] log = [("surprised", 0), ("laughing", 1), ("surprised", 2), ("hot", 6), ("surprised", 7), ("hot", 16)];
        string? shown = null;
        int changes = 0;
        foreach (var (face, sec) in log)
        {
            var next = hold.Next(face, 0.9f, 0.3f, T0.AddSeconds(sec));
            if (next != shown) changes++;
            shown = next;
        }
        Assert.True(changes <= 1, $"changed {changes} times");
        Assert.Equal("surprised", shown);
    }

    [Fact]
    public void AfterHold_StrongerWins()
    {
        var hold = new FaceHold(TimeSpan.FromSeconds(60), 0.15f);
        Assert.Equal("surprised", hold.Next("surprised", 0.8f, 0f, T0));
        Assert.Equal("laughing", hold.Next("laughing", 0.8f * 1.2f, 0.8f, T0.AddSeconds(60)));   // +20% ≥ 15%
        Assert.Equal("laughing", hold.Next("hot", 0.9f, 0.96f, T0.AddSeconds(125)));             // not stronger: stays
        Assert.Equal("laughing", hold.Next("laughing", 0.96f, 0.96f, T0.AddSeconds(200)));
    }

    [Fact]
    public void WithinHold_MuchStrongerStillWaits()
    {
        var hold = new FaceHold(TimeSpan.FromSeconds(60), 0.15f);
        hold.Next("surprised", 0.4f, 0f, T0);
        Assert.Equal("surprised", hold.Next("laughing", 1.0f, 0.4f, T0.AddSeconds(59)));
        Assert.Equal("laughing", hold.Next("laughing", 1.0f, 0.4f, T0.AddSeconds(60)));
    }

    [Fact]
    public void Calm_ObeysTheSameHold_AndResetClearsAtOnce()
    {
        var hold = new FaceHold();
        hold.Next("hot", 0.8f, 0f, T0);
        Assert.Equal("hot", hold.Next(null, 0.1f, 0.5f, T0.AddSeconds(30)));
        Assert.Null(hold.Next(null, 0.1f, 0.3f, T0.AddSeconds(61)));
        hold.Next("hot", 0.8f, 0f, T0.AddSeconds(70));
        hold.Reset();
        Assert.Equal("sad", hold.Next("sad", 0.5f, 0f, T0.AddSeconds(71)));   // a fresh start adopts at once
    }
}
