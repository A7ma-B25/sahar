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
    public void Margin_ExactlyFifteenPercent_NoSwitch_JustAbove_Switches()
    {
        var hold = new FaceHold(TimeSpan.FromSeconds(60), 0.15f);
        hold.Next("surprised", 0.8f, 0f, T0);
        Assert.Equal("surprised", hold.Next("laughing", 0.8f * 1.15f, 0.8f, T0.AddSeconds(60)));
        Assert.Equal("laughing", hold.Next("laughing", 0.8f * 1.15f + 0.01f, 0.8f, T0.AddSeconds(61)));
    }

    [Fact]
    public void Calm_ObeysTheSameHold()
    {
        var hold = new FaceHold();
        hold.Next("hot", 0.8f, 0f, T0);
        Assert.Equal("hot", hold.Next(null, 0.1f, 0.5f, T0.AddSeconds(30)));
        Assert.Null(hold.Next(null, 0.1f, 0.3f, T0.AddSeconds(61)));
    }

    [Fact]
    public void Idle_IsNotAFeeling_AFaceOverIdleIsImmediate()
    {
        var hold = new FaceHold();
        Assert.Null(hold.Next(null, 0f, 0f, T0));                                  // startup, nothing shown
        Assert.Equal("hot", hold.Next("hot", 0.8f, 0f, T0.AddSeconds(1)));         // immediate
        Assert.Equal("hot", hold.Next(null, 0.1f, 0.8f, T0.AddSeconds(2)));        // feeling -> calm waits
        Assert.Null(hold.Next(null, 0.1f, 0.5f, T0.AddSeconds(61)));
        Assert.Equal("sad", hold.Next("sad", 0.5f, 0f, T0.AddSeconds(62)));        // inside the new hold, still immediate
    }

    [Fact]
    public void Reset_StartsFresh()
    {
        var hold = new FaceHold();
        hold.Next("hot", 0.8f, 0f, T0);
        hold.Reset();
        Assert.Equal("sad", hold.Next("sad", 0.5f, 0f, T0.AddSeconds(1)));
    }

    [Fact]
    public void FaceLead_WithCalmLeading_IsTheStrongestNonCalmFeeling()
    {
        var h = new HeartEngine(Appraisal.Default, T0);
        h.State[Feeling.Calm] = 0.9f;
        h.State[Feeling.Joy] = 0.5f;
        h.State[Feeling.Anger] = 0.4f;
        var view = h.View();
        Assert.Equal(Feeling.Calm, view.Dominant.Feeling);
        Assert.Equal(Feeling.Joy, view.FaceLead.Feeling);
        Assert.Equal(0.5f, view.FaceLead.Value);
        Assert.Equal(view.Face, view.FaceOf(view.FaceLead.Feeling, view.FaceLead.Value));
        // The engine passes FaceLead.Value, so a 0.9 calm cannot make 0.5 -> 0.55 look like a stronger rival.
        var hold = new FaceHold();
        hold.Next(view.Face, view.FaceLead.Value, 0f, T0);
        Assert.Equal(view.Face, hold.Next("rival", 0.55f, view.FaceLead.Value, T0.AddSeconds(60)));
    }
}
