using System.Text;
using Sahar.Core.Jobs;
using Sahar.Core.Jobs.Hermes;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Models;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Settings;

namespace Sahar.Mind.Hermes;

/// <summary>
/// 0.27 Jarvis in her Mind (spec §4, §7.1, §8, §10): wires the real pieces around <see cref="JobRunner"/> — the encrypted
/// ledger and budget (<see cref="MindPaths.Jobs"/>), a Hermes client per profile with the key sealed in her mind's box, the
/// SSRF-safe <see cref="PageFetcher"/> (its vetted-dial handler), the kill switch (<see cref="SaharSettings.HermesEnabled"/>),
/// her big brain and the loopback relay to it (<see cref="LocalRelay"/>, big tier only). All the loop's logic is the runner's.
/// One pump runs jobs one at a time: on «hello», a new job, «resume» (the network is back) and every 2 minutes while a job
/// waits (Hermes down, the switch off). Sends <c>job</c> on every change and <c>job-result</c> when a job ends. Logs job ids,
/// states, counts and codes only.
/// </summary>
internal sealed class ResearchHost : IDisposable
{
    private static readonly TimeSpan WaitingEvery = TimeSpan.FromMinutes(2);

    private readonly Func<SaharSettings> _settings;
    private readonly Action<MindMsg> _send;
    private readonly IMindRuntime _runtime;
    private readonly ModelRegistry _registry;
    private readonly Action _used;
    // No timeout here: the event stream is long; the runner bounds every other call itself (60 s).
    private readonly HttpClient _http = new(new SocketsHttpHandler
    {
        UseProxy = false, AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(10),
    }) { Timeout = Timeout.InfiniteTimeSpan };
    // Task 15 ruling: the production handler dials only vetted public addresses (DNS-rebinding safe).
    private readonly PageFetcher _pages = new(PageFetcher.CreateHandler(PageFetcher.SystemResolve), PageFetcher.SystemResolve);
    private readonly JobLedger _ledger;
    private readonly JobRunner _runner;
    private readonly CancellationTokenSource _quit = new();
    private readonly object _gate = new();
    private Task _pump = Task.CompletedTask;
    private bool _again, _begun;
    private LocalRelay? _relay;
    private int _localRequests;

    public ResearchHost(Func<SaharSettings> settings, Action<MindMsg> send, IMindRuntime runtime, ModelRegistry registry, Action used)
    {
        _settings = settings;
        _send = send;
        _runtime = runtime;
        _registry = registry;
        _used = used;
        var box = MindParts.SecretBox(MindPaths.Jobs);
        _ledger = new JobLedger(box, () => DateTimeOffset.UtcNow);
        var budget = new JobBudget(box, () => DateTimeOffset.UtcNow, () => Math.Clamp(settings().HermesDailyBudget, 5, 50));
        _runner = new JobRunner(_ledger, budget, Client, _pages.TextAsync, Killed, BigReady, LoadBigAsync, Changed, () => DateTimeOffset.UtcNow)
        {
            Log = MindLog.Write,
        };
    }

    /// <summary>A job is being worked on (her brain stays up and loaded under it).</summary>
    public bool Busy
    {
        get { lock (_gate) return _runner.Busy || !_pump.IsCompleted; }
    }

    /// <summary>At «hello»: the relay when the big brain is there, the jobs left from before (spec §8), the waiting loop.</summary>
    public void Begin()
    {
        lock (_gate)
        {
            if (_begun) return;
            _begun = true;
        }
        if (_registry.Find(ModelCatalog.BigId) is { Installed: true }) EnsureRelay();
        Kick();
        _ = WaitingLoopAsync();
    }

    /// <summary>The network or Hermes may be back: the waiting jobs are tried again.</summary>
    public void Resume() => Kick();

    /// <summary>Queues his question (the chat's research.start and the «start» op); null when the ledger cannot write now.</summary>
    public string? Start(string goal, int minutes)
    {
        try
        {
            var id = _runner.Start(goal, minutes);
            Kick();
            return id;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            MindLog.Write($"jobs: not queued ({e.GetType().Name})");
            return null;
        }
    }

    /// <summary><c>job-op</c> from the engine (the card's and the «شغلي» page's buttons).</summary>
    public void Handle(MindMsg m)
    {
        switch (m.Op)
        {
            case "start" when m.Text is { Length: > 0 } q:
                Start(q, int.TryParse(m.Data, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : JobRunner.DefaultMinutes);
                break;
            case "stop" when m.Id is { } id: _runner.Stop(id); break;
            case "finish" when m.Id is { } id: _runner.Finish(id); break;
            case "decide" when m.Id is { } id && m.Data is { Length: > 0 } option: _runner.Decide(id, option); break;
            case "list": List(); break;
            case "resume": Kick(); break;
        }
    }

    private void List()
    {
        try
        {
            foreach (var j in _ledger.All()) _send(JobMsg(j));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { MindLog.Write($"jobs: list waits ({e.GetType().Name})"); }
    }

    private static MindMsg JobMsg(Job j) => new() { T = "job", Id = j.Id, JobInfo = JobInfo.From(j), Text = j.Goal };

    private void Changed(Job j)
    {
        _used();
        _send(JobMsg(j));
        if (j.State is not (JobState.Ready or JobState.Failed or JobState.Stopped or JobState.PausedQuota)) return;
        _send(new MindMsg
        {
            T = "job-result", Id = j.Id, JobInfo = JobInfo.From(j),
            Data = j.State == JobState.Ready && j.Verified is { } v ? JobWire.Result(v) : null,
            Text = j.State == JobState.Failed ? j.Raw : null,
        });
    }

    private bool Killed() => !_settings().HermesEnabled;

    private IHermes Client(JobBrain brain) =>
        new HermesClient(_http, HermesProfiles.Gateway, HermesProfiles.Of(brain), Key(brain) ?? "");

    /// <summary>The profile's key from her mind's box; none (or the box locked) = Hermes answers 401 = «key-bad».</summary>
    private static string? Key(JobBrain brain)
    {
        try
        {
            var box = MindParts.SecretBox(MindPaths.Personal);
            return box.TryRead(HermesProfiles.KeyName(brain), out var data) && data is { Length: > 0 } ? Encoding.UTF8.GetString(data) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    // ---- her big brain (spec §7.1) ----

    /// <summary>The big brain can run research: it is installed, it is her active brain (never switched behind his back), and
    /// it fits his RAM (the 0.18 guard).</summary>
    private bool BigReady()
    {
        if (_runtime is not RuntimeHost) return false;
        if (_registry.Find(ModelCatalog.BigId) is not { Installed: true, LocalPath: { } path } || !File.Exists(path)) return false;
        if (_registry.Active?.Id != ModelCatalog.BigId) return false;
        try { return !Tiers.TooBig(Sahar.Mind.Probe.Read(), new FileInfo(path).Length); }
        catch (Exception) { return false; }
    }

    private async Task<bool> LoadBigAsync(CancellationToken ct)
    {
        if (!BigReady() || !EnsureRelay()) return false;
        _used();
        try { await _runtime.WarmAsync(ct); }
        catch (MindRuntimeException e) { MindLog.Write($"jobs: big brain not loaded ({e.Code})"); return false; }
        return _runtime.Loaded && _registry.Active?.Id == ModelCatalog.BigId;
    }

    /// <summary>The loopback relay on 8650 (Task 16): started once, with the key from its own box (a locked box = later);
    /// a port in use keeps it down (the local brain is then not ready). It forwards only to the big tier.</summary>
    private bool EnsureRelay()
    {
        lock (_gate)
        {
            if (_relay is not null) return true;
            if (_runtime is not RuntimeHost rh) return false;
            string? key;
            try { key = LocalRelay.KeyFrom(MindParts.SecretBox(MindPaths.Relay)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { key = null; }
            if (key is null) { MindLog.Write("relay: key box busy, later"); return false; }
            var relay = new LocalRelay(LocalRelay.ProductionPort, () => key, () => BigTarget(rh), () => { Interlocked.Increment(ref _localRequests); _used(); });
            try { relay.Start(); }
            catch (Exception e)
            {
                MindLog.Write($"relay: not started ({e.GetType().Name})");
                try { relay.Stop(); } catch (Exception) { }
                return false;
            }
            _relay = relay;
            MindLog.Write("relay: up");
            return true;
        }
    }

    /// <summary>The running llama-server, only while it is the big brain (Task 16 ruling); null = 503.</summary>
    private (Uri Endpoint, string Key)? BigTarget(RuntimeHost rh) =>
        _registry.Active?.Id == ModelCatalog.BigId && rh.CurrentEndpoint is { } e && rh.CurrentKey is { } k ? (e, k) : null;

    // ---- the pump ----

    private void Kick()
    {
        lock (_gate)
        {
            if (!_pump.IsCompleted) { _again = true; return; }
            _pump = Task.Run(PumpAsync);
        }
    }

    private async Task PumpAsync()
    {
        while (true)
        {
            lock (_gate) _again = false;
            try { await _runner.ResumeAsync(_quit.Token); }
            catch (OperationCanceledException) { return; }
            catch (Exception e) { MindLog.Write($"jobs: pump failed ({e.GetType().Name})"); }
            lock (_gate)
                if (!_again) return;
        }
    }

    /// <summary>A job waiting on Hermes (down, the switch off, left running) is tried again every 2 minutes — one health
    /// call, never a retry storm.</summary>
    private async Task WaitingLoopAsync()
    {
        while (!_quit.IsCancellationRequested)
        {
            try { await Task.Delay(WaitingEvery, _quit.Token); }
            catch (OperationCanceledException) { return; }
            if (Busy || Killed()) continue;
            try
            {
                if (_ledger.All().Any(j => j.State is JobState.Queued or JobState.Running or JobState.Verifying)) Kick();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    public void Dispose()
    {
        _quit.Cancel();   // a running job stays Running in the ledger: the next start resumes it (spec §8)
        lock (_gate)
        {
            try { _relay?.Stop(); } catch (Exception) { }
            _relay = null;
        }
        if (Volatile.Read(ref _localRequests) is > 0 and var n) MindLog.Write($"relay: {n} local requests");
    }
}
