using Sahar.Core.Jobs;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Jobs;

/// <summary>0.27 Task 20 ruling 1: the text-free <c>jobs\pending</c> marker that lets research resume when she opens — there
/// only while a job is unfinished, the count alone inside, gone with «امسح كل شي عني»; the engine wakes her Mind at boot only
/// with her mind on, «هيرمز» on and the marker there.</summary>
public sealed class JobsPendingTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("sahar-pending-").FullName;
    private string Jobs => Path.Combine(_root, DataEraser.JobsFolder);
    private string Marker => Path.Combine(Jobs, JobsPending.FileName);

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private JobLedger Ledger() => new(new SecretBox(Jobs, new TestKeyWrap()), () => new DateTimeOffset(2026, 12, 2, 10, 0, 0, TimeSpan.Zero));

    [Theory]
    [InlineData(JobState.Queued, true)] [InlineData(JobState.Running, true)] [InlineData(JobState.Verifying, true)]
    [InlineData(JobState.PausedQuota, true)] [InlineData(JobState.Ready, false)] [InlineData(JobState.Decided, false)]
    [InlineData(JobState.Failed, false)] [InlineData(JobState.Stopped, false)]
    public void Open_IsEveryUnfinishedState(JobState s, bool open) => Assert.Equal(open, JobsPending.Open(s));

    [Fact]
    public void Seed_FromTheLedger_WritesTheCountOnly()
    {
        var l = Ledger();
        var a = l.Add("research", "SENTINELQ أحسن مايك؟", 10);
        var b = l.Add("research", "سؤال تاني", 10);
        l.Move(b.Id, JobState.Stopped);
        var p = new JobsPending(Jobs);
        p.Seed(l.All());
        Assert.Equal("1", File.ReadAllText(Marker));   // the count alone: no id, no question
        Assert.Equal(1, p.Count);
        Assert.DoesNotContain(a.Id, File.ReadAllText(Marker));
        Assert.DoesNotContain(JobsPending.FileName, l.All().Select(j => j.Id));   // the ledger never reads it as a job
        Assert.Equal(2, l.All().Count);
    }

    [Fact]
    public void Seen_FollowsEveryMove_GoneWhenNothingIsLeft()
    {
        var p = new JobsPending(Jobs);
        p.Seed([]);
        Assert.False(File.Exists(Marker));
        p.Seen("aaaaaaaaaaaa", JobState.Queued);
        Assert.Equal("1", File.ReadAllText(Marker));
        p.Seen("bbbbbbbbbbbb", JobState.Running);
        Assert.Equal("2", File.ReadAllText(Marker));
        p.Seen("aaaaaaaaaaaa", JobState.PausedQuota);   // «بكرا»: still pending
        Assert.Equal("2", File.ReadAllText(Marker));
        p.Seen("aaaaaaaaaaaa", JobState.Stopped);
        p.Seen("bbbbbbbbbbbb", JobState.Verifying);
        Assert.Equal("1", File.ReadAllText(Marker));
        p.Seen("bbbbbbbbbbbb", JobState.Ready);
        Assert.False(File.Exists(Marker));
        Assert.True(Directory.Exists(Jobs));
    }

    [Fact]
    public void Seen_MendsAMarkerRemovedFromOutside()
    {
        var p = new JobsPending(Jobs);
        p.Seen("aaaaaaaaaaaa", JobState.Running);
        File.Delete(Marker);
        p.Seen("aaaaaaaaaaaa", JobState.Running);   // a step of the same job
        Assert.True(File.Exists(Marker));
    }

    [Fact]
    public void AFolderThatCannotBeWritten_NeverThrows()
    {
        File.WriteAllText(Path.Combine(_root, "blocked"), "x");
        var p = new JobsPending(Path.Combine(_root, "blocked"));   // a file where the folder should be
        p.Seen("aaaaaaaaaaaa", JobState.Queued);
        Assert.False(JobsPending.Exists(Path.Combine(_root, "blocked")));
    }

    [Fact]
    public void WakeAtBoot_OnlyWithHerMindOn_HermesOn_AndAJobPending()
    {
        var on = new SaharSettings { MindEnabled = true, HermesEnabled = true };
        Assert.False(JobsPending.WakeAtBoot(on, Jobs));   // no marker: no Mind at boot
        new JobsPending(Jobs).Seen("aaaaaaaaaaaa", JobState.Running);
        Assert.True(JobsPending.WakeAtBoot(on, Jobs));
        Assert.False(JobsPending.WakeAtBoot(on with { MindEnabled = false }, Jobs));
        Assert.False(JobsPending.WakeAtBoot(on with { HermesEnabled = false }, Jobs));   // the kill switch: nothing starts
    }

    [Fact]
    public void EraseAll_TakesTheMarkerWithTheJobs()
    {
        var l = Ledger();
        var p = new JobsPending(Jobs);
        p.Seed([l.Add("research", "q", 10)]);
        Assert.True(File.Exists(Marker));
        DataEraser.EraseAll(_root);
        Assert.False(File.Exists(Marker));
        Assert.False(JobsPending.WakeAtBoot(new SaharSettings { MindEnabled = true, HermesEnabled = true }, Jobs));
    }
}
