namespace Sahar.Core.Mind.Eyes;

/// <summary>
/// 25/12: the looks her Mind was asked for, each from its message on until it ends, so «stop» reaches one that still waits its turn (behind
/// a glance under way) as well as one she is thinking about.
/// </summary>
public sealed class OpenLooks
{
    private readonly Lock _gate = new();
    private readonly List<(string? Id, CancellationTokenSource Cts)> _open = [];

    /// <summary>In the order the messages came: before anything of the look runs.</summary>
    public CancellationTokenSource Begin(string? id, CancellationToken quit)
    {
        var cts = CancellationTokenSource.CreateLinkedTokenSource(quit);
        lock (_gate) _open.Add((id, cts));
        return cts;
    }

    public void Cancel(string? id)
    {
        if (id is not null) Stop(o => o.Id == id);
    }

    public void CancelAll() => Stop(_ => true);

    public void End(CancellationTokenSource cts)
    {
        lock (_gate) _open.RemoveAll(o => o.Cts == cts);
        cts.Dispose();
    }

    private void Stop(Predicate<(string? Id, CancellationTokenSource Cts)> which)
    {
        List<(string? Id, CancellationTokenSource Cts)> stop;
        lock (_gate) stop = _open.FindAll(which);
        foreach (var o in stop)
            try { o.Cts.Cancel(); } catch (ObjectDisposedException) { }   // it just ended
    }
}
