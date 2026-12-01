using Sahar.Core.Jobs;

namespace Sahar.Core.Tests.Jobs;

/// <summary>0.27 Task 11 (spec §7.1): online, else her big local brain, else pause.</summary>
public sealed class BrainChooserTests
{
    [Fact]
    public void Choose_Online_WhenQuotaLeft() =>
        Assert.Equal(JobBrain.Online, BrainChooser.Choose(12, false, true, true));

    [Fact]
    public void Choose_Local_WhenOnlineGone_AndModelAndRamOk()
    {
        Assert.Equal(JobBrain.Local, BrainChooser.Choose(11, false, true, true));
        Assert.Equal(JobBrain.Local, BrainChooser.Choose(25, true, true, true));
    }

    [Fact]
    public void Choose_Null_WhenNoLocalOption()
    {
        Assert.Null(BrainChooser.Choose(0, false, false, true));
        Assert.Null(BrainChooser.Choose(0, true, true, false));
    }
}
