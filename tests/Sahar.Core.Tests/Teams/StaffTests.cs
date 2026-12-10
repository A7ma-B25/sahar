using Sahar.Core.Teams;

namespace Sahar.Core.Tests.Teams;

/// <summary>2د spec §4.1: the seven staff of the research department, loaded from embedded files.</summary>
public sealed class StaffTests
{
    private static readonly string[] Files =
    [
        "research/research-synthesist.md", "academic/academic-historian.md", "academic/academic-geographer.md",
        "academic/academic-anthropologist.md", "academic/academic-narratologist.md", "academic/academic-psychologist.md",
        "academic/academic-statistician.md",
    ];

    [Fact]
    public void Registry_HasTheSeven_OneLeader()
    {
        Assert.Equal(7, StaffRegistry.All.Count);
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], StaffRegistry.All.Select(s => s.Id));
        Assert.Equal(7, StaffRegistry.Of(StaffRegistry.Research).Count);
        Assert.Equal(1, StaffRegistry.Leader(StaffRegistry.Research).Id);
        Assert.Single(StaffRegistry.All, s => s.Leader);
        Assert.Equal([StaffRegistry.Research], StaffRegistry.Departments);
        Assert.Equal(3, StaffRegistry.Get(3)!.Id);
        Assert.Null(StaffRegistry.Get(8));
    }

    [Fact]
    public void Registry_EverySourceIsAgencyAgentsMit()
    {
        foreach (var s in StaffRegistry.All)
        {
            Assert.Equal("msitarzewski/agency-agents", s.Source.Project);
            Assert.Equal("MIT", s.Source.License);
            Assert.Equal(Files[s.Id - 1], s.Source.File);
            Assert.Equal(["research"], s.Tools);
        }
    }

    [Fact]
    public void Registry_LinesAreArabicAndShort()
    {
        foreach (var s in StaffRegistry.All)
        {
            Assert.Contains(s.Line, c => c is >= '؀' and <= 'ۿ');
            Assert.DoesNotContain(s.Line, char.IsAsciiLetter);
            Assert.True(s.Line.Length <= 160);
        }
        Assert.Equal(7, StaffRegistry.All.Select(s => s.Line).Distinct().Count());
    }

    [Fact]
    public void Working_FollowsResearchOffered()
    {
        Assert.All(StaffRegistry.All, s => Assert.True(StaffRegistry.Working(s, true)));
        Assert.All(StaffRegistry.All, s => Assert.False(StaffRegistry.Working(s, false)));
    }
}
