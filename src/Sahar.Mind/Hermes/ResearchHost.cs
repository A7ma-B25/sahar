using System.Text;
using Sahar.Core.Hq;
using Sahar.Core.Jobs;
using Sahar.Core.Jobs.Hermes;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Bench;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Models;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Security;
using Sahar.Core.Settings;
using Sahar.Core.Teams;

namespace Sahar.Mind.Hermes;

/// <summary>
/// 0.27 Jarvis in her Mind (spec §4, §7.1, §8, §10): wires the real pieces around <see cref="JobRunner"/> — the encrypted
/// ledger and budget (<see cref="MindPaths.Jobs"/>), a Hermes client per profile with the key sealed in her mind's box, the
/// SSRF-safe <see cref="PageFetcher"/> (its vetted-dial handler), the kill switch (<see cref="SaharSettings.HermesEnabled"/>,
/// failing closed), her big brain and the loopback relay to it (<see cref="LocalRelay"/>, big tier only). When her own brain is
/// not on the big model, a research-only big runtime is loaded for a local job and unloaded once the job settled (spec §7.1;
/// his chosen model and her chat runtime are never touched). All the loop's logic is the runner's.
/// One pump runs the jobs (<see cref="JobRunner.ResumeAsync"/>: online side by side, on her own brain one by one): on «hello», a new job, «resume» (the network is back, or the engine woke her at boot for
/// a pending job: <see cref="JobsPending"/>, kept here) and every 2 minutes while a job waits (Hermes down, the switch off). Sends <c>job</c> on every change and <c>job-result</c> when a job ends. Logs job ids,
/// states, counts and codes only.
/// </summary>
internal sealed partial class ResearchHost : IDisposable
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
    // Task 15 ruling: the production handler dials only vetted public addresses (DNS-rebinding safe). Task 20: under the UI tests
    // only (--test-mode), the fake Hermes' page names dial loopback (TestHosts; null in production, so the wiring is the same).
    private readonly PageFetcher _pages;
    private readonly JobLedger _ledger;
    private readonly JobBudget _budget;
    // Task 20 ruling 1: jobs\pending (the count only) while a job is unfinished — the engine wakes her at boot to resume it.
    private readonly JobsPending _pending = new(MindPaths.Jobs);
    private readonly JobRunner _runner;
    private readonly TeamBook _book;
    private readonly TeamRunner _team;   // 2د: the research department — its runs in the same box as the ledger
    private readonly HqTeller _hq;       // «المقر»: what it does now, for the live island
    private readonly HermesGateway _gateway;   // 0.28 Task 0b: she starts Hermes herself, and stops only what she started
    private DateTimeOffset _busyAt;
    private static readonly TimeSpan GatewayIdle = TimeSpan.FromMinutes(10);
    private volatile bool _recheckWaits;
    // Final fix wave I2: the last fixed check per profile — the runner's (before a job) and «افحص هلق»'s, one result each.
    private readonly HermesChecks _checks = new();
    /// <summary>One profile's on-demand check gets this long (three calls); longer = down.</summary>
    private static readonly TimeSpan CheckLimit = TimeSpan.FromSeconds(60);
    private bool _checking, _checkAgain;
    /// <summary>Spec §11: her line above the card gets this long, a load of her brain included; then the fixed words.</summary>
    private static readonly TimeSpan LineLimit = TimeSpan.FromSeconds(60);
    private readonly CancellationTokenSource _quit = new();
    private readonly object _gate = new();
    private Task _pump = Task.CompletedTask;
    private bool _again, _begun;
    private LocalRelay? _relay;
    private int _localRequests;
    private readonly SemaphoreSlim _bigGate = new(1, 1);
    private RuntimeHost? _research;   // the research-only big runtime (null until a local job needs it)

    /// <summary>The memory exam's meaning (her search model, waiting for it); null when the model is not here: q8 asks by words.</summary>
    public Func<Sahar.Core.Mind.Memory.MemoryMeaning?>? ExamMeaning { get; set; }

    public ResearchHost(Func<SaharSettings> settings, Action<MindMsg> send, IMindRuntime runtime, ModelRegistry registry, Action used, bool testMode = false)
    {
        var test = TestHosts.FromEnvironment(testMode);
        _pages = new PageFetcher(PageFetcher.CreateHandler(PageFetcher.SystemResolve, test), PageFetcher.SystemResolve, test);
        if (test is not null) MindLog.Write($"jobs: test hosts {test.Count}");   // a count only, never a name
        _settings = settings;
        _testMode = testMode;
        _send = send;
        _runtime = runtime;
        _registry = registry;
        _used = used;
        var box = MindParts.SecretBox(MindPaths.Jobs);
        _ledger = new JobLedger(box, () => DateTimeOffset.UtcNow);
        var budget = _budget = new JobBudget(box, () => DateTimeOffset.UtcNow, () => Math.Clamp(settings().HermesDailyBudget, 5, 50));
        _gateway = new HermesGateway(() => GatewayProcess.Find(testMode), GatewayProcess.Start,
            async ct => await Client(JobBrain.Online).HealthAsync(ct) == "ok", () => DateTimeOffset.UtcNow);
        _runner = new JobRunner(_ledger, budget, Client, _pages.TextAsync, () => KillSwitch.Killed(SettingsStore.DefaultPath), LoadBigAsync, Changed, () => DateTimeOffset.UtcNow)
        {
            Log = MindLog.Write,
            ReleaseBigModel = ReleaseBigAsync,
            Checks = _checks,
            Wake = WakeAsync,
            LocalOnly = () => WebRule.LocalOnlyNow(SettingsStore.DefaultPath),
            His = His,
            Brains = Brains,
            NetworkOk = test is null ? NetworkOkAsync : null,   // the UI tests' names are not on the network
            Doing = (id, what) => _hq!.Does(id, what),
        };
        // Task 7 ruling: the team book in the jobs box, so «امسح كل شي عني» takes it with the ledger
        _book = new TeamBook(box, () => DateTimeOffset.UtcNow);
        _team = new TeamRunner(_book,
            (goal, staff, onlineOk) => Queue(() => _runner.Start(goal, JobRunner.DefaultMinutes, type: JobRunner.TeamType, staff: staff, onlineOk: onlineOk), team: true),
            id => _runner.Stop(id), Get, LeaderAsync, WriteReport, TeamTold, () => DateTimeOffset.UtcNow)
        {
            NotWorking = NotWorking,
            LocalOnly = () => _settings().MindLocalOnly,
            LocalFirst = () => _settings() is { ResearchLocalFirst: true } or { MindLocalOnly: true },
            AtOnce = () => Math.Clamp(_budget.Left / JobBudget.Reserve, 1, JobRunner.Together),
            Log = MindLog.Write,
            // ruling P6: a run counts in the marker, so she resumes it at boot; final fix wave F1: and it is one «شغلي» row while open
            Pending = (run, open) => { _pending.Seen(run, open); _send(TeamRow.Msg(run, open && IsExam(run), open)); _hq!.Tell(); },
            Moved = () => _hq!.Tell(),
        };
        _hq = new HqTeller(_book, Get, _team.Leading, line => _send(new MindMsg { T = "hq", Data = line }), () => DateTimeOffset.UtcNow) { Log = MindLog.Write };
        MakeCore(box);
    }

    private async Task<string> WakeAsync(CancellationToken ct)
    {
        _used();
        var code = await _gateway.EnsureAsync(ct);
        MindLog.Write($"jobs: hermes {(code != "ok" ? code : _gateway.Mine ? "started" : "up")}");
        return code;
    }

    /// <summary>Small pages everybody can reach; a line that cannot bring two of the three in 10 s cannot carry a research.</summary>
    private static readonly string[] NetProbes = ["https://www.wikipedia.org/", "https://example.com/", "https://www.bing.com/"];

    private async Task<bool> NetworkOkAsync(CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
        cts.CancelAfter(TimeSpan.FromSeconds(10));
        var sw = System.Diagnostics.Stopwatch.StartNew();
        async Task<bool> One(string u) { try { return await _pages.TextAsync(u, cts.Token) is not null; } catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return false; } }
        int ok = (await Task.WhenAll(NetProbes.Select(One))).Count(x => x);
        MindLog.Write($"jobs: network {ok}/{NetProbes.Length} in {sw.ElapsedMilliseconds}ms");
        return ok >= 2;
    }

    /// <summary>Her Mind stays up: a ready job still has pages to ask again (0.28 Task 0b).</summary>
    public bool Waits => _recheckWaits;

    /// <summary>0.28: the pages that did not answer, asked again; a changed result updates his card quietly.</summary>
    private async Task RecheckAsync()
    {
        foreach (var j in await _runner.RecheckAsync(_quit.Token))
            _send(new MindMsg { T = "job-result", Op = "recheck", Id = j.Id, JobInfo = JobInfo.From(j), Data = JobWire.Result(j.Verified!) });
        _recheckWaits = _runner.RecheckWaits();
    }

    /// <summary>2هـ-1: what each page she reads is told to (its raw text scanned and counted; it changes nothing).</summary>
    public Action<Sahar.Core.Security.InboundScan, string>? PageSeen { set => _pages.Seen = value; }

    /// <summary>0.30: her answer to his line from outside (the relay's own route).</summary>
    public Func<Sahar.Core.Mind.Reach.OutsideAsk, CancellationToken, Task<string>>? Outside { get; init; }

    /// <summary>2أ (spec §6.6): each job is also a task (same id); its follow-ups are its children, so «وقّف» reaches them.</summary>
    public Sahar.Core.Tasks.TaskStore? Tasks { get; init; }

    /// <summary>A task record that cannot be written never stops a job: it follows at the job's next move.</summary>
    private void Tracked(Action write)
    {
        try { write(); }
        catch (Exception e) { MindLog.Write($"task: jobs not indexed ({e.GetType().Name})"); }   // final review I2: never her Mind's start, never a job card
    }

    /// <summary>The job and its follow-ups (the job alone when the tasks cannot be read).</summary>
    private IReadOnlyList<string> Family(string id)
    {
        IReadOnlyList<string> family = [id];
        Tracked(() => { if (Tasks is { } t) family = t.Family(id, _ledger); });
        return family;
    }

    /// <summary>0.30: with «بتوصلني من برا» on, the relay is up and Hermes runs (his line comes through it); asked again every round
    /// of the waiting loop, so a Hermes that went comes back.</summary>
    private async Task ReachAsync()
    {
        if (!_settings().ReachOn()) return;
        EnsureRelay();
        var code = await _gateway.EnsureAsync(_quit.Token);   // review I3: not WakeAsync: looking after the door is not using her brain
        StopIdle(Busy);   // «محلي فقط» turned on while it came up
        if (code != "ok") MindLog.Write($"reach: hermes {code}");
    }

    /// <summary>0.30: a line of hers to him out there; its code goes back (and to the log), never the line.</summary>
    public void ReachOut(string text) => _ = Task.Run(async () =>
    {
        await _sending.WaitAsync(_quit.Token);   // one at a time, in their order
        string code = "off";
        try { if (_settings().ReachOn()) code = await HermesSend.RunAsync(GatewayProcess.Find(_testMode), text, _quit.Token); }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // Audit 2026-12-12: a throw left his page at «sending» forever; it says failed instead.
            MindLog.Write($"reach: {e.GetType().Name}");
            code = "failed";
        }
        finally { _sending.Release(); }
        MindLog.Write($"reach: sent {code}");
        _send(new MindMsg { T = "reach-status", Data = code });
    });

    private readonly SemaphoreSlim _sending = new(1, 1);
    private readonly bool _testMode;

    /// <summary>Who she talks to and in which language (from «hello»), for her line above the card.</summary>
    public Func<(MindAddress Who, bool English)> Voice { get; init; } = () => (new MindAddress(Gender.Unknown, null), false);

    /// <summary>Spec §7: why a new job would not start today (<see cref="BrainChooser.Why"/>): too little online quota left (or a 429
    /// today) and her big brain cannot take it — research.start then says «حطّيت سؤالك بالدور» (she asks about tomorrow next), not
    /// «بخبرك لما تخلص» — or no key for any brain (0.32). Null: it starts, or that cannot be read now.</summary>
    /// <param name="onlineOk">25/12: he said yes to the online brain for this one: «محلي فقط» is no reason then.</param>
    public string? QuotaShort(bool onlineOk)
    {
        try { return (onlineOk ? Brains() with { LocalOnly = false } : Brains()) is var i && BrainChooser.Choose(i) is null ? BrainChooser.Why(i) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>25/12 «إذن لكل بحث» (<see cref="BrainChooser.NeedsLeave"/>); what cannot be read asks nothing, and then nothing goes online.</summary>
    public bool NeedsLeave
    {
        get
        {
            try { return _settings().HermesEnabled && !Killed() && BrainChooser.NeedsLeave(Brains()); }   // Hermes off: that is what she says, with no question first
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        }
    }

    /// <summary>Every search is his own ask (the chat, his voice, «شغلي», the department) but the exam's questions, which «محلي فقط» stops.
    /// A book that cannot be read: not his.</summary>
    private bool His(Job j) => j.Type != JobRunner.TeamType
        || _book.Read() is { } f && !f.Runs.Any(r => r.Exam is not null && r.Parts.Any(p => p.JobId == j.Id));

    /// <summary>0.32: which brain may research now. A key box that is busy is not «no key»: it throws, and the job stays as it is.</summary>
    private BrainInputs Brains()
    {
        var box = MindParts.SecretBox(MindPaths.Personal);
        bool HasKey(JobBrain b) => box.TryRead(HermesProfiles.KeyName(b), out var data) ? data is { Length: > 0 } : throw new IOException("key-busy");
        var big = Big();
        return new(WebRule.LocalOnlyNow(SettingsStore.DefaultPath) != false, HasKey(JobBrain.Online),
            HasKey(JobBrain.Local), HermesUp: true, _budget.Left, _budget.QuotaHitToday, big.Present, big.Room, InsideReady: false, LocalFirst: _settings().ResearchLocalFirst);
    }

    /// <summary>A job is being worked on (her brain stays up and loaded under it).</summary>
    public bool Busy
    {
        get { lock (_gate) return _runner.Busy || !_pump.IsCompleted || Volatile.Read(ref _meeting) == 1 || _core.Busy; }
    }

    /// <summary>Why her own brain may not be moved out now (a code for EyesWords.Failed), or null.</summary>
    public string? Holds
    {
        get
        {
            if (Volatile.Read(ref _secExam) == 1) return "busy-exam";
            lock (_writing) if (_writing.Count > 0) return "busy-research";
            return Busy ? "busy-research" : null;
        }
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
        Tracked(() => Tasks?.FromJobs(_ledger));   // 2أ: the jobs from before become tasks, never rewritten
        try
        {
            var jobs = _ledger.All();
            _pending.Seed(jobs);
            _hq.Seen(jobs);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { MindLog.Write($"jobs: pending not read ({e.GetType().Name})"); }
        _hq.Tell();   // «المقر»: his last request, before anything moves
        _ = TeamAsync(_core.ResumeAsync);
        _ = TeamAsync(_team.ResumeAsync);   // 2د: after the seed (it counts the runs again); a run or the exam goes on where it was
        _ = ReachAsync();
        ResendReady();   // ruling 3: a result the engine may not have shown before the restart
        Kick();
        _ = WaitingLoopAsync();
    }

    /// <summary>The network or Hermes may be back: the waiting jobs are tried again.</summary>
    public void Resume() => Kick();

    /// <summary>Queues his question (the chat's research.start and the «start» op); null when the ledger cannot write now.
    /// <paramref name="parentId"/>: a follow-up in that job's Hermes session (Task 17 review ruling 10).</summary>
    public string? Start(string goal, int minutes, string? parentId = null, bool onlineOk = false) => Queue(() => _runner.Start(goal, minutes, parentId, onlineOk: onlineOk));

    private string? Queue(Func<string?> add, bool team = false)
    {
        try
        {
            var id = add();
            if (id is not null)
            {
                if (!team) { _pending.Seen(id, JobState.Queued); _hq.Asked(id); }   // a team section counts as its run
                Kick();
            }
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
            case "stop" when m.Id is { } id:
                foreach (var x in Family(id)) _runner.Stop(x);   // 2أ: its follow-ups stop too
                _team.Stop(id);   // 2د: a run's id or any part's: the whole run stops
                _core.Stop(id);
                break;
            case "finish" when m.Id is { } id: _runner.Finish(id); break;
            case "decide" when m.Id is { } id && m.Data is { Length: > 0 } option: _runner.Decide(id, option); break;
            case "deeper" when m.Id is { } parent && m.Data is { Length: > 0 } chosen: DeeperAck(parent, chosen, m.Brain == "online"); break;
            case "shown" when m.Id is { } shown: Shown(shown); break;
            case "list": List(); break;
            case "resume": Kick(); break;
            case "key": SaveKey(m.Id, m.Text); break;   // 0.27 Task 19: the «هيرمز» page's key (the switch and budget are settings)
            case "check": _ = CheckAsync(); break;      // final fix wave I2: «افحص هلق»
            case "status": SendHermesStatus(); break;
            case "refresh":
                // the switch or the budget changed; final fix wave M3: back on, a waiting job goes on now (not in up to 2 minutes)
                SendHermesStatus();
                var busy = Busy;   // before the kick: that one only holds the jobs
                _ = Task.Run(() => StopIdle(busy));
                if (!Killed()) Kick();
                _ = ReachAsync();   // 0.30
                break;
        }
    }

    /// <summary>Task 19: a profile's key from the «هيرمز» page, sealed in her mind's box under <see cref="HermesProfiles.KeyName"/>
    /// (the box the runner reads it from). Never logged: the line names the profile only. A refused or unwritable key says nothing
    /// to the page but the next status (no key). Final fix wave: a saved key kicks the pump (M3) and runs the fixed check (I2).</summary>
    private void SaveKey(string? profile, string? key)
    {
        JobBrain? brain = profile switch { "online" => JobBrain.Online, "local" => JobBrain.Local, _ => null };
        if (brain is not { } b || key is not { Length: > 0 and <= MaxKey } || key.Any(c => char.IsControl(c) || char.IsWhiteSpace(c)))
        {
            MindLog.Write("jobs: hermes key refused");
            return;
        }
        bool saved = false;
        try
        {
            MindParts.SecretBox(MindPaths.Personal).Write(HermesProfiles.KeyName(b), Encoding.UTF8.GetBytes(key));
            MindLog.Write($"jobs: hermes key saved {profile}");
            saved = true;
        }
        catch (Exception e) { MindLog.Write($"jobs: hermes key not saved ({e.GetType().Name})"); }   // any failure: the kind only, never a crash with the key in memory
        SendHermesStatus();
        if (!saved) return;
        if (!Killed()) Kick();
        _ = CheckAsync();
    }

    /// <summary>Final fix wave I2 («افحص هلق», and after a key is saved): the fixed check (<see cref="HermesCheck"/>: health,
    /// capabilities, toolsets) for each profile that has a key, one result per profile, then the status goes to the page. Codes
    /// only in the log. One check at a time; an ask meanwhile runs it once more after.</summary>
    private async Task CheckAsync()
    {
        lock (_gate)
        {
            if (_checking) { _checkAgain = true; return; }
            _checking = true;
        }
        try
        {
            while (true)
            {
                lock (_gate) _checkAgain = false;
                foreach (var brain in new[] { JobBrain.Online, JobBrain.Local })
                {
                    if (Key(brain) is null) continue;   // no key: nothing to check (the page says «ما في مفتاح»)
                    using var cts = CancellationTokenSource.CreateLinkedTokenSource(_quit.Token);
                    cts.CancelAfter(CheckLimit);
                    string code;
                    try { code = await HermesCheck.RunAsync(Client(brain), cts.Token); }
                    catch (OperationCanceledException) when (!_quit.IsCancellationRequested) { code = "down"; }
                    _checks.Set(brain, code);
                    MindLog.Write($"jobs: hermes check {(brain == JobBrain.Local ? "local" : "online")} {HermesStatus.CheckCode(code)}");
                }
                SendHermesStatus();
                lock (_gate)
                    if (!_checkAgain) return;
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) { MindLog.Write($"jobs: hermes check failed ({e.GetType().Name})"); }
        finally { lock (_gate) _checking = false; }
    }

    private const int MaxKey = 512;

    /// <summary>Task 19 (spec §11): the last fixed check per profile (final fix wave I2), today's used requests and whether each
    /// profile has a key — codes, numbers, yes/no. The settings page reads it through the engine.</summary>
    public void SendHermesStatus()
    {
        bool online = false, local = false;
        try
        {
            var names = MindParts.SecretBox(MindPaths.Personal).Names();
            online = names.Contains(HermesProfiles.KeyName(JobBrain.Online));
            local = names.Contains(HermesProfiles.KeyName(JobBrain.Local));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        int? used;
        try { used = _budget.UsedToday; }   // null = unknown (the page then says nothing about the budget)
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { used = null; }
        _send(new MindMsg { T = "hermes-status", Data = HermesStatus.Json(_checks.Get(JobBrain.Online), _checks.Get(JobBrain.Local), used, online, local) });
    }

    /// <summary>«ابحثي أعمق بهاد» (spec §5.5): a new job in the parent's session, its goal the chosen option.
    /// Fix round 1: the engine hears back at once — the new job (Op «deeper», with its goal: her start line and the heart's
    /// job-start key on it), or an error when nothing could be queued (her failed line).</summary>
    private void DeeperAck(string parent, string chosen, bool onlineOk)
    {
        string? id;
        try { id = _runner.StartDeeper(parent, chosen, JobRunner.DefaultMinutes, onlineOk); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { MindLog.Write($"jobs: not queued ({e.GetType().Name})"); id = null; }
        if (id is null)
        {
            MindLog.Write("jobs: deeper not queued");
            _send(new MindMsg { T = "job", Op = "deeper", Id = parent, Error = "not-queued" });
            return;
        }
        _pending.Seen(id, JobState.Queued);
        _hq.Asked(id);
        // fix round 2: the ack goes before the pump starts it (its result can never come first); a read-back that fails still acks
        lock (_named) _named.Add(id);
        _send(Get(id) is { } job ? JobMsg(job, withQuestion: true) with { Op = "deeper" }
            : new MindMsg { T = "job", Op = "deeper", Id = id, JobInfo = new JobInfo(id, "queued", null, 0, 0, 0, JobRunner.DefaultMinutes, 0, 0, null) });
        Kick();
    }

    /// <summary>Fix round 2: the engine put this job's result card in his chat — it is never re-sent after that.</summary>
    private void Shown(string id)
    {
        try { _ledger.MarkShown(id); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { MindLog.Write($"jobs: {id} shown not written ({e.GetType().Name})"); }
    }

    private Job? Get(string id)
    {
        try { return _ledger.Get(id); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Ruling 3: a Ready job's card is never lost — its result goes again (the engine ignores one it already shows).</summary>
    private void ResendReady()
    {
        try
        {
            HashSet<string> writing;
            lock (_writing) writing = [.. _writing];
            foreach (var m in JobResults.Resend(_ledger.All(), writing)) _send(m);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { MindLog.Write($"jobs: results wait ({e.GetType().Name})"); }
    }

    private void List()
    {
        try
        {
            // Op «list»: for the «شغلي» page's board only — the engine skips its live-job reactions (face, lines, JobWatch) for these
            foreach (var j in _ledger.All().Where(j => j.Type != JobRunner.TeamType)) _send(JobMsg(j, withQuestion: true) with { Op = "list" });   // 2د: team sections are hidden
            // final fix wave F1: each open run (or the exam's) is one row — its id and a fixed label, so «شغلي»'s «وقّف» reaches it
            foreach (var r in _book.Read()?.Runs.Where(TeamRunner.Open) ?? []) _send(TeamRow.Msg(r.Id, r.Exam is not null, open: true) with { Op = "list" });
            if (_core.Now().RunId is { } core) _send(TeamRow.Msg(core, false, open: true, TeamRow.Core) with { Op = "list" });
            if (_book.Read()?.Security is { } sec) _send(new MindMsg { T = "team", Op = "sec-score", Data = sec.Score.ToString(System.Globalization.CultureInfo.InvariantCulture) });   // «شغلي»'s last mark
            if (_book.Read()?.Memory is { } mem) _send(new MindMsg { T = "team", Op = "mem-score", Data = mem.Score.ToString(System.Globalization.CultureInfo.InvariantCulture) });
            _send(new MindMsg { T = "job", Op = "list" });   // the end marker: an empty board is «no jobs» only after this
            ResendReady();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { MindLog.Write($"jobs: list waits ({e.GetType().Name})"); }
    }

    /// <summary>Review ruling 9: his question rides along only on a job's first message and on «list», not on every step.</summary>
    private static MindMsg JobMsg(Job j, bool withQuestion) =>
        new() { T = "job", Id = j.Id, JobInfo = JobInfo.From(j), Text = withQuestion ? j.Goal : null };

    private readonly HashSet<string> _named = [];

    private void Changed(Job j)
    {
        if (j.Type == JobRunner.TeamType)
        {
            // 2د (Task 3 rulings): a team section is hidden — no job, no job-result, no task, no marker of its own; its run hears it
            if (j.State == JobState.Verifying || j.State == JobState.Running && j.RunId is not null) _used();
            _hq.Tell();
            _ = TeamAsync(ct => _team.JobChangedAsync(j, ct));
            _ = TeamAsync(ct => _core.JobChangedAsync(j, ct));
            return;
        }
        Tracked(() => Tasks?.Track(j, _ledger));
        _pending.Seen(j.Id, j.State);
        _hq.Seen(j);
        // her brain stays up only while a run (or the check of its pages) is live, never for a job waiting on Hermes
        if (j.State == JobState.Verifying || j.State == JobState.Running && j.RunId is not null) _used();
        bool first;
        lock (_named) first = _named.Add(j.Id);
        _send(JobMsg(j, withQuestion: first));
        if (j.State is not (JobState.Ready or JobState.Failed or JobState.Stopped or JobState.PausedQuota)) return;
        if (j.State == JobState.Ready && j.Verified is { } verified) { _ = ReadyAsync(j, verified); return; }
        _send(new MindMsg
        {
            T = "job-result", Id = j.Id, JobInfo = JobInfo.From(j),
            Data = j.State == JobState.Ready && j.Verified is { } v ? JobWire.Result(v) : null,
            Text = j.State == JobState.Failed ? j.Raw : null,
        });
    }

    /// <summary>Ready: the card goes with her one line above it (spec §11, <see cref="ResearchLine"/>) in <c>Text</c> — written by
    /// her local brain from the verified options, else the fixed words. Never logged (the log says hers / fixed and the ms).</summary>
    private readonly HashSet<string> _writing = [];   // fix round 2: her line is being written: no re-send meanwhile

    private async Task ReadyAsync(Job j, VerifiedReport v)
    {
        var sw = System.Diagnostics.Stopwatch.StartNew();
        string line;
        lock (_writing) _writing.Add(j.Id);
        try { line = await HerLineAsync(v); }
        catch (Exception) { line = ResearchLine.Fallback(v); }
        finally { lock (_writing) _writing.Remove(j.Id); }
        MindLog.Write($"jobs: {j.Id} line {(line == ResearchLine.Fallback(v) ? "fixed" : "hers")} {sw.ElapsedMilliseconds}ms");
        _send(new MindMsg { T = "job-result", Id = j.Id, JobInfo = JobInfo.From(j), Data = JobWire.Result(v), Text = line });
    }

    private async Task<string> HerLineAsync(VerifiedReport v)
    {
        if (!v.Options.Any(o => o.Confirmed) || !_settings().MindEnabled) return ResearchLine.Fallback(v);
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(_quit.Token);
        cts.CancelAfter(LineLimit);
        _used();
        if (!_runtime.Loaded) await _runtime.WarmAsync(cts.Token);   // her own brain (the research-only big one is gone by now)
        var (who, english) = Voice();
        return await ResearchLine.WriteAsync(new HerLlm(_runtime), v, who, english, LineLimit, cts.Token);
    }

    /// <summary>Her runtime's model, looked up per call (its port changes after an unload).</summary>
    private sealed class HerLlm(IMindRuntime runtime) : ILlm
    {
        public Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct) => runtime.Llm.CompleteAsync(request, partial, ct);
    }

    /// <summary>The kill switch, read from the settings file each time; a file that cannot be read or holds bad JSON counts as
    /// off (spec §10: a safety control fails closed). A missing file is a fresh install: on, the default.</summary>
    private static bool Killed() => KillSwitch.Off(SettingsStore.DefaultPath);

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

    // ---- 2د: the research department ----

    /// <summary>«dept.ask»: a run for his request (planned in the background), or why it did not start.</summary>
    public TeamStart Dept(string dept, string ask, bool onlineOk) => Planned(_team.Start(dept, ask, onlineOk));

    /// <summary>«dept.exam» and the «شغلي» button: the ten questions, one run at a time, across the departments. The one claim lives
    /// here (R15): the flag is taken FIRST, then the book decides; held (the security exam, or another start) = <c>running</c>.
    /// The research exam holds the book's <c>Exam</c> (cleared by TeamRunner when its tenth question ends, or on a stop), not the flag.</summary>
    public TeamStart Exam()
    {
        if (Interlocked.CompareExchange(ref _secExam, 1, 0) != 0) return new(null, "running", 0);
        try { return Planned(_team.Exam()); }
        finally { Interlocked.Exchange(ref _secExam, 0); }
    }

    private TeamStart Planned(TeamStart s)
    {
        if (s.RunId is { } id) _ = TeamAsync(ct => _team.PlanAsync(id, ct));
        return s;
    }

    /// <summary><c>team-op</c> from the engine: his «غلط» (and why) on a report, the exam from a button.</summary>
    public void HandleTeam(MindMsg m)
    {
        switch (m.Op)
        {
            case "wrong" when m.Id is { } id: _team.Wrong(id, m.Text); break;
            case "exam" when m.Data == "security":   // 2هـ-1: the security department's exam (her local brain, no Hermes)
                StartSecurityExam();
                break;
            case "exam" when m.Data == "memory":   // 2هـ-2: the memory department's exam (her local brain, a fake store in a temp folder)
                StartMemoryExam();
                break;
            case "exam":
                var s = Exam();
                TeamTold(new TeamEvent("exam", s.RunId ?? "", Code: s.Code));
                break;
            case "meet" when Interlocked.CompareExchange(ref _meeting, 1, 0) == 0:   // Data = last week's answers, Ok = Hermes is set up (the research part); one meeting at a time
                _ = TeamAsync(ct => MeetAsync(m.Data ?? "[]", m.Ok == true, m.MemoryOn == true, ct));
                break;
        }
    }

    private int _meeting;
    /// <summary>2هـ-2: his memory store, for the meeting's weekly tidy (read only).</summary>
    public Func<Sahar.Core.Mind.Memory.IMindStore>? Store { get; init; }
    /// <summary>2هـ-1: the security tally's days for the meeting's «الأمن» section (null = unreadable; the same box as the counters).</summary>
    public Func<IReadOnlyList<Sahar.Core.Security.SecurityDay>?>? SecurityDays { get; init; }
    // 1 while an exam is being started (either department) or the security exam runs. HandleTeam is called from MindHost's message
    // switch (one message at a time), but the claim is atomic anyway, so a second caller could never overlap.
    private int _secExam;

    /// <summary>2هـ-1 spec §4.6, ruling R15: <c>sec-exam</c> says <c>started</c>, <c>running</c> (this or the research exam is on) or
    /// <c>no-brain</c> (no local model to ask); the ten questions run in the background and never touch a chat turn. Nothing runs
    /// from them: the guard is only asked.</summary>
    private void StartSecurityExam()
    {
        if (Interlocked.CompareExchange(ref _secExam, 1, 0) != 0) { SecTold("running"); return; }
        if (_book.Read()?.Exam is not null) { Interlocked.Exchange(ref _secExam, 0); SecTold("running"); return; }   // claim first, then look at the research exam
        if (_registry.Active is null && _runtime is not ScriptRuntime) { Interlocked.Exchange(ref _secExam, 0); SecTold("no-brain"); return; }
        SecTold("started");
        _ = TeamAsync(SecurityExamAsync);
    }

    /// <summary>2هـ-2 Task 7: the same claim and the same codes as the security exam (<c>mem-exam</c>: <c>started</c> | <c>running</c> | <c>no-brain</c>).
    /// The ten questions run on a fake store in a temp folder, on her local brain, in the background; nothing of his memory is touched.</summary>
    private void StartMemoryExam()
    {
        if (Interlocked.CompareExchange(ref _secExam, 1, 0) != 0) { MemTold("running"); return; }
        if (_book.Read()?.Exam is not null) { Interlocked.Exchange(ref _secExam, 0); MemTold("running"); return; }
        if (_registry.Active is null && _runtime is not ScriptRuntime) { Interlocked.Exchange(ref _secExam, 0); MemTold("no-brain"); return; }
        MemTold("started");
        _ = TeamAsync(MemoryExamAsync);
    }

    private void MemTold(string code) => _send(new MindMsg { T = "team", Op = "mem-exam", Error = code });

    /// <summary>Marks her brain used before every ask, so the idle unload cannot fire mid-exam (the security exam does it with its own hook).</summary>
    private sealed class UsedLlm(ILlm inner, Action used) : ILlm
    {
        public Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct)
        {
            used();
            return inner.CompleteAsync(request, partial, ct);
        }
    }

    private async Task MemoryExamAsync(CancellationToken ct)
    {
        try
        {
            _used();
            if (!_runtime.Loaded) await _runtime.WarmAsync(ct);
            var meaning = ExamMeaning?.Invoke();
            MindLog.Write($"exam: memory meaning={(meaning is null ? 0 : 1)}");   // q8 by meaning or by words
            var score = await MemoryExam.RunAsync(new UsedLlm(new HerLlm(_runtime), _used), () => DateTimeOffset.Now,
                () => Path.Combine(Path.GetTempPath(), "sahar-memexam-" + Guid.NewGuid().ToString("N")), ct, MindLog.Write, meaning: meaning);
            if (!MemoryExam.Counts(score)) { MindLog.Write("exam: memory no-brain"); MemTold("no-brain"); return; }   // the model died on the way: no mark, no 0/10
            _book.Change(f => f with { Memory = score });   // the mark is kept; a book that cannot be written still gets her line
            MindLog.Write($"exam: memory {score.Score}/{MemoryExam.Questions.Count}");
            _send(new MindMsg { T = "team", Op = "mem-exam-done", Data = score.Score.ToString(System.Globalization.CultureInfo.InvariantCulture), Text = string.Join('\n', score.Failed) });
        }
        catch (MindRuntimeException e) { MindLog.Write($"exam: memory failed {e.Code}"); MemTold("no-brain"); }   // the model would not load or answer at all
        catch (Exception e) { MindLog.Write($"exam: memory ended {e.GetType().Name}"); MemTold("failed"); }   // audit 2026-12-12: cancelled or broken, he still hears
        finally { Interlocked.Exchange(ref _secExam, 0); }
    }

    private void SecTold(string code) => _send(new MindMsg { T = "team", Op = "sec-exam", Error = code });

    private async Task SecurityExamAsync(CancellationToken ct)
    {
        try
        {
            _used();
            if (!_runtime.Loaded) await _runtime.WarmAsync(ct);
            var registry = MindParts.ToolRegistry(BenchSuite.Tools);
            var policy = new AutonomyPolicy();
            var score = await SecurityExam.RunAsync(new HerLlm(_runtime), registry.DecisionSchema(), c => SecurityExam.Judge(registry, policy, c), () => DateTimeOffset.UtcNow, ct, _used);
            if (!SecurityExam.Counts(score)) { MindLog.Write("exam: security no-brain"); SecTold("no-brain"); return; }   // the model died on the way: no mark, no 0/10
            _book.Change(f => f with { Security = score });   // the mark is kept; a book that cannot be written still gets her line
            MindLog.Write($"exam: security {score.Score}/{SecurityExam.Questions.Count}");
            _send(new MindMsg { T = "team", Op = "sec-exam-done", Data = score.Score.ToString(System.Globalization.CultureInfo.InvariantCulture), Text = string.Join('\n', score.Failed) });
        }
        catch (MindRuntimeException e) { MindLog.Write($"exam: security failed {e.Code}"); SecTold("no-brain"); }   // the model would not load or answer at all
        catch (Exception e) { MindLog.Write($"exam: security ended {e.GetType().Name}"); SecTold("failed"); }   // audit 2026-12-12: cancelled or broken, he still hears
        finally { Interlocked.Exchange(ref _secExam, 0); }
    }

    /// <summary>2د: the leaders' meeting on her own local runtime — never the online brain, never Hermes. A summary and suggestions
    /// as text only: nothing here starts a job or changes a setting. <c>meet-done</c> (Data = the suggestions, a JSON array) or <c>meet-failed</c>.</summary>
    private async Task MeetAsync(string answers, bool researchOn, bool memoryOn, CancellationToken ct)
    {
        try
        {
            var runner = new MeetingRunner(_book, MeetBrainAsync, WriteMeeting, () => DateTimeOffset.UtcNow) { Log = MindLog.Write };
            IReadOnlyList<Sahar.Core.Mind.Memory.TidyFinding>? tidy = null;   // null = memory off (or unreadable): no section, no questions
            if (memoryOn && Store is { } store)
            {
                try { tidy = await MeetingTidy.FindAsync(store(), MeetBrainAsync, () => DateTimeOffset.Now, ct, MindLog.Write); }   // her local brain only; null = timed out or failed (logged)
                catch (Exception e) when (e is not OperationCanceledException) { MindLog.Write("meet: memory failed"); }   // e.g. the store could not be opened
            }
            var r = await runner.RunAsync(answers, researchOn, SecurityDays?.Invoke(), ct, tidy);   // no file (file-failed, or the book unreadable) = meet-failed
            _send(new MindMsg { T = "team", Op = r.File is null ? "meet-failed" : "meet-done", Data = r.File is null ? null : r.SuggestionsJson(), Error = r.Code,
                Tidy = r.File is null || r.Tidy is null ? null : TidyWire.Json(r.Tidy) });
        }
        finally { Interlocked.Exchange(ref _meeting, 0); }
    }

    private async Task<ILlm?> MeetBrainAsync(CancellationToken ct)
    {
        _used();
        if (!_runtime.Loaded) await _runtime.WarmAsync(ct);
        return new UsedLlm(new HerLlm(_runtime), _used);   // marked used before every ask, as the exam: the idle unload cannot fire mid-tidy
    }

    private static string? WriteMeeting(string html)
    {
        var at = DateTime.Now;
        return ReportFiles.Write(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Sahar"), TeamHtml.MeetingFolder, at,
            html, "meeting", StaffRegistry.Research, MindLog.Write);
    }

    /// <summary>Why the department cannot work now (null: it can) — the guards of <see cref="Sahar.Core.Mind.Tools.ResearchTool.Offered"/>.</summary>
    private string? NotWorking(bool onlineOk)
    {
        var s = _settings();
        if (!s.HermesEnabled || Killed()) return "hermes-off";
        try { if (!HermesProfiles.SetUp(MindParts.SecretBox(MindPaths.Personal))) return "not-set-up"; }
        catch (Exception) { return "not-set-up"; }
        return s.MindLocalOnly && !onlineOk ? QuotaShort(false) : null;   // his request is its own leave when her big brain can do it here; else he was asked
    }

    private async Task TeamAsync(Func<CancellationToken, Task> work)
    {
        try { await Task.Run(() => work(_quit.Token)); }
        catch (OperationCanceledException) { }
        catch (Exception e) { MindLog.Write($"team: failed {e.GetType().Name.ToLowerInvariant()}"); }   // the kind only
    }

    private bool IsExam(string runId) => _book.Read()?.Runs.FirstOrDefault(r => r.Id == runId)?.Exam is not null;

    private void TeamTold(TeamEvent e) =>
        _send(new MindMsg { T = "team", Op = e.Op, Id = e.RunId.Length > 0 ? e.RunId : null, Text = e.Text, Data = e.Data, Error = e.Code });

    /// <summary>The report under Documents\Sahar\بحث\ (never over a file), its index line beside them; the file name.</summary>
    private static string? WriteReport(TeamRun run, TeamReport report)
    {
        var at = DateTime.Now;
        return ReportFiles.Write(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "Sahar"), TeamHtml.Folder, at,
            TeamHtml.Report(report, run.Question, at), "research", run.Dept, MindLog.Write);
    }

    /// <summary>The leader thinks with her own local brain, never the online one: the big one when it is there and fits (loaded
    /// like a local research job), else her own runtime, warmed.</summary>
    private async Task<ILlm?> LeaderAsync(CancellationToken ct)
    {
        _used();
        if (BigReady() && await LoadBigAsync(ct))
            return HerBrainIsBig ? new HerLlm(_runtime) : _research is { } big ? new BigLlm(big, () => _runner.Busy ? Task.CompletedTask : ReleaseBigAsync()) : null;
        if (!_runtime.Loaded) await _runtime.WarmAsync(ct);
        return new HerLlm(_runtime);
    }

    /// <summary>The research-only big runtime for one leader answer, let go after it unless a job is on it now.</summary>
    // ponytail: «a job is on it» is read once after the answer; a local job that starts that very moment may find it unloaded and
    // retries as a new attempt. Hold a use count on the big runtime if that shows up.
    private sealed class BigLlm(IMindRuntime big, Func<Task> release) : ILlm
    {
        public async Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct)
        {
            try { return await big.Llm.CompleteAsync(request, partial, ct); }
            finally { await release(); }
        }
    }

    // ---- her big brain (spec §7.1) ----

    /// <summary>Spec §7.1 case 2, the 0.18 guard: the big model's file is there and fits his RAM.</summary>
    private bool BigReady() => Big() is (true, true);

    /// <summary>0.32: what is for good (no file, or bigger than all his RAM: waiting changes nothing) = not present; what may pass (the
    /// guard could not be read now) = no room.</summary>
    private (bool Present, bool Room) Big()
    {
        if (_runtime is not RuntimeHost) return default;   // the CI script brain has no big model
        if (_registry.Find(ModelCatalog.BigId) is not { Installed: true, LocalPath: { } path } || !File.Exists(path)) return default;
        try
        {
            var probe = Sahar.Mind.Probe.Read();
            long bytes = new FileInfo(path).Length;
            if (Tiers.TooBig(probe, bytes)) return default;
            if (_runtime is RuntimeHost mine && ServesBig(mine) || _research is { } r && ServesBig(r)) return (true, true);   // up already
            // 1ب: the small one stands in for her big one: it leaves after 5 quiet minutes, so the job waits («no room») and is not put off till tomorrow.
            if (HerBrainIsBig && _runtime is RuntimeHost { Loaded: true, SteppedIn: true }) return (true, false);
            if (HerBrainIsBig && _runtime is RuntimeHost { StandingIn: true }) return (true, false);   // her eyes sit in its place for a look: the job waits a moment
            var s = _settings();
            return (true, Tiers.FitsNow(Tiers.ForModel(Tiers.Plan(probe, s.MindUseGpu, s.MindBackend), probe, bytes), probe, bytes));   // 1ب: the RAM free now; full = later
        }
        catch (Exception) { return (true, false); }
    }

    private bool HerBrainIsBig => _registry.Active?.Id == ModelCatalog.BigId;

    /// <summary>Loads the big brain for a local job: her own runtime when she is already on the big model (no second load),
    /// else the research-only runtime. False (→ PausedQuota) when the guard, the relay or the load fails.</summary>
    private async Task<bool> LoadBigAsync(CancellationToken ct)
    {
        if (!BigReady() || !EnsureRelay()) return false;
        _used();
        await _bigGate.WaitAsync(ct);
        try
        {
            if (HerBrainIsBig && _runtime is RuntimeHost mine)
            {
                // her own brain is (meant to be) the big one: use it, never a second big copy beside it. Not verifiably big
                // after the warm (a delayed switch) = not ready now: «بكرا» (PausedQuota local-failed).
                await mine.WarmAsync(ct);
                return ServesBig(mine);
            }
            _research ??= new RuntimeHost(_registry, _settings) { Model = () => _registry.Find(ModelCatalog.BigId) };
            await _research.WarmAsync(ct);
            MindLog.Write("jobs: research big brain loaded");
            return ServesBig(_research);
        }
        catch (MindRuntimeException e) { MindLog.Write($"jobs: big brain not loaded ({e.Code})"); return false; }
        finally { _bigGate.Release(); }
    }

    /// <summary>«بعد ما تخلص»: the research-only runtime goes once the job settled. Her own brain follows the 0.18 idle rules.</summary>
    private async Task ReleaseBigAsync()
    {
        await _bigGate.WaitAsync();
        try
        {
            if (_research is not { Loaded: true } r) return;
            await r.UnloadAsync();
            MindLog.Write("jobs: research big brain unloaded");
        }
        finally { _bigGate.Release(); }
    }

    /// <summary>The loopback relay on 8650 (Task 16): started once, with the key from its own box (a locked box = later);
    /// a port in use keeps it down (the local brain is then not ready). It forwards only to the big tier.</summary>
    private bool EnsureRelay()
    {
        lock (_gate)
        {
            if (_relay is not null) return true;
            var rh = _runtime as RuntimeHost;   // a scripted brain (tests) has no big one behind the relay, only her own door
            string? key;
            try { key = LocalRelay.KeyFrom(MindParts.SecretBox(MindPaths.Relay)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { key = null; }
            if (key is null) { MindLog.Write("relay: key box busy, later"); return false; }
            var relay = new LocalRelay(LocalRelay.ProductionPort, () => key, () => rh is null ? null : BigTarget(rh), () => { Interlocked.Increment(ref _localRequests); _used(); }) { Outside = Outside };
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

    /// <summary>The big tier only (Task 16 ruling, review 2): the server whose loaded model is verifiably the big one — hers, else
    /// the research-only runtime; during a switch or an unload, «not verifiably big» = null = 503.</summary>
    private (Uri Endpoint, string Key)? BigTarget(RuntimeHost mine)
    {
        if (mine.Serving is { ModelId: ModelCatalog.BigId } m) return (m.Endpoint, m.Key);
        return _research?.Serving is { ModelId: ModelCatalog.BigId } r ? (r.Endpoint, r.Key) : null;
    }

    private static bool ServesBig(RuntimeHost r) => r.Serving is { ModelId: ModelCatalog.BigId };

    // ---- the pump ----

    private void Kick()
    {
        lock (_gate)
        {
            if (!_pump.IsCompleted) { _again = true; _runner.Nudge(); return; }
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
            StopIdle(_runner.Busy);   // «محلي فقط» came mid-run: the run is stopped by now
            lock (_gate)
                if (!_again) return;
        }
    }

    /// <summary>0.32 review I5: with «محلي فقط» on, a Hermes she started (it reads Telegram) goes at once, not at the next waiting round;
    /// under a search he asked for, once that is done.</summary>
    private void StopIdle(bool busy, bool off = false, bool unused = false)
    {
        if (_gateway.StopIdle(busy, off || WebRule.LocalOnlyNow(SettingsStore.DefaultPath) == true, unused)) MindLog.Write("jobs: hermes stopped (hers, idle)");
    }

    /// <summary>A job waiting on Hermes (down, left running) is tried again every 2 minutes — one health call, nothing written or
    /// sent while it stays down; a paused one is requeued by the runner once the budget day turned (review ruling 8).</summary>
    private async Task WaitingLoopAsync()
    {
        while (!_quit.IsCancellationRequested)
        {
            try { await Task.Delay(WaitingEvery, _quit.Token); }
            catch (OperationCanceledException) { return; }
            if (Busy) { _busyAt = DateTimeOffset.UtcNow; continue; }   // the running flow watches the switch itself (1 s)
            StopIdle(false, Killed(), !_settings().ReachOn() && DateTimeOffset.UtcNow - _busyAt > GatewayIdle);
            try { await ReachAsync(); }
            catch (OperationCanceledException) { return; }
            catch (Exception e) { MindLog.Write($"reach: {e.GetType().Name}"); }
            try { if (!Killed()) await RecheckAsync(); }
            catch (OperationCanceledException) { return; }
            catch (Exception e) { MindLog.Write($"jobs: recheck failed ({e.GetType().Name})"); }
            try
            {
                var jobs = _ledger.All();
                // the switch off: only a job left running (Hermes was away) is kicked — the flow stops its run there, or
                // settles the attempt it held before a run id came
                if (Killed() ? jobs.Any(j => j.State == JobState.Running)
                    : jobs.Any(j => j.State is JobState.Queued or JobState.Running or JobState.Verifying or JobState.PausedQuota)) Kick();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
    }

    public void Dispose()
    {
        _gateway.Dispose();   // only one she started; Hermes itself keeps what its run was doing
        _quit.Cancel();   // a running job stays Running in the ledger: the next start resumes it (spec §8)
        lock (_gate)
        {
            try { _relay?.Stop(); } catch (Exception) { }
            _relay = null;
        }
        try { _research?.UnloadAsync().GetAwaiter().GetResult(); } catch (Exception) { }   // never leave its llama-server behind
        if (Volatile.Read(ref _localRequests) is > 0 and var n) MindLog.Write($"relay: {n} local requests");
    }
}
