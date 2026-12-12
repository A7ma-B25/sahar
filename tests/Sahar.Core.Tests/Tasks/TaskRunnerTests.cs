using Sahar.Core.Tasks;

namespace Sahar.Core.Tests.Tasks;

/// <summary>2أ (spec §6.6): one runner with today's lanes; «وقّف» reaches the children.</summary>
public sealed class TaskRunnerTests
{
    private readonly List<string> _log = [];
    private readonly TaskStore _store = new(new TaskStoreTests.NamedBox());
    private TaskRunner Runner() => new(_store, () => DateTimeOffset.UnixEpoch, l => { lock (_log) _log.Add(l); });

    private static Func<CancellationToken, Task> Forever => ct => Task.Delay(Timeout.Infinite, ct);

    private static void Until(Func<bool> done) => Assert.True(SpinWait.SpinUntil(done, 5000));

    [Fact]
    public void Turn_ChatReplacesLife_ChatWhileChatIsBusy()
    {
        var r = Runner();
        var life = r.Start(TaskRunner.Turn, TaskRole.Life, TaskBrain.Local, Forever, default, source: "life")!;
        var chat = r.Start(TaskRunner.Turn, TaskRole.Chat, TaskBrain.Local, Forever, default, source: "chat",
            replaces: t => TurnLane.Replaces("chat", null, t.Source));
        Assert.NotNull(chat);
        Until(() => r.Get(life.Id) is null);
        Assert.Equal([chat!.Id], r.Running(TaskRunner.Turn).Select(t => t.Id));
        var second = r.Start(TaskRunner.Turn, TaskRole.Chat, TaskBrain.Local, Forever, default, source: "chat",
            replaces: t => TurnLane.Replaces("chat", null, t.Source));
        Assert.Null(second);
        Assert.Null(r.Start(TaskRunner.Turn, TaskRole.Chat, TaskBrain.Local, Forever, default));   // no replace rule: busy
    }

    [Theory]
    [InlineData("chat", null, "life", true)]
    [InlineData("chat", null, "study", true)]
    [InlineData("voice", null, "study", true)]
    [InlineData("draft", null, "reflect", true)]
    [InlineData("chat", null, "outside", true)]
    [InlineData("chat", null, "chat", false)]
    [InlineData("voice", null, "draft", false)]
    [InlineData("chat", "find", "chat", true)]
    [InlineData("reflect", null, "chat", false)]
    [InlineData("reflect", null, "life", false)]
    [InlineData("life", "find", "chat", false)]
    public void TurnLane_Replaces_Table(string source, string? op, string running, bool replaces) =>
        Assert.Equal(replaces, TurnLane.Replaces(source, op, running));

    [Fact]
    public void Dig_BesideTurn()
    {
        var r = Runner();
        Assert.NotNull(r.Start(TaskRunner.Turn, TaskRole.Chat, TaskBrain.Local, Forever, default));
        Assert.NotNull(r.Start(TaskRunner.Dig, TaskRole.Dig, TaskBrain.Local, Forever, default));
        Assert.Single(r.Running(TaskRunner.Turn));
        Assert.Single(r.Running(TaskRunner.Dig));
    }

    [Fact]
    public void Stop_StopsTheChildren()
    {
        var r = Runner();
        int stops = 0;
        var parent = r.Start(TaskRunner.Research, TaskRole.Research, TaskBrain.Hermes, Forever, default, onStop: () => Interlocked.Increment(ref stops))!;
        var child = r.Start(new Lane("research-child", 1), TaskRole.Research, TaskBrain.Hermes, Forever, default, parentId: parent.Id,
            onStop: () => Interlocked.Increment(ref stops))!;
        Assert.True(r.Stop(parent.Id));
        Assert.Equal(2, stops);
        Until(() => _store.Get(parent.Id)?.State == TaskState.Stopped && _store.Get(child.Id)?.State == TaskState.Stopped);
        Assert.False(r.Stop("nope"));
    }

    [Fact]
    public void Cancel_OnlyThatTask()
    {
        var r = Runner();
        var a = r.Start(TaskRunner.Turn, TaskRole.Chat, TaskBrain.Local, Forever, default)!;
        var b = r.Start(TaskRunner.Dig, TaskRole.Dig, TaskBrain.Local, Forever, default, parentId: a.Id)!;
        Assert.True(r.Cancel(a.Id));
        Until(() => r.Get(a.Id) is null);
        Assert.Equal(TaskState.Running, r.Get(b.Id)!.State);
    }

    [Fact]
    public void Cancel_KeepsTheLaneUntilTheWorkEnds()
    {
        var r = Runner();
        var release = new TaskCompletionSource();
        var chat = r.Start(TaskRunner.Turn, TaskRole.Chat, TaskBrain.Local, _ => release.Task, default, source: "chat")!;
        Assert.True(r.Cancel(chat.Id));
        Assert.Single(r.Running(TaskRunner.Turn));
        Assert.Null(r.Start(TaskRunner.Turn, TaskRole.Chat, TaskBrain.Local, Forever, default, source: "chat",
            replaces: t => TurnLane.Replaces("chat", null, t.Source)));   // today: still busy while it winds down
        release.SetResult();
        Until(() => r.Running(TaskRunner.Turn).Count == 0);
    }

    [Fact]
    public void LockedBox_TheWorkStillRuns()
    {
        var locked = new Sahar.Core.Tests.Mind.Online.MemBox { Locked = true };
        var r = new TaskRunner(new TaskStore(locked), () => DateTimeOffset.UnixEpoch, l => { lock (_log) _log.Add(l); });
        bool ran = false;
        Assert.NotNull(r.Start(TaskRunner.Research, TaskRole.Research, TaskBrain.Hermes, _ => { ran = true; return Task.CompletedTask; }, default));
        Until(() => ran && r.Running(TaskRunner.Research).Count == 0);
        lock (_log) Assert.Contains(_log, l => l.Contains("not written (MindStoreException)", StringComparison.Ordinal));
    }

    private sealed class BusyBox : Sahar.Core.Mind.Memory.ISecretBox
    {
        public byte[]? Read(string name) => null;
        public bool TryRead(string name, out byte[]? data) { data = null; return false; }
        public void Write(string name, ReadOnlySpan<byte> data) { }
        public void Delete(string name) { }
    }

    [Fact]
    public void BusyBox_GetAndMoved_NeverThrow()   // audit 2026-12-12: the store's busy escaped Get and Moved
    {
        var r = new TaskRunner(new TaskStore(new BusyBox()), () => DateTimeOffset.UnixEpoch, _ => { });
        Assert.Null(r.Get("kept-1"));
        r.Moved("kept-1", TaskState.Stopped);
    }

    [Fact]
    public void Timeout_CancelsTheWork()
    {
        var r = Runner();
        var t = r.Start(TaskRunner.Research, TaskRole.Research, TaskBrain.Hermes, Forever, default, timeout: TimeSpan.FromMilliseconds(30))!;
        Until(() => _store.Get(t.Id)?.State == TaskState.Stopped);
    }

    [Fact]
    public void Done_WhenTheWorkEnds()
    {
        var r = Runner();
        var t = r.Start(TaskRunner.Research, TaskRole.Research, TaskBrain.Hermes, _ => Task.CompletedTask, default)!;
        Until(() => _store.Get(t.Id)?.State == TaskState.Done);
        Assert.Empty(r.Running(TaskRunner.Research));
    }

    [Fact]
    public void Failed_RecordsTheTypeName_NotTheMessage()
    {
        var r = Runner();
        var t = r.Start(TaskRunner.Research, TaskRole.Research, TaskBrain.Hermes, _ => throw new InvalidOperationException("سرّه"), default)!;
        Until(() => _store.Get(t.Id)?.State == TaskState.Failed);
        Assert.Equal(nameof(InvalidOperationException), _store.Get(t.Id)!.Error);
    }

    [Fact]
    public void Moved_ReportsTheWorkersState()
    {
        var r = Runner();
        var t = r.Start(TaskRunner.Research, TaskRole.Research, TaskBrain.Hermes, Forever, default)!;
        r.Moved(t.Id, TaskState.Waiting);
        Assert.Equal(TaskState.Waiting, r.Get(t.Id)!.State);
        Assert.Equal(TaskState.Waiting, _store.Get(t.Id)!.State);
    }

    [Fact]
    public void Logs_IdsAndCodesOnly()
    {
        var r = Runner();
        var t = r.Start(TaskRunner.Research, TaskRole.Research, TaskBrain.Hermes, _ => throw new InvalidOperationException("كلامه السري"), default,
            source: "chat")!;
        Until(() => _store.Get(t.Id)?.State == TaskState.Failed);
        Until(() => { lock (_log) return _log.Count >= 2; });
        lock (_log)
            Assert.All(_log, l => { Assert.DoesNotContain("كلام", l); Assert.Contains(t.Id, l); });
    }
}
