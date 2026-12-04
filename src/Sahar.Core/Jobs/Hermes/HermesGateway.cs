namespace Sahar.Core.Jobs.Hermes;

/// <summary>The gateway she started: its process, and everything it started.</summary>
public interface IGatewayProcess
{
    bool Exited { get; }
    void Stop();
}

/// <summary>
/// 0.28 Task 0b («بحث بدون إيدين»): when he asks for research and Hermes is down, she starts its gateway herself, hidden, and waits
/// for it to answer. She stops only what she started (<see cref="Mine"/>); a gateway that was already up is his. Answers a code
/// only: <c>ok</c>, <c>no-hermes</c> (no program on his laptop), <c>not-started</c> (it would not run or never answered; tried
/// again after <see cref="TryAgainAfter"/>). Never logs.
/// </summary>
public sealed class HermesGateway(Func<string?> program, Func<string, IGatewayProcess> start, Func<CancellationToken, Task<bool>> healthy, Func<DateTimeOffset> now) : IDisposable
{
    public static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(60);
    public static readonly TimeSpan TryAgainAfter = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan Tick = TimeSpan.FromSeconds(1);

    public Func<TimeSpan, CancellationToken, Task> Delay { get; init; } = Task.Delay;

    private readonly SemaphoreSlim _one = new(1, 1);
    private IGatewayProcess? _mine;
    private DateTimeOffset? _failedAt;

    /// <summary>The running gateway is hers (she started it and it still runs).</summary>
    public bool Mine => _mine is { Exited: false };

    public async Task<string> EnsureAsync(CancellationToken ct)
    {
        await _one.WaitAsync(ct);
        try
        {
            if (await healthy(ct)) return "ok";
            if (program() is not { } exe) return "no-hermes";
            if (_failedAt is { } at && now() - at < TryAgainAfter) return "not-started";
            Stop();   // one of hers that no longer answers
            IGatewayProcess p;
            try { _mine = p = start(exe); }
            catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException) { return Failed(); }
            var deadline = now() + StartLimit;
            while (now() < deadline && _mine == p && !p.Exited)
            {
                if (await healthy(ct)) { _failedAt = null; return "ok"; }
                await Delay(Tick, ct);
            }
            return _mine == p ? Failed() : "not-started";   // stopped meanwhile (0.32 StopIdle): no failed start
        }
        catch (OperationCanceledException) { Stop(); throw; }
        finally { _one.Release(); }
    }

    private string Failed()
    {
        Stop();
        _failedAt = now();
        return "not-started";
    }

    /// <summary>0.32: stops hers when Hermes may not be used (<paramref name="off"/>) or nothing needs it (<paramref name="unused"/>),
    /// never under a job being worked on. True = it was stopped now.</summary>
    public bool StopIdle(bool busy, bool off, bool unused)
    {
        if (busy || !(off || unused) || !Mine) return false;
        Stop();
        return true;
    }

    /// <summary>Stops the gateway she started; nothing when there is none.</summary>
    public void Stop()
    {
        var p = Interlocked.Exchange(ref _mine, null);
        if (p is { Exited: false }) p.Stop();
    }

    public void Dispose() => Stop();
}
