namespace Sahar.Core.Mind.Download;

/// <summary>1ب: the one download at a time. Whatever ends it (an error, a pause, its own end) the place is free again; before, an
/// error left it taken until her brain restarted. Deleting the file waits for <see cref="StopAsync"/>.</summary>
public sealed class DownloadSlot
{
    private readonly Lock _gate = new();
    private CancellationTokenSource? _cts;
    private Task _run = Task.CompletedTask;

    public bool Busy { get { lock (_gate) return _cts is not null; } }

    /// <param name="ended">Told once when it did not end by itself: an <see cref="OperationCanceledException"/> = he stopped it.</param>
    /// <returns>False: one is running already.</returns>
    public bool Start(CancellationToken quit, Func<CancellationToken, Task> work, Action<Exception> ended)
    {
        lock (_gate)
        {
            if (_cts is not null) return false;
            var cts = _cts = CancellationTokenSource.CreateLinkedTokenSource(quit);
            _run = Task.Run(async () =>
            {
                try { await work(cts.Token); }
                catch (Exception e) { try { ended(e); } catch (Exception) { } }
                finally { lock (_gate) _cts = null; }
            }, CancellationToken.None);
            return true;
        }
    }

    public void Pause()
    {
        CancellationTokenSource? cts;
        lock (_gate) cts = _cts;
        cts?.Cancel();
    }

    /// <summary>Stops it and returns once it really ended (its file is closed).</summary>
    public async Task StopAsync()
    {
        Pause();
        Task run;
        lock (_gate) run = _run;
        await run;
    }
}
