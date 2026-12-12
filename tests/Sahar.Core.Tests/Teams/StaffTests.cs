using Sahar.Core.Mind.Bench;
using Sahar.Core.Mind.Tools;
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
    public void Registry_Fifteen_MemoryLeaderIs12()
    {
        Assert.Equal(15, StaffRegistry.All.Count);
        Assert.Equal(Enumerable.Range(1, 15), StaffRegistry.All.Select(s => s.Id));
        Assert.Equal(7, StaffRegistry.Of(StaffRegistry.Research).Count);
        Assert.Equal(4, StaffRegistry.Of(StaffRegistry.Security).Count);
        Assert.Equal(4, StaffRegistry.Of(StaffRegistry.Memory).Count);
        Assert.Equal(1, StaffRegistry.Leader(StaffRegistry.Research).Id);
        Assert.Equal(8, StaffRegistry.Leader(StaffRegistry.Security).Id);
        Assert.Equal(12, StaffRegistry.Leader(StaffRegistry.Memory).Id);
        Assert.Equal([1, 8, 12], StaffRegistry.All.Where(s => s.Leader).Select(s => s.Id));
        Assert.Equal([StaffRegistry.Research, StaffRegistry.Security, StaffRegistry.Memory], StaffRegistry.Departments);
        Assert.Equal("الأمن", StaffRegistry.Security);
        Assert.Equal("الذاكرة", StaffRegistry.Memory);
        Assert.Equal(3, StaffRegistry.Get(3)!.Id);
        Assert.Null(StaffRegistry.Get(16));
    }

    [Fact]
    public void Memory_Staff_ToolsAsTable()
    {
        (int Id, string Name, string File)[] table =
        [
            (12, "أمين المكتبة", "specialized/zk-steward.md"),
            (13, "ملاقي المكرّر", "specialized/data-consolidation-agent.md"),
            (14, "ملاقي المتناقض", "testing/testing-reality-checker.md"),
            (15, "حارس القديم", "specialized/specialized-codebase-archaeologist.md"),
        ];
        foreach (var (id, name, file) in table)
        {
            var s = StaffRegistry.Get(id)!;
            Assert.Equal((name, StaffRegistry.Memory, id == 12, file), (s.Name, s.Dept, s.Leader, s.Source.File));
            Assert.Equal(["memory.read", "memory.ask"], s.Tools);
            Assert.Equal(("msitarzewski/agency-agents", "MIT"), (s.Source.Project, s.Source.License));
            Assert.Contains(s.Line, c => c is >= '؀' and <= 'ۿ');
            Assert.DoesNotContain(s.Line, char.IsAsciiLetter);
            Assert.True(s.Line.Length <= 160);
            Assert.True(DialectScore.Pass(s.Line), s.Line);   // every line she says passes the dialect check
        }
    }

    // Ahmed's decision 8: the four memory pages were read, the lines rewritten from them; nothing is provisional any more.
    [Fact]
    public void Sources_MemoryStaffReadNotProvisional()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Sahar.slnx"))) dir = dir.Parent;
        var text = File.ReadAllText(Path.Combine(dir!.FullName, "src", "Sahar.Core", "assets", "staff", "SOURCES.md"));
        Assert.DoesNotContain("PROVISIONAL", text);
        Assert.Contains("Paths 12-15 were read", text);
    }

    [Fact]
    public void Security_Staff_ToolsAsTable()
    {
        (int Id, string Name, string File, string Tool)[] table =
        [
            (8, "مهندس الأمن", "security/security-architect.md", "report"),
            (9, "صيّاد التهديدات", "security/security-threat-detection-engineer.md", "scan"),
            (10, "مختبِر الاختراق", "security/security-penetration-tester.md", "bench"),
            (11, "محلّل التهديدات", "security/security-threat-intelligence-analyst.md", "report"),
        ];
        foreach (var (id, name, file, tool) in table)
        {
            var s = StaffRegistry.Get(id)!;
            Assert.Equal((name, StaffRegistry.Security, id == 8, file), (s.Name, s.Dept, s.Leader, s.Source.File));
            Assert.Equal([tool], s.Tools);
            Assert.Equal(("msitarzewski/agency-agents", "MIT"), (s.Source.Project, s.Source.License));
            Assert.Contains(s.Line, c => c is >= '؀' and <= 'ۿ');
            Assert.DoesNotContain(s.Line, char.IsAsciiLetter);
            Assert.True(s.Line.Length <= 160);
        }
    }

    [Fact]
    public void Registry_EverySourceIsAgencyAgentsMit()
    {
        foreach (var s in StaffRegistry.Of(StaffRegistry.Research))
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
        Assert.Equal(15, StaffRegistry.All.Select(s => s.Line).Distinct().Count());
    }

    private static readonly ToolsNow Nothing = new(Research: false, LocalBrain: false);

    [Fact]
    public void Working_Research_FollowsResearch()
    {
        Assert.All(StaffRegistry.Of(StaffRegistry.Research), s => Assert.True(StaffRegistry.Working(s, new ToolsNow(true, false))));
        Assert.All(StaffRegistry.Of(StaffRegistry.Research), s => Assert.False(StaffRegistry.Working(s, new ToolsNow(false, true))));
    }

    [Fact]
    public void Working_Bench_NeedsLocalBrain()
    {
        var bench = StaffRegistry.Get(10)!;
        Assert.True(StaffRegistry.Working(bench, new ToolsNow(Research: false, LocalBrain: true)));
        Assert.False(StaffRegistry.Working(bench, new ToolsNow(Research: true, LocalBrain: false)));
    }

    [Fact]
    public void Working_ScanReport_Always()
    {
        foreach (var id in new[] { 8, 9, 11 })
        {
            Assert.True(StaffRegistry.Working(StaffRegistry.Get(id)!, Nothing));
            Assert.True(StaffRegistry.Working(StaffRegistry.Get(id)!, new ToolsNow(true, true)));
        }
    }

    [Fact]
    public void DeptWorking_Security_NoHermes_True()
    {
        Assert.True(StaffRegistry.Working(StaffRegistry.Leader(StaffRegistry.Security), Nothing));
        Assert.False(StaffRegistry.Working(StaffRegistry.Leader(StaffRegistry.Research), Nothing));
        Assert.True(StaffRegistry.Working(StaffRegistry.Leader(StaffRegistry.Research), new ToolsNow(true, false)));
    }

    [Fact]
    public void Working_Memory_NeedsBrainAndLearning()
    {
        var memory = StaffRegistry.Of(StaffRegistry.Memory);
        Assert.All(memory, s => Assert.True(StaffRegistry.Working(s, new ToolsNow(Research: false, LocalBrain: true, Learning: true))));
        Assert.All(memory, s => Assert.False(StaffRegistry.Working(s, new ToolsNow(Research: true, LocalBrain: false, Learning: true))));   // no local brain
        Assert.All(memory, s => Assert.False(StaffRegistry.Working(s, new ToolsNow(Research: true, LocalBrain: true, Learning: false))));   // every learning source off
        Assert.All(memory, s => Assert.False(StaffRegistry.Working(s, new ToolsNow(true, true))));   // Learning is false unless said
    }

    [Fact]
    public void DeptWorking_Memory_LearningOff_False()
    {
        Assert.False(StaffRegistry.Working(StaffRegistry.Leader(StaffRegistry.Memory), new ToolsNow(Research: true, LocalBrain: true, Learning: false)));
        Assert.False(StaffRegistry.Working(StaffRegistry.Leader(StaffRegistry.Memory), new ToolsNow(Research: false, LocalBrain: false, Learning: true)));
        Assert.True(StaffRegistry.Working(StaffRegistry.Leader(StaffRegistry.Memory), new ToolsNow(Research: false, LocalBrain: true, Learning: true)));
        Assert.True(StaffRegistry.Working(StaffRegistry.Leader(StaffRegistry.Security), Nothing));   // the others do not look at Learning
    }

    [Fact]
    public void DeptTools_StillResearchOnly()
    {
        Assert.Equal([StaffRegistry.Research], DeptTools.For([StaffRegistry.Research])!.Args.Single(a => a.Name == "dept").Values);
        Assert.Equal([StaffRegistry.Research], DeptTools.Exam.Args.Single(a => a.Name == "dept").Values);   // the security department takes no asks (spec §4.5)
    }
}
