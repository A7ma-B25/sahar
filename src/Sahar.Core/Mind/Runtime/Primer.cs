namespace Sahar.Core.Mind.Runtime;

/// <summary>1ب: her instructions, read by the local server before his question (a big model needs its 20 seconds for them once).
/// Read once per loaded server and text; every waiter shares that one reading, and a waiter's cancel ends only its own wait. A
/// failure is logged by kind and never stops her answer: the next question tries again.</summary>
/// <param name="server">The loaded server now (its identity is the key), null when nothing is loaded.</param>
/// <param name="read">Sends the instructions once and drops the answer.</param>
public sealed class Primer(Func<object?> server, Func<string, CancellationToken, Task> read, Action<string> log)
{
    public static readonly TimeSpan Longest = TimeSpan.FromMinutes(2);
    /// <summary>Whose instructions are read before the turn's clock starts. 28/12: a line of her own too: it mostly finds her brain asleep, and the
    /// reading (33 s for the big one) ate its 45 s, so half of what she had to say was cut before the first word.</summary>
    public static bool First(string source) => source is "chat" or "voice" or "initiative";

    private readonly Lock _gate = new();
    private object? _server;
    private string? _system;
    private Task _reading = Task.CompletedTask;

    public Task ReadyAsync(string system, CancellationToken ct)
    {
        lock (_gate)
        {
            if (server() is not { } now) return Task.CompletedTask;
            if (!ReferenceEquals(_server, now) || _system != system)
            {
                (_server, _system) = (now, system);
                _reading = Task.Run(() => ReadAsync(now, system), CancellationToken.None);
            }
            return _reading.WaitAsync(ct);
        }
    }

    /// <summary>27/12: they are being read, or kept on disk, this moment: nothing else may go to the server in between, or it is kept with them.</summary>
    public bool Reading { get { lock (_gate) return !_reading.IsCompleted; } }

    /// <summary>26/12: the server read something else since: his next question has her instructions made ready again.</summary>
    public void Forget() { lock (_gate) if (_reading.IsCompleted) (_server, _system) = (null, null); }

    private async Task ReadAsync(object now, string system)
    {
        try
        {
            using var limit = new CancellationTokenSource(Longest);
            await read(system, limit.Token);
        }
        catch (Exception e)
        {
            log(e is MindRuntimeException m ? m.Code : e.GetType().Name);
            lock (_gate) if (ReferenceEquals(_server, now) && _system == system) (_server, _system) = (null, null);
        }
    }
}
