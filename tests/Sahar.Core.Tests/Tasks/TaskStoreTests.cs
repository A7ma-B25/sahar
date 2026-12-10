using Sahar.Core.Jobs;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Tasks;

namespace Sahar.Core.Tests.Tasks;

/// <summary>2أ (spec §6.6): the general task's store; old job records are indexed, never rewritten.</summary>
public sealed class TaskStoreTests
{
    internal sealed class NamedBox : ISecretBox
    {
        public readonly Dictionary<string, byte[]> Files = [];
        public byte[]? Read(string name) => Files.TryGetValue(name, out var b) ? b : null;
        public void Write(string name, ReadOnlySpan<byte> data) => Files[name] = data.ToArray();
        public void Delete(string name) => Files.Remove(name);
        public IReadOnlyList<string> Names() => [.. Files.Keys];
    }

    private DateTimeOffset _now = new(2026, 12, 9, 10, 0, 0, TimeSpan.FromHours(3));

    [Fact]
    public void Save_Get_RoundTrip_Research()
    {
        var store = new TaskStore(new NamedBox());
        var t = new SaharTask("abc", "p1", TaskRole.Research, TaskState.Running, TaskBrain.Hermes, _now, _now.AddHours(1), "chat", null);
        store.Save(t);
        Assert.Equal(t, store.Get("abc"));
        Assert.Equal([t], store.All());
    }

    [Fact]
    public void Save_ChatIsNotWritten()
    {
        var box = new NamedBox();
        new TaskStore(box).Save(new SaharTask("c1", null, TaskRole.Chat, TaskState.Running, TaskBrain.Local, _now, null));
        Assert.Empty(box.Files);
    }

    [Fact]
    public void TeamJobs_NeverBecomeTasks()   // 2د ruling P14: a section is hidden, never a task of its own
    {
        var box = new NamedBox();
        var jobs = new JobLedger(box, () => _now);
        var team = jobs.Add(JobRunner.TeamType, "قسم", 10, staff: 3);
        var research = jobs.Add(JobRunner.Type, "سؤال", 10);
        var store = new TaskStore(box);

        Assert.Equal(1, store.FromJobs(jobs));
        store.Track(jobs.Move(team.Id, JobState.Running), jobs);

        Assert.Null(store.Get(team.Id));
        Assert.NotNull(store.Get(research.Id));
    }

    [Fact]
    public void FromJobs_IndexesEveryJob_DeletesNothing()
    {
        var box = new NamedBox();
        var jobs = new JobLedger(box, () => _now);
        var first = jobs.Add("research", "سؤال", 10, sessionId: "s1");
        _now = _now.AddMinutes(1);
        var other = jobs.Add("research", "تاني", 10);
        _now = _now.AddMinutes(1);
        var follow = jobs.Add("research", "أعمق", 10, sessionId: "s1");
        jobs.Move(other.Id, JobState.Running);
        var before = box.Files.Where(f => f.Key.StartsWith(JobLedger.Prefix, StringComparison.Ordinal)).ToDictionary(f => f.Key, f => f.Value.ToArray());

        var store = new TaskStore(box);
        Assert.Equal(3, store.FromJobs(jobs));

        Assert.Equal(new SaharTask(first.Id, null, TaskRole.Research, TaskState.Waiting, TaskBrain.None, first.Created, null), store.Get(first.Id));
        Assert.Equal(TaskState.Running, store.Get(other.Id)!.State);
        Assert.Null(store.Get(other.Id)!.ParentId);
        Assert.Equal(first.Id, store.Get(follow.Id)!.ParentId);
        foreach (var (name, bytes) in before) Assert.Equal(bytes, box.Files[name]);
        Assert.Equal(before.Count, box.Files.Count(f => f.Key.StartsWith(JobLedger.Prefix, StringComparison.Ordinal)));
        Assert.Equal(0, store.FromJobs(jobs));
    }

    [Fact]
    public void FromJobs_FollowUpInTheParentsFreshSession_Track_Family()
    {
        var box = new NamedBox();
        var jobs = new JobLedger(box, () => _now);
        // JobRunner.Start: a follow-up runs in the parent's session, or "sahar-" + its id when the parent has none yet
        var parent = jobs.Add("research", "سؤال", 10).Id;
        _now = _now.AddMinutes(1);
        var child = jobs.Add("research", "أعمق", 10, "sahar-" + parent).Id;
        var store = new TaskStore(box);
        store.FromJobs(jobs);
        Assert.Equal(parent, store.Get(child)!.ParentId);
        Assert.Equal([parent, child], store.Family(parent));
        Assert.Equal([child], store.Family(child));

        _now = _now.AddMinutes(1);
        var third = jobs.Add("research", "تالت", 10).Id;
        store.Track(jobs.Get(third)!, jobs);
        Assert.Equal(TaskState.Waiting, store.Get(third)!.State);
        store.Track(jobs.Move(parent, JobState.Running), jobs);
        Assert.Equal(TaskState.Running, store.Get(parent)!.State);
    }

    [Fact]
    public void Family_WithJobs_ReachesAQueuedFollowUpNeverTracked()
    {
        var box = new NamedBox();
        var jobs = new JobLedger(box, () => _now);
        var parent = jobs.Add("research", "سؤال", 10).Id;
        var store = new TaskStore(box);
        store.FromJobs(jobs);                                            // the parent is a task; the follow-up comes later
        _now = _now.AddMinutes(1);
        var child = jobs.Add("research", "أعمق", 10, "sahar-" + parent).Id;   // queued, no move yet: no task record
        Assert.Equal([parent, child], store.Family(parent, jobs));
    }

    [Fact]
    public void StateOf_AnUnknownState_IsWaiting() => Assert.Equal(TaskState.Waiting, TaskStore.StateOf((JobState)99));

    [Theory]
    [InlineData(JobState.Queued, TaskState.Waiting)]
    [InlineData(JobState.PausedQuota, TaskState.Waiting)]
    [InlineData(JobState.Running, TaskState.Running)]
    [InlineData(JobState.Verifying, TaskState.Running)]
    [InlineData(JobState.Ready, TaskState.Done)]
    [InlineData(JobState.Decided, TaskState.Done)]
    [InlineData(JobState.Failed, TaskState.Failed)]
    [InlineData(JobState.Stopped, TaskState.Stopped)]
    public void StateOf_EveryJobState(JobState job, TaskState task) => Assert.Equal(task, TaskStore.StateOf(job));

    [Theory]
    [InlineData(null, TaskBrain.None)]
    [InlineData(JobBrain.Online, TaskBrain.Hermes)]
    [InlineData(JobBrain.Local, TaskBrain.Hermes)]
    [InlineData(JobBrain.Inside, TaskBrain.Local)]
    public void BrainOf_Job(JobBrain? job, TaskBrain task) => Assert.Equal(task, TaskStore.BrainOf(job));
}
