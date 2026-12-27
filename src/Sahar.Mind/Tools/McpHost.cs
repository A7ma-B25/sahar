using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Settings;

namespace Sahar.Mind.Tools;

/// <summary>
/// 0.19 spec §4–§8: her tools in the Mind. The config (servers, their tools, his grants, the approved hashes) is sealed
/// in her box (<c>tools</c>), each server's secret apart (<c>tools-secrets</c>, never sent anywhere but to that
/// server). One MCP link per server, opened on first use and closed with the Mind. Before every call the server's list is
/// read again and merged (rug-pull guard): a tool that changed is not run. Calls 30 s, media 90 s. The page's ops come
/// as <c>tools</c> messages and always end with a <c>tools-status</c>. Logs: op codes, server index, tool name, ms.
/// </summary>
/// <param name="research">0.27 Jarvis: <c>research.start</c> is announced here too (not under «محلي فقط»: his question goes to the
/// web) and handed to this queue (question, minutes → the job id, or null when it cannot be queued now).</param>
/// <param name="researchShort">Spec §7: why a job would not start today (a short quota: she asks about tomorrow right after; 0.32
/// <c>no-brain</c>: no key for any brain); null = it starts.</param>
/// <param name="dept">2د: <c>dept.ask</c> (department, his request → the run, or why it did not start). Announced whenever there is a
/// department, so she can tell him why it does not work now (spec §4.3 step 2).</param>
/// <param name="exam">2د: <c>dept.exam</c> (the ten questions).</param>
internal sealed partial class McpHost(Func<SaharSettings> settings, Action<MindMsg> send, Func<string?> groqKey,
    Func<string, int, bool, string?>? research = null, Func<bool, string?>? researchShort = null,
    Func<string, string, bool, Sahar.Core.Teams.TeamStart>? dept = null, Func<Sahar.Core.Teams.TeamStart>? exam = null, Func<string, string>? core = null) : IMindTools, IAsyncDisposable
{
    public static readonly TimeSpan CallLimit = TimeSpan.FromSeconds(30), ConnectLimit = TimeSpan.FromSeconds(20);

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, (McpLink Link, JobProcess? Proc)> _links = [];
    private readonly Dictionary<string, string> _states = [];
    private readonly MediaHost _media = new();
    private readonly SocketsHttpHandler _remote = new() { UseProxy = true, AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(10) };
    private readonly SocketsHttpHandler _local = new() { UseProxy = false, AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(5) };
    private ToolsBox? _box;
    private McpToolsFile? _file;
    private string? _imageTest, _voiceTest, _result, _resultServer;

    /// <summary>2هـ-1: the department's day counts (the Mind host builds it on first use); null = nothing counted (tests).</summary>
    public Func<Sahar.Core.Security.SecurityTally>? Security { get; init; }

    private ToolsBox Box => _box ??= new ToolsBox(MindParts.SecretBox(MindPaths.Personal));
    private ToolsLedger Ledger => new(Path.Combine(MindPaths.Personal, "tools-ledger.json"));

    /// <summary>The config as read; null while her box cannot be read this moment (busy or locked: final review — never
    /// taken for "no servers", so nothing below can save over his).</summary>
    private McpToolsFile? Loaded
    {
        get
        {
            if (_file is { } f) return f;
            try { _file = Box.Load(); }
            catch (Exception e) { MindLog.Write($"tools: config unreadable ({e.GetType().Name})"); }
            return _file;
        }
    }

    /// <summary>For showing and announcing: nothing while unreadable.</summary>
    private McpToolsFile File => Loaded ?? McpCatalog.Empty;

    private void Save(McpToolsFile f)
    {
        if (_file is null) return;   // never over a config she could not read
        _file = f;
        try { Box.Save(f); }
        catch (Exception e) { MindLog.Write($"tools: config not kept ({e.GetType().Name})"); }
    }

    /// <summary>The servers' secrets; null while the box cannot be read.</summary>
    private Dictionary<string, string>? Secrets()
    {
        try { return Box.Secrets(); }
        catch (Exception) { return null; }
    }

    private void SaveSecrets(Dictionary<string, string> s)
    {
        try { Box.SaveSecrets(s); }
        catch (Exception e) { MindLog.Write($"tools: secret not kept ({e.GetType().Name})"); }
    }

    /// <summary>«انسي كل شي» or a store change: everything is read again; open links close.</summary>
    public async Task ResetAsync() { _box = null; _file = null; await CloseAllAsync(); }

    /// <summary>What the decision may propose now. «محلي فقط»: only servers on this laptop (an .exe or a loopback link).</summary>
    public IReadOnlyList<ToolSpec> Announced
    {
        get
        {
            var s = settings();
            var f = Live(File);
            if (s.MindLocalOnly) f = f with { Servers = f.Servers.Where(Local).ToList(), Media = f.Media with { ImageChecked = false, VoiceChecked = false } };
            var list = McpCatalog.Announced(f, groqKey() is not null);
            if (_media.VoiceOutToday) list = list.Where(t => t.Name != MediaTools.Voice.Name).ToList();
            bool leave = NeedsLeave;   // 25/12: the engine asks him before either goes online
            if (ResearchOffered) list = [.. list, ResearchTool.Spec with { AsksOnline = leave }];
            if (dept is not null && DeptTools.For([Sahar.Core.Teams.StaffRegistry.Research]) is { } ask) list = [.. list, ask with { AsksOnline = leave }];
            if (core is not null && ResearchOffered) list = [.. list, CoreTool.Spec];
            return exam is not null ? [.. list, DeptTools.Exam] : list;
        }
    }

    /// <summary>0.19 review: the names a line may use for his tools (enabled tools and their servers) — such a line is
    /// routed to the local brain, which can call them.</summary>
    public IReadOnlyList<string> Words =>
        File.Servers.Where(s => !s.Paused && s.Tools.Any(t => t.Enabled)).SelectMany(s => s.Tools.Where(t => t.Enabled).Select(t => t.Name).Append(s.Slug).Append(s.Name)).ToList();

    private static bool Local(McpServer s) => s.Kind == "exe" || (Uri.TryCreate(s.Url, UriKind.Absolute, out var u) && u.IsLoopback);

    /// <summary>Always one pipe line (MindWire.MaxLine), however much his servers list (0.19 review).</summary>
    public void SendStatus()
    {
        _saidLeave = NeedsLeave;
        send(new MindMsg { T = "tools-status", Toolbox = McpCatalog.Fit(McpCatalog.Info(Live(File), groqKey() is not null, _states, _imageTest, _voiceTest, _result, _resultServer) with { Announced = Announced }, MindWire.MaxLine - 8192) });
    }

    private bool _saidLeave;

    /// <summary>25/12: the engine asks him by the tools it was last told. What can change with no word to it (her big brain put in or taken
    /// out, a key box busy that moment) is told before a turn may call one.</summary>
    public void Fresh() { if (NeedsLeave != _saidLeave) SendStatus(); }

    /// <summary>0.20: a media tool is offered while its last check (by itself or «جرّب») passed — not because it passed once
    /// long ago (his file keeps whether the voice's terms were ever accepted: then a quiet list check is enough).</summary>
    private McpToolsFile Live(McpToolsFile f) => f with { Media = f.Media with { ImageChecked = _imageTest == "ok", VoiceChecked = _voiceTest == "ok" } };

    /// <summary>0.20: her plain line for a picture or a clip she cannot offer now (MindHost says it instead of a turn).</summary>
    public string? Unavailable(string kind)
    {
        var name = kind == "image" ? MediaTools.Image.Name : MediaTools.Voice.Name;
        if (Announced.Any(t => t.Name == name)) return null;
        var s = settings();
        return MediaTools.Unavailable(kind, new MediaReadiness(kind == "image" ? _imageTest : _voiceTest, s.MindLocalOnly, groqKey() is not null, _media.VoiceOutToday));
    }

    // ---- 0.20: the media checks run by themselves ----

    /// <summary>False under the UI tests without the loopback fakes (Program sets it from <c>--test-mode</c>).</summary>
    public static bool AutoChecks { get; set; } = true;
    private readonly Dictionary<string, (int Failures, DateTimeOffset Due, string Env)> _checks = [];
    private readonly Dictionary<string, string> _checkedEnv = [];   // review I9: what the last check saw (a Recheck keeps it)
    private DateTimeOffset? _lastNet;
    private readonly SemaphoreSlim _wake = new(0, 1);
    private Task? _watch;

    /// <summary>At her start: each media tool is checked quietly now, again when «محلي فقط», his Groq key or the network
    /// changes, and after a failure with a growing pause (30 s … 15 min). Never a prompt or a picture.</summary>
    public void StartChecks(CancellationToken ct)
    {
        if (_watch is not null || !AutoChecks) return;
        // 0.21 review I9: a flapping network checks again at most once every 10 minutes.
        System.Net.NetworkInformation.NetworkChange.NetworkAvailabilityChanged += (_, _) =>
        {
            var now = DateTimeOffset.UtcNow;
            lock (_checks) { if (!MediaTools.NetRecheckDue(_lastNet, now)) return; _lastNet = now; }
            Recheck();
        };
        _watch = Task.Run(async () =>
        {
            while (!ct.IsCancellationRequested)
            {
                try
                {
                    foreach (var kind in (string[])["image", "voice"]) await AutoCheckAsync(kind, ct);
                    await _wake.WaitAsync(TimeSpan.FromSeconds(30), ct);
                }
                catch (OperationCanceledException) { break; }
                catch (Exception e) { MindLog.Write($"tools: auto-check failed ({e.GetType().Name})"); }
            }
        }, ct);
    }

    /// <summary>Something changed (a key, the network): every media tool is checked again soon.</summary>
    public void Recheck()
    {
        lock (_checks) _checks.Clear();
        try { _wake.Release(); } catch (SemaphoreFullException) { }
    }

    private string Env(string kind) =>
        (settings().MindLocalOnly ? "L" : "N") + (kind == "voice" ? (groqKey() is { } k ? "K" + k.GetHashCode(StringComparison.Ordinal).ToString(System.Globalization.CultureInfo.InvariantCulture) : "-") : "");

    private async Task AutoCheckAsync(string kind, CancellationToken ct)
    {
        var env = Env(kind);
        var now = DateTimeOffset.UtcNow;
        lock (_checks)
        {
            if (_checks.TryGetValue(kind, out var c) && c.Env == env && (c.Due == DateTimeOffset.MaxValue || c.Due > now)) return;
            // 0.21 review I9: after terms, quota or a bad key (the same key) only «جرّب» or a real request learns it again.
            bool envChanged = !_checkedEnv.TryGetValue(kind, out var seen) || seen != env;
            if (!MediaTools.AutoCheckAllowed(kind, kind == "image" ? _imageTest : _voiceTest, envChanged)) return;
            _checkedEnv[kind] = env;
        }
        await _gate.WaitAsync(ct);
        string code;
        try
        {
            code = await CheckAsync(kind, speak: false, ct);
            MindLog.Write($"tools: auto-check {kind} {code}");
        }
        finally { _gate.Release(); }
        Plan(kind, code, env);
        SendStatus();
    }

    /// <summary>One check (under the gate): sets the test code the page and the announcement read.</summary>
    private async Task<string> CheckAsync(string kind, bool speak, CancellationToken ct)
    {
        if (kind == "image")
        {
            _imageTest = settings().MindLocalOnly ? "local-only" : await _media.CheckImageAsync(ct);
            if (_imageTest == "ok" && !File.Media.ImageChecked) Save(File with { Media = File.Media with { ImageChecked = true } });
            return _imageTest;
        }
        // 0.21 review I9: an automatic check only lists the models (GET /models), never speech; only «جرّب» speaks one
        // short line (it is how terms show up), and only that marks his terms as accepted.
        _voiceTest = settings().MindLocalOnly ? "local-only" : await _media.CheckVoiceAsync(groqKey(), speak, ct);
        if (speak && _voiceTest == "ok" && !File.Media.VoiceChecked) Save(File with { Media = File.Media with { VoiceChecked = true } });
        if (_voiceTest == "terms" && File.Media.VoiceChecked) Save(File with { Media = File.Media with { VoiceChecked = false } });
        return _voiceTest;
    }

    private void Plan(string kind, string code, string env)
    {
        lock (_checks)
        {
            int failures = code == "ok" ? 0 : (_checks.TryGetValue(kind, out var c) && c.Env == env ? c.Failures + 1 : 1);
            var next = MediaTools.NextCheck(code, failures - 1);
            _checks[kind] = (failures, next is { } d ? DateTimeOffset.UtcNow + d : DateTimeOffset.MaxValue, env);
        }
    }

    private int Index(string serverId) => File.Servers.ToList().FindIndex(s => s.Id == serverId);

    // ---- the page's ops ----

    [GeneratedRegex("^[A-Za-z0-9-]{1,64}$")] private static partial Regex HeaderName();
    [GeneratedRegex("^[A-Za-z_][A-Za-z0-9_]{0,63}$")] private static partial Regex EnvName();

    /// <summary>engine → mind <c>tools</c>: Op, Model = server id, Tool = tool name, Data = add JSON (no secret), Text = the
    /// secret or the op's value. Never logged except the op and its code.</summary>
    public async Task HandleAsync(MindMsg m, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            _result = null;
            _resultServer = m.Model;
            var now = DateTimeOffset.Now;
            if (Loaded is null && m.Op != "status") { _result = "busy"; MindLog.Write($"tools: {m.Op} busy"); return; }
            var f = File;
            switch (m.Op)
            {
                case "status": break;
                case "add": await AddAsync(m, ct); break;
                case "remove" when f.Servers.FirstOrDefault(s => s.Id == m.Model) is { } gone:
                    await CloseAsync(gone.Id);
                    var secrets = Secrets();
                    if (secrets is null) { _result = "busy"; break; }
                    Save(f with { Servers = f.Servers.Where(s => s.Id != gone.Id).ToList() });
                    if (secrets.Remove(gone.Id)) SaveSecrets(secrets);
                    _states.Remove(gone.Id);
                    Ledger.Append(new LedgerEntry(now, "removed", gone.Slug, null, null));
                    _result = "removed";
                    break;
                case "enable" or "disable" when m.Model is { } sid && m.Tool is { } tool:
                    if (McpCatalog.Enable(f, sid, tool, m.Op == "enable", now) is { } on)
                    {
                        Save(on);
                        var t = on.Servers.First(s => s.Id == sid).Tools.First(x => x.Name == tool);
                        Ledger.Append(new LedgerEntry(now, m.Op == "enable" ? "approved" : "disabled", on.Servers.First(s => s.Id == sid).Slug, tool, t.Hash));
                        _result = m.Op == "enable" ? "enabled" : "disabled";
                    }
                    else _result = f.Servers.Sum(s => s.Tools.Count(t => t.Enabled)) >= McpCatalog.MaxEnabled ? "limit" : "unfit";
                    break;
                case "grant" when m.Model is { } sid && m.Tool is { } tool && Enum.TryParse<ToolGrant>(m.Text, true, out var g):
                    if (McpCatalog.SetGrant(f, sid, tool, g) is { } granted) { Save(granted); _result = "granted"; }
                    break;
                case "sensitive" when m.Model is { } sid && m.Tool is { } tool:
                    if (McpCatalog.SetSensitive(f, sid, tool, m.Text == "true") is { } marked) { Save(marked); _result = "marked"; }
                    break;
                case "approve" when f.Servers.FirstOrDefault(s => s.Id == m.Model) is { Kind: "exe", Exe: { } exe } paused:
                    // He approves the program as it is now (a changed .exe stays paused until then).
                    if (Sha(exe) is not { } sha) { _result = "missing"; break; }
                    Save(f with { Servers = f.Servers.Select(s => s.Id == paused.Id ? s with { ExeSha256 = sha, Paused = false } : s).ToList() });
                    Ledger.Append(new LedgerEntry(now, "exe-approved", paused.Slug, null, sha));
                    _states.Remove(paused.Id);
                    await RefreshAsync(paused.Id, ct);
                    break;
                case "refresh" when m.Model is { } sid:
                    await RefreshAsync(sid, ct);
                    break;
                case "media-grant" when m.Model is "image" or "voice":
                    var grant = m.Text == "always" ? ToolGrant.Always : ToolGrant.Ask;
                    Save(f with { Media = m.Model == "image" ? f.Media with { ImageGrant = grant } : f.Media with { VoiceGrant = grant } });
                    _result = "granted";
                    break;
                case "check-image" or "check-voice":
                    // «جرّب»: now, whatever the plan said (the voice speaks one short line: it is how terms show up).
                    var kind = m.Op == "check-image" ? "image" : "voice";
                    _result = await CheckAsync(kind, speak: true, ct);
                    Plan(kind, _result, Env(kind));
                    break;
                default: _result = "bad-op"; break;
            }
            MindLog.Write($"tools: {m.Op} {_result ?? "-"}");   // 0.20: each op's own outcome (the voice check logged the picture's)
        }
        finally
        {
            _gate.Release();
            SendStatus();
        }
    }

    private async Task AddAsync(MindMsg m, CancellationToken ct)
    {
        JsonElement a;
        try { using var d = JsonDocument.Parse(m.Data ?? "{}"); a = d.RootElement.Clone(); }
        catch (JsonException) { _result = "bad-request"; return; }
        string? S(string k) => a.ValueKind == JsonValueKind.Object && a.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()?.Trim() : null;
        var f = File;
        var name = S("name");
        var kind = S("kind");
        if (name is not { Length: > 0 and <= 40 } || kind is not ("url" or "exe")) { _result = "bad-name"; return; }
        string? url = null, exe = null, sha = null;
        if (kind == "url")
        {
            url = S("url");
            if (url is null || !McpUrl(url)) { _result = "bad-url"; return; }
        }
        else
        {
            exe = S("exe");
            if (exe is null || !Path.IsPathFullyQualified(exe) || !exe.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) || !System.IO.File.Exists(exe)) { _result = "bad-exe"; return; }
            if (McpSchema.IsInterpreter(exe)) { _result = "interpreter"; return; }   // D3: no Node/Python/shell as the program
            if ((sha = Sha(exe)) is null) { _result = "bad-exe"; return; }
        }
        var secretKind = S("secretKind") is "header" or "env" ? S("secretKind") : null;
        var secretName = S("secretName");
        var secret = m.Text?.Trim();
        if (secretKind is not null)
        {
            bool okName = secretName is not null && (secretKind == "header" ? HeaderName().IsMatch(secretName) : EnvName().IsMatch(secretName));
            if (!okName || secret is not { Length: > 0 and <= 4096 } || secret.Any(char.IsControl)) { _result = "bad-secret"; return; }
        }
        if (f.Servers.Count >= 20) { _result = "too-many"; return; }
        var known = secretKind is null ? null : Secrets();
        if (secretKind is not null && known is null) { _result = "busy"; return; }
        var id = "s" + Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(4));
        var slug = McpSchema.Slug(name, f.Servers.Select(s => s.Slug).ToList());
        var server = new McpServer(id, name, slug, kind, url, exe, kind == "exe" ? McpCatalog.SplitArgs(S("args")) : [], sha, secretKind,
            secretKind is null ? null : secretName, false, []);
        Save(f with { Servers = [.. f.Servers, server] });
        if (known is not null)
        {
            known[id] = secret!;
            SaveSecrets(known);
        }
        Ledger.Append(new LedgerEntry(DateTimeOffset.Now, "added", slug, null, sha));
        _resultServer = id;
        await RefreshAsync(id, ct);
        if (_result == "listed") _result = "added";
    }

    /// <summary>https anywhere, or http to this laptop only.</summary>
    public static bool McpUrl(string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttps || (u.Scheme == Uri.UriSchemeHttp && u.IsLoopback)) && u.UserInfo.Length == 0;

    private static string? Sha(string exe)
    {
        try { using var s = System.IO.File.OpenRead(exe); return Convert.ToHexStringLower(SHA256.HashData(s)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    /// <summary>Connects (if needed), lists and merges; a tool that changed is quarantined (ledgered once).</summary>
    private async Task RefreshAsync(string serverId, CancellationToken ct)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(ConnectLimit);
        try
        {
            var link = await LinkAsync(serverId, limit.Token);
            if (link is null) { _result = _states.GetValueOrDefault(serverId, "error"); return; }
            Merge(serverId, await link.ListAsync(limit.Token));
            _result = "listed";
        }
        catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)
        {
            _states[serverId] = Code(e);
            _result = _states[serverId];
            MindLog.Write($"tools: server {Index(serverId)} {_result} ({e.GetType().Name})");
            await CloseAsync(serverId);
        }
    }

    private void Merge(string serverId, IReadOnlyList<ListedTool> listed)
    {
        var f = File;
        if (f.Servers.FirstOrDefault(s => s.Id == serverId) is not { } s) return;
        // 2هـ-1 R8: a description is scanned (raw, no tool names) once, when its tool is new or its descriptor hash changed; never per turn.
        if (Security is { } security)
            try
            {
                foreach (var l in listed.Take(McpCatalog.ToolsKeep))
                    if (!string.IsNullOrEmpty(l.Description)
                        && (s.Tools.FirstOrDefault(o => o.Name == l.Name) is not { } before || before.Hash != McpSchema.Hash(l.Name, l.Description, l.InputSchema, l.Annotations)))
                        security().Seen(Sahar.Core.Security.Inbound.Scan(l.Description, []));
            }
            catch (Exception) { }   // a counter that fails never costs the listing
        var merged = McpCatalog.Merge(s, listed);
        foreach (var t in merged.Tools)
            if (McpCatalog.StateOf(t, s.Slug) == McpCatalog.Changed && s.Tools.FirstOrDefault(o => o.Name == t.Name) is { } before && before.Hash != t.Hash)
                Ledger.Append(new LedgerEntry(DateTimeOffset.Now, "changed", s.Slug, t.Name, t.Hash));
        Save(f with { Servers = f.Servers.Select(x => x.Id == serverId ? merged : x).ToList() });
    }

    private static string Code(Exception e)
    {
        for (var x = e; x is not null; x = x.InnerException)
        {
            if (x is HttpRequestException { StatusCode: HttpStatusCode.Unauthorized }) return "oauth";
            if (x.Message.Contains("401", StringComparison.Ordinal) && x.Message.Contains("nauthorized", StringComparison.Ordinal)) return "oauth";
            if (x is OperationCanceledException or TimeoutException) return "timeout";
            if (x is HttpRequestException) return "offline";
        }
        return "error";
    }

    /// <summary>The open link, or a new one (an .exe: SHA-256 checked first; changed → paused until he approves).</summary>
    private async Task<McpLink?> LinkAsync(string serverId, CancellationToken ct)
    {
        if (_links.TryGetValue(serverId, out var open))
        {
            if (open.Proc is not { HasExited: true }) return open.Link;
            await CloseAsync(serverId);
        }
        var f = File;
        if (f.Servers.FirstOrDefault(s => s.Id == serverId) is not { } s) return null;
        if (s.Paused) { _states[serverId] = "exe-changed"; return null; }
        var secret = s.SecretKind is null ? null : Secrets()?.GetValueOrDefault(serverId);
        var sw = Stopwatch.StartNew();
        McpLink link;
        JobProcess? proc = null;
        if (s.Kind == "exe")
        {
            if (s.Exe is null || Sha(s.Exe) is not { } sha) { _states[serverId] = "missing"; return null; }
            if (sha != s.ExeSha256)
            {
                Save(f with { Servers = f.Servers.Select(x => x.Id == serverId ? x with { Paused = true } : x).ToList() });
                Ledger.Append(new LedgerEntry(DateTimeOffset.Now, "paused", s.Slug, null, sha));
                _states[serverId] = "exe-changed";
                MindLog.Write($"tools: server {Index(serverId)} exe-changed (paused)");
                return null;
            }
            var env = new Dictionary<string, string>();
            if (s.SecretKind == "env" && s.SecretName is { } en && secret is not null) env[en] = secret;
            proc = JobProcess.Start(s.Exe, s.Args, env);
            try { link = await McpLink.StreamAsync(proc.Input, proc.Output, ct); }
            catch { proc.Dispose(); throw; }
        }
        else
        {
            var u = new Uri(s.Url!);
            var headers = new Dictionary<string, string>();
            if (s.SecretKind == "header" && s.SecretName is { } hn && secret is not null) headers[hn] = secret;
            link = await McpLink.HttpAsync(u, headers, u.IsLoopback ? _local : _remote, ct);
        }
        _links[serverId] = (link, proc);
        _states[serverId] = "ok";
        MindLog.Write($"tools: server {Index(serverId)} connected {sw.ElapsedMilliseconds}ms");
        return link;
    }

    /// <summary>0.19 review: closing never holds her — the program dies first (its job), and the link's own goodbye gets at
    /// most 5 s in the background, outside every lock.</summary>
    private Task CloseAsync(string serverId)
    {
        if (!_links.Remove(serverId, out var c)) return Task.CompletedTask;
        c.Proc?.Dispose();
        _ = Task.Run(() => Bye(c.Link));
        return Task.CompletedTask;
    }

    private static async Task Bye(McpLink link)
    {
        try { await link.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5)); }
        catch (Exception) { }   // a server that never answers its close is simply left
    }

    private async Task CloseAllAsync()
    {
        var all = _links.Values.ToList();
        _links.Clear();
        foreach (var c in all) c.Proc?.Dispose();
        await Task.WhenAll(all.Select(c => Bye(c.Link)));
    }

    public async ValueTask DisposeAsync() => await CloseAllAsync();

    // ---- a call in a turn (after the engine's yes) ----

    public async Task<MindToolResult> RunAsync(ToolCall call, Action<string> progress, CancellationToken ct)
    {
        if (call.Tool == ResearchTool.Name) return Research(call);
        if (call.Tool == DeptTools.Name) return Dept(call);
        if (call.Tool == CoreTool.Name) return Core(call);
        if (call.Tool == DeptTools.ExamName) return Exam();
        if (call.Tool == MediaTools.Image.Name)
            return Learn("image", await _media.ImageAsync(Str(call, "prompt_en") ?? "", save: true, progress, ct));
        if (call.Tool == MediaTools.Voice.Name)
            return Learn("voice", await _media.VoiceAsync(Str(call, "text") ?? "", groqKey(), save: true, ct));
        if (Announced.FirstOrDefault(t => t.Name == call.Tool) is not { ServerId: { } sid } spec)
            return new(false, "none", ToolTemplates.ToolChanged, Error: "changed");
        var tool = ToolTemplates.McpParts(call.Tool).Tool;
        var sw = Stopwatch.StartNew();
        await _gate.WaitAsync(ct);
        try
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(CallLimit);
            try
            {
                if (await LinkAsync(sid, limit.Token) is not { } link) return Log(sid, tool, "unavailable", sw, new(false, "none", ToolTemplates.ToolFailed, Error: "unavailable"));
                // The rug-pull guard: what he approved must still be what the server says, right now.
                Merge(sid, await link.ListAsync(limit.Token));
                if (!Announced.Any(t => t.Name == call.Tool && t.DescriptorHash == spec.DescriptorHash))
                {
                    SendStatus();
                    return Log(sid, tool, "changed", sw, new(false, "none", ToolTemplates.ToolChanged, Error: "changed"));
                }
                var o = await link.CallAsync(tool, call.Args, limit.Token);
                // 2هـ-1 R1': the raw result's hidden characters are counted here (Sanitize strips them); its full scan is at the turn's Block site.
                try { if (Security is { } security && Sahar.Core.Security.Inbound.Scan(o.Text, []).Codes.Contains(Sahar.Core.Security.Inbound.Hidden)) security().Hidden(); }
                catch (Exception) { }   // a counter that fails never costs the tool's result
                var text = ToolOutput.Sanitize(o.Text);
                if (o.IsError) return Log(sid, tool, "tool-error", sw, new(false, "text", ToolTemplates.ToolErrored(call.Tool), Text: text.Length > 0 ? text : null, Error: "tool-error"));
                if (text.Trim().Length == 0 && o.Images is [var (data, mime), ..])
                {
                    var name = SaveImage(data, mime == "image/png" ? "png" : "jpg");
                    return Log(sid, tool, "ok", sw, name is null ? new(false, "none", ToolTemplates.ToolFailed, Error: "failed") : new(true, "image", ToolTemplates.MindDone(spec), File: name));
                }
                return Log(sid, tool, "ok", sw, new(true, "text", ToolTemplates.MindDone(spec), Text: text.Length > 0 ? text : "—"));
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested)
            {
                await CloseAsync(sid);   // a server that does not answer in time is stopped (its job dies with it)
                return Log(sid, tool, "timeout", sw, new(false, "none", ToolTemplates.ToolTimeout, Error: "timeout"));
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                await CloseAsync(sid);
                _states[sid] = Code(e);
                return Log(sid, tool, _states[sid], sw, new(false, "none", ToolTemplates.ToolFailed, Error: "failed"));
            }
        }
        finally { _gate.Release(); }
    }

    /// <summary>25/12 (<see cref="Sahar.Core.Jobs.BrainChooser.NeedsLeave"/>): under «محلي فقط» a search of his can only go online, with his yes each time.</summary>
    public Func<bool>? OnlineLeave { get; init; }
    private bool NeedsLeave => settings().MindLocalOnly && OnlineLeave?.Invoke() == true;

    /// <summary>research.start is offered now (ruling 2); the router sends «ابحثيلي…» to her local brain only then (round 2, ruling 5).</summary>
    public bool ResearchOffered
    {
        get
        {
            var s = settings();
            return research is not null && ResearchTool.Offered(s.MindLocalOnly && !NeedsLeave && researchShort?.Invoke(false) == Sahar.Core.Jobs.JobRunner.LocalOnlyCode, s.HermesEnabled, HermesSetUp());
        }
    }

    /// <summary>Task 18 ruling 2: Hermes is set up once a profile key is in her box; a box that cannot be read says no.</summary>
    private static bool HermesSetUp()
    {
        try { return Sahar.Core.Jobs.Hermes.HermesProfiles.SetUp(MindParts.SecretBox(MindPaths.Personal)); }
        catch (Exception) { return false; }
    }

    /// <summary>0.27 Jarvis (spec §1.2, §5.1, §10): queues his question for Hermes and answers at once with her fixed line. The
    /// switch off (or unreadable: a safety control fails closed) sends nothing and says so. Logs the job id only.</summary>
    private MindToolResult Research(ToolCall call)
    {
        if (research is null || !HermesSetUp()) return new(false, "none", ToolTemplates.ToolChanged, Error: "changed");
        if (Sahar.Core.Jobs.KillSwitch.Off(SettingsStore.DefaultPath))
        {
            MindLog.Write("tool: research off");
            return new(false, "none", ToolTemplates.ResearchOff, Error: "hermes-off");
        }
        var question = Str(call, "question")?.Trim();
        if (string.IsNullOrEmpty(question)) return new(false, "none", ToolTemplates.BadOutput, Error: "invalid");
        int minutes = call.Args.ValueKind == JsonValueKind.Object && call.Args.TryGetProperty("minutes", out var m) && m.ValueKind == JsonValueKind.Number && m.TryGetInt32(out var n)
            ? Math.Clamp(n, ResearchTool.MinMinutes, ResearchTool.MaxMinutes) : Sahar.Core.Jobs.JobRunner.DefaultMinutes;
        var why = researchShort?.Invoke(call.OnlineOk);
        if (why is Sahar.Core.Jobs.BrainChooser.NoBrain or Sahar.Core.Jobs.JobRunner.LocalOnlyCode)
        {
            MindLog.Write($"tool: research {why}");
            return new(false, "none", why == Sahar.Core.Jobs.BrainChooser.NoBrain ? ToolTemplates.ResearchNoBrain : ToolTemplates.DeptLocalOnly, Error: why);   // nothing queued: the line says what is missing
        }
        if (research(question, minutes, call.OnlineOk) is not { } id)
        {
            MindLog.Write("tool: research not queued");
            return new(false, "none", ToolTemplates.ToolFailed, Error: "busy");
        }
        MindLog.Write($"tool: research queued {id}");
        return new(true, "none", why is not null ? ToolTemplates.ResearchQueued : settings().MindLocalOnly && !call.OnlineOk ? ToolTemplates.ResearchStartedLocal : ToolTemplates.ResearchStarted(minutes));
    }

    /// <summary>2د spec §4.3 steps 1–2: hands his request to the department and answers at once — how long it may take, or why it
    /// does not work now (nothing starts). Logs the code only.</summary>
    private MindToolResult Dept(ToolCall call)
    {
        var ask = Str(call, "ask")?.Trim();
        if (dept is null || Str(call, "dept") is not { Length: > 0 } d || string.IsNullOrEmpty(ask)) return new(false, "none", ToolTemplates.BadOutput, Error: "invalid");
        var s = dept(d, ask, call.OnlineOk);
        MindLog.Write($"tool: dept {s.Code}");
        return s.Code == "ok" ? new(true, "none", ToolTemplates.DeptStarted(ToolTemplates.Span(s.Minutes))) : DeptRefused(s.Code);
    }

    /// <summary>«القلب»: the seven take his request and plan it; she says so at once. Logs the code only.</summary>
    private MindToolResult Core(ToolCall call)
    {
        if (core is null || Str(call, "job")?.Trim() is not { Length: > 0 } job) return new(false, "none", ToolTemplates.BadOutput, Error: "invalid");
        var code = core(job);
        MindLog.Write($"tool: core {code}");
        return new(code == "ok", "none", Sahar.Core.Nucleus.CoreWords.Why(code) ?? ToolTemplates.DeptWhy(code) ?? (code == Sahar.Core.Jobs.BrainChooser.NoBrain ? ToolTemplates.ResearchNoBrain : Sahar.Core.Nucleus.CoreWords.NoQuota),
            Error: code == "ok" ? null : code);
    }

    /// <summary>2د spec §4.4: the ten questions start (he said yes to the tool), or one runs already, or the department is not working.</summary>
    private MindToolResult Exam()
    {
        if (exam is null) return new(false, "none", ToolTemplates.ToolChanged, Error: "changed");
        var s = exam();
        MindLog.Write($"tool: exam {s.Code}");
        return s.Code switch
        {
            "ok" => new(true, "none", ToolTemplates.ExamStarted),
            "running" => new(false, "none", ToolTemplates.ExamBusy, Error: s.Code),
            _ => DeptRefused(s.Code),
        };
    }

    private static MindToolResult DeptRefused(string code) => new(false, "none", ToolTemplates.DeptWhy(code) ?? ToolTemplates.ToolFailed, Error: code);

    /// <summary>0.20: a real run tells the same as a check: terms, a bad key or no network hide the tool and plan a check.</summary>
    private MindToolResult Learn(string kind, MindToolResult r)
    {
        string? code = r.Ok ? "ok" : r.Error switch { "terms" or "key-bad" => r.Error, "offline" or "timeout" => "network", { } e when e.StartsWith("http-", StringComparison.Ordinal) => e, _ => null };
        if (code is null || code == (kind == "image" ? _imageTest : _voiceTest)) return r;
        if (kind == "image") _imageTest = code; else _voiceTest = code;
        if (code == "terms" && File.Media.VoiceChecked) Save(File with { Media = File.Media with { VoiceChecked = false } });
        Plan(kind, code, Env(kind));
        SendStatus();
        return r;
    }

    private MindToolResult Log(string sid, string tool, string code, Stopwatch sw, MindToolResult r)
    {
        MindLog.Write($"tool: server {Index(sid)} {tool} {code} {sw.ElapsedMilliseconds}ms");
        return r;
    }

    private static string? Str(ToolCall c, string k) =>
        c.Args.ValueKind == JsonValueKind.Object && c.Args.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? SaveImage(byte[] data, string ext)
    {
        if (data.Length is 0 or > 20 << 20) return null;
        try
        {
            Directory.CreateDirectory(MediaHost.Folder);
            var name = Path.GetFileNameWithoutExtension(MediaTools.FileName("image", DateTimeOffset.Now)) + "-" + Random.Shared.Next(2, 99).ToString(System.Globalization.CultureInfo.InvariantCulture) + "." + ext;
            System.IO.File.WriteAllBytes(Path.Combine(MediaHost.Folder, name), data);
            return name;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
