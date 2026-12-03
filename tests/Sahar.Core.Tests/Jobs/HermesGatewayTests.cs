using Sahar.Core.Jobs.Hermes;

namespace Sahar.Core.Tests.Jobs;

/// <summary>0.28 Task 0b: she starts Hermes herself, hidden, when it is down; she stops only what she started.</summary>
public sealed class HermesGatewayTests
{
    private bool _healthy, _exe = true, _throws;
    private int _starts, _stops, _ticks, _upAfter = 3;
    private bool _exits;
    private DateTimeOffset _now = new(2026, 12, 3, 10, 0, 0, TimeSpan.Zero);

    private sealed class Proc(HermesGatewayTests t) : IGatewayProcess
    {
        public bool Exited => t._exits;
        public void Stop() { t._stops++; t._healthy = false; }
    }

    private HermesGateway Make() => new(() => _exe ? "hermes.exe" : null, _ =>
        {
            _starts++;
            if (_throws) throw new System.ComponentModel.Win32Exception(5);
            return new Proc(this);
        }, _ => Task.FromResult(_healthy || (_starts > 0 && ++_ticks >= _upAfter && (_healthy = true))), () => _now)
    { Delay = (d, _) => { _now += d; return Task.CompletedTask; } };

    [Fact]
    public async Task Down_IsStartedAndWaitedFor()
    {
        using var g = Make();
        Assert.Equal("ok", await g.EnsureAsync(CancellationToken.None));
        Assert.Equal(1, _starts);
        Assert.True(g.Mine);
    }

    [Fact]
    public async Task AlreadyUp_IsHis_NeverStartedNorStopped()
    {
        _healthy = true;
        var g = Make();
        Assert.Equal("ok", await g.EnsureAsync(CancellationToken.None));
        g.Dispose();
        Assert.Equal((0, 0), (_starts, _stops));
    }

    [Fact]
    public async Task Dispose_StopsOnlyWhatSheStarted_Once()
    {
        var g = Make();
        await g.EnsureAsync(CancellationToken.None);
        g.Dispose();
        g.Dispose();
        Assert.Equal(1, _stops);
        Assert.False(g.Mine);
    }

    [Fact]
    public async Task NotInstalled_SaysSo()
    {
        _exe = false;
        using var g = Make();
        Assert.Equal("no-hermes", await g.EnsureAsync(CancellationToken.None));
        Assert.Equal(0, _starts);
    }

    [Fact]
    public async Task DiesAtOnce_OrNeverAnswers_IsNotStarted_AndLeftBehindNothing()
    {
        _upAfter = int.MaxValue;
        _exits = true;
        using (var g = Make()) Assert.Equal("not-started", await g.EnsureAsync(CancellationToken.None));
        _exits = false;
        _stops = 0;
        using var slow = Make();
        Assert.Equal("not-started", await slow.EnsureAsync(CancellationToken.None));
        Assert.Equal(1, _stops);
        Assert.False(slow.Mine);
    }

    [Fact]
    public async Task CannotRun_IsNotStarted()
    {
        _throws = true;
        using var g = Make();
        Assert.Equal("not-started", await g.EnsureAsync(CancellationToken.None));
    }

    [Fact]
    public async Task AFailedStart_IsNotTriedAgainForTenMinutes()
    {
        _upAfter = int.MaxValue;
        using var g = Make();
        await g.EnsureAsync(CancellationToken.None);
        Assert.Equal("not-started", await g.EnsureAsync(CancellationToken.None));
        Assert.Equal(1, _starts);
        _now += HermesGateway.TryAgainAfter;
        await g.EnsureAsync(CancellationToken.None);
        Assert.Equal(2, _starts);
    }

    [Fact]
    public async Task Cancelled_StopsWhatItStarted()
    {
        _upAfter = int.MaxValue;
        using var cts = new CancellationTokenSource();
        var g = new HermesGateway(() => "hermes.exe", _ => { _starts++; return new Proc(this); }, _ => Task.FromResult(false), () => _now)
        { Delay = (_, ct) => { cts.Cancel(); ct.ThrowIfCancellationRequested(); return Task.CompletedTask; } };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => g.EnsureAsync(cts.Token));
        Assert.Equal(1, _stops);
        g.Dispose();
    }
}
