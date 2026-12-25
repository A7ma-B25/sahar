using System.Diagnostics;
using System.Text.Json;
using Sahar.Core.Imaging;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Download;
using Sahar.Core.Mind.Eyes;
using Sahar.Core.Mind.Models;
using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Settings;

namespace Sahar.Mind.Eyes;

/// <summary>
/// 0.24 Mark I-b «عيوني» (spec §10.3): the engine names a window it checked (the rules: never banks, passwords, private
/// windows, the lock screen, his blocklist); this host takes its picture (<see cref="WindowShot"/>: that window only, made
/// small in memory) and asks her local brain — llama-server with Gemma 4 E4B's pinned projector — for a glance (kind,
/// stuck, a private note) or, on his request, a deeper look in a few words. Online only for a deep look he asked for in
/// that turn (the engine asked his once-a-day yes), with the OpenRouter vision model he set. The same picture is never
/// asked about twice in a row. Pictures are never written to disk, never logged, and cleared after use; the log holds
/// kinds, sizes and ms. The projector downloads on first use (his «عيوني» on is his yes), checked against its SHA-256.
/// </summary>
internal sealed class EyesHost(Func<SaharSettings> settings, Action<MindMsg> send, IMindRuntime runtime, ModelRegistry registry,
    OnlineHost online, Func<bool> busy, Func<MindMsg> hello, bool testMode)
{
    public static readonly TimeSpan KeepLoaded = TimeSpan.FromMinutes(5);

    private readonly SemaphoreSlim _one = new(1, 1);
    private readonly CancellationTokenSource _quit = new();
    private CancellationTokenSource? _download;
    private volatile bool _wantDeep;
    private readonly LastGlance _last = new();
    private int _glances, _same, _deep, _online, _lastMs;
    private string? _state;
    private long _done;

    public bool On { get; private set; }
    public DateTimeOffset LastGlance { get; private set; } = DateTimeOffset.MinValue;

    private static ProjectorPin Pin => ModelCatalog.Projector;
    public static string ProjectorPath => Path.Combine(MindPaths.Models, "eyes", Pin.File);

    /// <summary>The projector is here in full (test mode: the fake brain needs none).</summary>
    public bool ProjectorReady => testMode || Ready(ProjectorPath, Pin.Bytes);
    /// <summary>Her brain has eyes (Gemma 4 E4B; the fake brain in test mode): the one that runs now (1ب: a smaller one may stand in), else the active one.</summary>
    public bool Fits => runtime is ScriptRuntime || ModelCatalog.ProjectorFits(runtime is RuntimeHost { SteppedIn: true, StandingIn: false, Serving: { } now } ? now.ModelId : registry.Active?.Id);

    private static bool Ready(string path, long bytes)
    {
        try { return File.Exists(path) && new FileInfo(path).Length == bytes; } catch (IOException) { return false; }
    }

    /// <summary>For <see cref="RuntimeHost.Projector"/>: the projector while her eyes (or a deep look) want it.</summary>
    public string? ProjectorFor(ModelEntry model) =>
        (On || _wantDeep || runtime is RuntimeHost { StandingIn: true }) && !testMode && Ready(ProjectorPath, Pin.Bytes) && ModelCatalog.ProjectorFits(model.Id) ? ProjectorPath : null;

    /// <summary>With her eyes on and a glance within 5 minutes, her brain stays loaded (a reload per glance costs more).</summary>
    public bool KeepsLoaded(DateTimeOffset now) => On && now - LastGlance < KeepLoaded;

    public void Handle(MindMsg m)
    {
        switch (m.Op)
        {
            case "on":
                On = true;
                MindLog.Write("eyes: on");
                if (!ProjectorReady) _ = Task.Run(DownloadAsync);
                SendStatus();
                break;
            case "off":
                On = false;
                MindLog.Write("eyes: off");
                SendStatus();
                break;
            case "status": SendStatus(); break;
            case "look":
                var open = _open.Begin(m.Id, _quit.Token);   // before it runs: an Esc right after it, or while it waits its turn, finds it
                _ = Task.Run(() => LookAsync(m, open));
                break;
            case "cancel": _open.Cancel(m.Id); break;
            case "script" when testMode && runtime is ScriptRuntime fake && m.Data is { Length: > 0 and < 512 } glance: fake.Glance = glance; break;
        }
    }

    private async Task DownloadAsync()
    {
        if (_download is not null || ProjectorReady) return;
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(_quit.Token);
        _download = cts;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(ProjectorPath)!);
            var dl = new Downloader(new SocketsHttpHandler { AllowAutoRedirect = false }, () => DateTimeOffset.Now, FreeBytes);
            _state = "downloading";
            SendStatus();
            long last = 0;
            var plan = new DownloadPlan(Pin.Id, ModelCatalog.ProjectorUrl(), ProjectorPath, Pin.Bytes, Pin.Sha256, DateTimeOffset.Now);
            var r = await dl.RunResumingAsync(plan, new Progress(p =>
            {
                _done = p.Done;
                if (p.Done - last >= 20_000_000) { last = p.Done; SendStatus(); }   // the page follows it, not every packet
            }), cts.Token);
            MindLog.Write($"eyes: projector download {r.State}");
            _state = r.State;
        }
        catch (OperationCanceledException) { _state = "paused"; }
        catch (Exception e) when (e is IOException or HttpRequestException or UnauthorizedAccessException)
        {
            MindLog.Write($"eyes: projector download failed ({e.GetType().Name})");
            _state = "failed";
        }
        finally { _download = null; SendStatus(); }
    }

    private sealed class Progress(Action<DownloadProgress> on) : IProgress<DownloadProgress>
    {
        public void Report(DownloadProgress value) => on(value);
    }

    private static long FreeBytes(string dir)
    {
        try { return new DriveInfo(Path.GetPathRoot(dir)!).AvailableFreeSpace; } catch (Exception) { return long.MaxValue; }
    }

    private void Seen(string? id, bool deep, string brain, string? error, Glance? g = null, string? words = null) =>
        send(new MindMsg
        {
            T = "seen", Id = id, Ok = error is null, Error = error, Kind = deep ? "deep" : g?.Kind, Stuck = g?.Stuck,
            Text = deep ? words : g?.Note, Brain = brain,
        });

    /// <summary>One look. 25/12: the picture is taken at once, as the engine checked the window, and only then does a look he asked for wait
    /// its turn; <paramref name="cts"/> (Esc, «خبّيني») ends the wait too. The picture goes however it ends.</summary>
    private async Task LookAsync(MindMsg m, CancellationTokenSource cts)
    {
        bool deep = m.Kind == "deep", wantOnline = deep && m.Brain == "online";
        string brain = wantOnline ? "online" : "local", what = deep ? "deep" : "glance";
        var sw = Stopwatch.StartNew();
        byte[]? png = null;
        ThumbImage? shot = null;
        bool mine = false;   // her eyes are on this one
        try
        {
            if (!deep && (busy() || !(mine = _one.Wait(0)))) { Seen(m.Id, deep, brain, "busy"); return; }
            if (!wantOnline && !Fits && !(deep && Sitter is not null)) { MindLog.Write($"eyes: {what} skipped (model)"); Seen(m.Id, deep, brain, "model"); return; }
            if (!wantOnline && !ProjectorReady) { MindLog.Write($"eyes: {what} skipped (no-eyes)"); Seen(m.Id, deep, brain, deep && Blind is { } blind ? blind : "no-eyes"); return; }
            cts.Token.ThrowIfCancellationRequested();   // Esc came first: no picture at all
            shot = WindowShot.Take((nint)(m.Hwnd ?? 0), deep ? Thumb.DeepSide : Thumb.GlanceSide, front: !deep, out var miss);
            if (shot is not { } pic) { MindLog.Write($"eyes: {what} skipped ({miss.ToString().ToLowerInvariant()})"); Seen(m.Id, deep, brain, miss.ToString().ToLowerInvariant()); return; }
            var hash = deep ? 0 : Thumb.Hash(pic.Bgra, pic.Width, pic.Height);
            if (!deep)
            {
                if (_last.Same(hash, m.Hwnd ?? 0) is { } before)
                {
                    _same++;
                    LastGlance = DateTimeOffset.UtcNow;
                    MindLog.Write("eyes: glance same picture (no model)");
                    Seen(m.Id, false, "local", null, before);
                    return;
                }
            }
            png = Png.FromBgra(pic.Width, pic.Height, pic.Bgra, premultiplied: false);
            var h = hello();
            bool english = h.Lang == "en", her = h.Address?.Gender == Gender.Female;
            var facts = wantOnline ? null : ScreenFacts.Parse(m.Data);   // 24/12: the name and the words: her local brain only
            var request = deep ? EyePrompt.Deep(png, english, her, facts) : EyePrompt.Glance(png);
            if (deep && !(mine = await _one.WaitAsync(TimeSpan.FromSeconds(30), cts.Token))) { Seen(m.Id, deep, brain, "busy"); return; }
            LlmReply reply;
            if (wantOnline)
            {
                var s = settings();
                if (s.MindLocalOnly || online.OpenRouterKey is not { } key || s.EyesOnlineModel is not { Length: > 0 } model)
                { MindLog.Write("eyes: deep online skipped (not set)"); Seen(m.Id, true, brain, "online-missing"); return; }
                cts.CancelAfter(TimeSpan.FromSeconds(60));
                using var client = new OpenAiClient(new SocketsHttpHandler { UseProxy = ProviderProfiles.TestBase is null, AllowAutoRedirect = false, ConnectTimeout = TimeSpan.FromSeconds(10) },
                    ProviderProfiles.OpenRouter(model), key);
                reply = await client.CompleteAsync(request, null, cts.Token);
            }
            else if (deep && NoEyesOfItsOwn)
            {
                cts.CancelAfter(SitInLimit);
                if (await OpenAsync(Asker, () => send(new MindMsg { T = "seen", Id = m.Id, Phase = "opening" }), cts.Token) is { } why)
                { MindLog.Write($"eyes: deep local not now ({why})"); Seen(m.Id, true, brain, why); return; }
                reply = await runtime.Llm.CompleteAsync(request, null, cts.Token);
            }
            else
            {
                if (runtime is RuntimeHost { Loaded: true, Vision: false } && busy()) { Seen(m.Id, deep, brain, "busy"); return; }
                cts.CancelAfter(ServerArgs.LoadDeadline(registry.Active?.Bytes ?? 0) + TimeSpan.FromSeconds(deep ? 120 : 90));
                if (!await SeesAsync(cts.Token)) { Seen(m.Id, deep, brain, "blind"); return; }
                reply = await runtime.Llm.CompleteAsync(request, null, cts.Token);
            }
            _lastMs = (int)sw.ElapsedMilliseconds;
            if (deep)
            {
                var words = EyePrompt.CleanDeep(reply.Text);
                if (words.Length == 0) { MindLog.Write($"eyes: deep {brain} empty"); Seen(m.Id, true, brain, "bad-output"); return; }
                _deep++;
                if (wantOnline) _online++;
                MindLog.Write(FormattableString.Invariant($"eyes: deep {brain} ok {_lastMs}ms {pic.Width}x{pic.Height} {words.Length} chars, named={(facts?.App.Length > 0 ? 1 : 0)} read={facts?.Text.Length ?? 0}"));
                Seen(m.Id, true, brain, null, words: words);
                return;
            }
            if (EyePrompt.ParseGlance(reply.Text) is not { } g) { MindLog.Write("eyes: glance bad-output"); Seen(m.Id, false, brain, "bad-output"); return; }
            _glances++;
            _last.Saw(hash, m.Hwnd ?? 0, g);
            LastGlance = DateTimeOffset.UtcNow;
            MindLog.Write(FormattableString.Invariant($"eyes: glance ok kind={g.Kind}{(g.Stuck ? " stuck" : "")} {_lastMs}ms {pic.Width}x{pic.Height}"));
            Seen(m.Id, false, brain, null, g);
        }
        catch (MindRuntimeException e) { MindLog.Write($"eyes: {what} {brain} failed ({e.Code})"); Seen(m.Id, deep, brain, e.Code); }
        catch (OperationCanceledException) { MindLog.Write($"eyes: {what} {brain} timeout"); Seen(m.Id, deep, brain, "timeout"); }
        catch (Exception e) when (e is IOException or HttpRequestException or InvalidOperationException or ArgumentException)
        { MindLog.Write($"eyes: {what} {brain} failed ({e.GetType().Name})"); Seen(m.Id, deep, brain, "failed"); }
        finally
        {
            _open.End(cts);
            if (png is not null) Array.Clear(png);   // the picture goes with the look
            if (shot is { } s0) Array.Clear(s0.Bgra);
            if (mine) { _wantDeep = false; _one.Release(); }
            SendStatus();
        }
    }

    /// <summary>24/12: her running brain was loaded with the vision file: else it starts again with it. The load is checked too: one
    /// already under way (a chat's) may be without it, and a picture sent there only failed. False = blind after two loads.</summary>
    private async Task<bool> SeesAsync(CancellationToken ct)
    {
        _wantDeep = true;
        for (int load = 0; load < 2; load++)
        {
            if (runtime is RuntimeHost { Loaded: true, Vision: false } rh)
            {
                MindLog.Write("eyes: her brain restarts with her eyes");
                await rh.UnloadAsync();
            }
            if (!runtime.Loaded) send(new MindMsg { T = "ready", Ready = await runtime.WarmAsync(ct) });
            if (runtime is not RuntimeHost { Vision: false }) return true;
        }
        MindLog.Write("eyes: her brain is up without her eyes");
        return false;
    }

    // ---- his brain has no eyes (Qwen): the one that sees sits in for a look he asked for (EyeSwap: when, and the way back) ----

    /// <summary>The look he asked for by «شو عالشاشة؟», as <see cref="EyeSwap"/> knows it (a turn that looks goes by its own id).</summary>
    public const string Asker = "look";
    /// <summary>Less than the engine's own 4 minutes: she always gets the real reason.</summary>
    private static readonly TimeSpan SitInLimit = TimeSpan.FromSeconds(220);
    private readonly OpenLooks _open = new();

    /// <summary>He hid her: every look ends, a glance too (it would load her brain again right after it went).</summary>
    public void StopAll() => _open.CancelAll();

    public EyeSwap? Swap { get; set; }
    /// <summary>A look or a page is being read (or waits for its brain).</summary>
    public bool Looking => _one.CurrentCount == 0;
    private bool NoEyesOfItsOwn => runtime is RuntimeHost && !ModelCatalog.ProjectorFits(registry.Active?.Id);
    /// <summary>The model with eyes he has on this PC.</summary>
    private ModelEntry? Sitter => runtime is not RuntimeHost ? null
        : registry.List().Where(m => m.Installed && ModelCatalog.ProjectorFits(m.Id) && File.Exists(m.LocalPath)).OrderByDescending(m => m.Active).ThenBy(m => m.Bytes).FirstOrDefault();
    /// <summary>His brain has no eyes, and a look he asks for works all the same.</summary>
    public bool SitsIn => !Fits && ProjectorReady && Sitter is not null;
    /// <summary>Why a look he asks for cannot work, or null. «Turn them on» only while they are off.</summary>
    public string? Blind => !Fits && Sitter is null ? "model" : ProjectorReady ? null : On ? "eyes-coming" : "no-eyes";

    /// <summary>A brain that sees is loaded (null), or why not. <paramref name="opening"/>: it takes a while now.</summary>
    public async Task<string?> OpenAsync(string asker, Action opening, CancellationToken ct)
    {
        if (runtime is not RuntimeHost rh || Swap is not { } swap || (rh is { Loaded: true, Vision: true } && !swap.Active)) return null;
        if (Sitter is not { } model) return "model";
        if (await swap.OpenAsync(model.Id, asker, ct) is { } why) return why;
        if (!rh.Loaded)
        {
            MindLog.Write("eyes: her eyes sit in for his brain");
            opening();
            try { send(new MindMsg { T = "ready", Ready = await rh.WarmAsync(ct) }); }
            catch (MindRuntimeException e) { MindLog.Write($"eyes: not opened ({e.Code})"); return e.Code; }
        }
        return rh.Vision ? null : "load-failed";
    }

    /// <summary>0.28: a picture or a scanned page he gave her to study, read by her local brain (inside the study's own turn);
    /// null when her eyes are not here. The caller owns and clears the picture.</summary>
    public async Task<string?> ReadAsync(byte[] png, CancellationToken ct)
    {
        if (!Fits || !ProjectorReady) { MindLog.Write("eyes: page skipped (no-eyes)"); return null; }
        await _one.WaitAsync(ct);
        try
        {
            if (!await SeesAsync(ct)) return null;
            var sw = Stopwatch.StartNew();
            var text = (await runtime.Llm.CompleteAsync(EyePrompt.Page(png), null, ct)).Text.Trim();
            MindLog.Write(FormattableString.Invariant($"eyes: page ok {sw.ElapsedMilliseconds}ms {text.Length} chars"));
            return text;
        }
        finally
        {
            _wantDeep = false;
            _one.Release();
        }
    }

    public void SendStatus()
    {
        var s = settings();
        var st = new EyesStatus(On, ProjectorReady && Fits, Fits, Pin.Bytes, ProjectorReady ? Pin.Bytes : _done, ProjectorReady ? "done" : _state,
            _glances, _same, _deep, _online, _lastMs, _last.Kind, !s.MindLocalOnly && online.OpenRouterKey is not null && s.EyesOnlineModel is { Length: > 0 }) { SitsIn = SitsIn };
        if (testMode && runtime is ScriptRuntime f) st = st with { Test = new EyesTest(f.Pictures, f.PictureWidth, f.PictureHeight, f.PictureBytes) };
        send(new MindMsg { T = "eyes-status", Data = JsonSerializer.Serialize(st, EyesJson.Default.EyesStatus) });
    }

    public void Dispose()
    {
        _quit.Cancel();
        _download?.Cancel();
    }
}
