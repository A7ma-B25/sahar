using Sahar.Core.Mind.Download;

namespace Sahar.Core.Tests.Mind.Download;

/// <summary>1ب (22): one download at a time; whatever ends it, the next one can start, and a cancel waits for its end before the file goes.</summary>
public sealed class DownloadSlotTests
{
    private readonly DownloadSlot _slot = new();
    private readonly List<string> _ended = [];
    private void Ended(Exception e) { lock (_ended) _ended.Add(e is OperationCanceledException ? "stopped" : e.GetType().Name); }

    [Fact]
    public async Task AnError_IsTold_AndTheNextOneStarts()
    {
        Assert.True(_slot.Start(default, _ => throw new HttpRequestException(), Ended));
        await _slot.StopAsync();
        Assert.False(_slot.Busy);
        Assert.Equal(["HttpRequestException"], _ended);
        bool ran = false;
        Assert.True(_slot.Start(default, _ => { ran = true; return Task.CompletedTask; }, Ended));
        await _slot.StopAsync();
        Assert.True(ran);
    }

    [Fact]
    public async Task ASecondStart_IsRefused_WhileOneRuns()
    {
        var gate = new TaskCompletionSource();
        Assert.True(_slot.Start(default, _ => gate.Task, Ended));
        Assert.False(_slot.Start(default, _ => Task.CompletedTask, Ended));
        gate.SetResult();
        await _slot.StopAsync();
        Assert.Empty(_ended);
    }

    [Fact]
    public async Task Stop_WaitsUntilTheFileIsClosed()
    {
        bool closed = false;
        var open = new TaskCompletionSource();
        _slot.Start(default, async ct =>
        {
            try { open.SetResult(); await Task.Delay(Timeout.Infinite, ct); }
            finally { await Task.Delay(50, CancellationToken.None); closed = true; }
        }, Ended);
        await open.Task;
        await _slot.StopAsync();
        Assert.True(closed);
        Assert.Equal(["stopped"], _ended);
    }

    [Fact]
    public async Task Stop_AndPause_WithNothingRunning_AreQuiet()
    {
        _slot.Pause();
        await _slot.StopAsync();
        Assert.False(_slot.Busy);
    }

    [Fact]
    public async Task ItsLastWordFailing_StillFreesTheSlot()
    {
        _slot.Start(default, _ => throw new IOException(), _ => throw new InvalidOperationException());
        await _slot.StopAsync();
        Assert.False(_slot.Busy);
    }
}
