using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Models;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Settings;

namespace Sahar.Mind;

/// <summary>
/// llama-server as a child (spec §3.1): started for the active model with the tier's arguments, a random port and key,
/// below-normal priority, inside the kill-on-close job; healthy within 120 s or it is a load failure (a failed GPU load
/// tries once more on the CPU). Unload = kill: RAM and VRAM go back at once. Its output is read only for the GPU
/// buffer sizes and an out-of-memory sign; nothing of it is logged.
/// </summary>
internal sealed partial class RuntimeHost(ModelRegistry registry, Func<SaharSettings> settings) : IMindRuntime
{
    private Process? _server;
    private OpenAiClient? _client;
    // 0.27 the running llama-server's address, key and the model it really loaded, for the loopback relay (Task 16/17):
    // one immutable record, written once ready and cleared first on unload, so a reader never mixes two servers.
    private Seat? _seat;
    private sealed record Seat(Uri Endpoint, string Key, string ModelId);
    private RuntimeReady? _ready;
    private (IReadOnlyList<string> Args, long Bytes) _started = ([], 0);   // 26/12: what her read instructions belong to
    private int _vramMB;
    private int _bufferMB;   // llama.cpp's "buffer size" lines (hidden at b12207's default verbosity)
    private bool _gpu;
    private volatile bool _oom;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Lock _loadingGate = new();
    private Task<RuntimeReady>? _loading;
    private CancellationTokenSource _cut = new();   // the load that runs now, cut only by SitAsync
    private string? _sits;

    public bool Loaded => _server is { HasExited: false } && _ready is not null;
    public ILlm Llm => _client ?? throw new MindRuntimeException("model-missing");
    public RuntimeReady? Ready => Loaded ? _ready : null;
    /// <summary>0.27 review: the running server as one snapshot — its address, key and the id of the model it actually loaded
    /// (not the registry's choice, which may already have moved on); null while none runs. Never logged.</summary>
    public (Uri Endpoint, string Key, string ModelId)? Serving
    {
        get
        {
            var seat = Volatile.Read(ref _seat);
            return seat is not null && Loaded ? (seat.Endpoint, seat.Key, seat.ModelId) : null;
        }
    }
    public int ServerPid => _server is { HasExited: false } s ? s.Id : 0;
    /// <summary>0.19 review: the big brain fell back to the small one (her runner is made again: the small budget).</summary>
    public Action? FellBack { get; set; }
    /// <summary>0.24 her eyes: the projector to start with (its path while her eyes want it and it fits the active
    /// model), else null.</summary>
    public Func<ModelEntry, string?> Projector { get; set; } = _ => null;
    /// <summary>0.24: the running server was started with the projector (it can see pictures).</summary>
    public bool Vision { get; private set; }
    /// <summary>0.27 §7.1: set for the research-only runtime — it runs exactly this model (the big one), never his active
    /// model, and never changes the registry (no fall-back to the small brain).</summary>
    public Func<ModelEntry?>? Model { get; init; }
    /// <summary>1ب: a smaller model stands in for his choice (the RAM was full at this load).</summary>
    public bool SteppedIn { get; private set; }
    /// <summary>1ب: the measure loads exactly his choice.</summary>
    public bool Exact { get; set; }
    /// <summary>His brain has no eyes: another model sits in its place for one look (<see cref="Sahar.Core.Mind.Eyes.EyeSwap"/>).</summary>
    public bool StandingIn => Volatile.Read(ref _sits) is not null;
    private int _tellSmall;
    /// <summary>True once per such load: she tells him.</summary>
    public bool TellSmall() => SteppedIn && Interlocked.Exchange(ref _tellSmall, 0) == 1;

    [GeneratedRegex(@"(Vulkan\d+|CUDA\d+)[^=\n]*buffer size\s*=\s*([\d.]+)\s*MiB")]
    private static partial Regex GpuBuffer();

    /// <summary>0.41.4: one load for every waiter. A waiter's cancel stops its own wait, never the load: his chat that
    /// cancelled her own turn used to throw a half-done load away and start it again (10 s lost on the laptop trial).</summary>
    public Task<RuntimeReady> WarmAsync(CancellationToken ct)
    {
        if (Loaded) return Task.FromResult(_ready!);
        Task<RuntimeReady> load;
        lock (_loadingGate) load = _loading ??= Task.Run(LoadAsync);   // Task.Run: the load's end never clears the field before it is set
        return load.WaitAsync(ct);
    }

    private async Task<RuntimeReady> LoadAsync()
    {
        CancellationToken cut;
        lock (_loadingGate) cut = _cut.Token;
        try { return await LoadCoreAsync(cut); }
        finally { lock (_loadingGate) _loading = null; }
    }

    /// <summary>This model loads next, with her eyes (null: his choice again). What runs or loads now ends first — a load that only gets
    /// her ready is not waited for — so two are never in his memory. The host asks only when nobody needs what goes.</summary>
    public async Task SitAsync(string? modelId)
    {
        CancellationTokenSource old;
        Task? loading;
        lock (_loadingGate) (_sits, old, _cut, loading) = (modelId, _cut, new CancellationTokenSource(), _loading);
        old.Cancel();
        if (loading is not null) await loading.ContinueWith(static _ => { }, TaskScheduler.Default);
        await _gate.WaitAsync();
        try { if (!Loaded || _seat?.ModelId != (modelId ?? registry.Active?.Id) || (modelId is not null && !Vision)) Kill(); }
        finally { _gate.Release(); }
    }

    private async Task<RuntimeReady> LoadCoreAsync(CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (Loaded) return _ready!;
            var sits = Volatile.Read(ref _sits);
            var model = (Model is { } pick ? pick() : sits is not null ? registry.Find(sits) : registry.Active) ?? throw new MindRuntimeException("model-missing");
            if (model.LocalPath is not { } path || !File.Exists(path)) throw new MindRuntimeException("model-missing");
            var s = settings();
            var probe = Probe.Read();
            long bytes = new FileInfo(path).Length;
            // 0.18: a model bigger than his RAM is never started; the big brain hands over to the small one.
            if (Tiers.TooBig(probe, bytes)) { MindLog.Write("runtime: model too big for this RAM"); FallBack(model); throw new MindRuntimeException("too-big"); }
            // 1ب: his RAM may be full now: a smaller model he has answers for this load; his choice stays, and the next load looks again.
            SteppedIn = false;
            if (sits is not null) SteppedIn = sits != registry.Active?.Id;   // the one with eyes and no other (his own, when it was only loaded without them)
            else if (Model is null && !Exact)
            {
                var now = Tiers.ForNow(model, registry.List(), m => m.LocalPath is { } p && File.Exists(p)
                    && Tiers.FitsNow(Tiers.ForModel(Tiers.Plan(probe, s.MindUseGpu, s.MindBackend), probe, m.Bytes), probe, m.Bytes));
                if (now.Id != model.Id)
                {
                    MindLog.Write($"runtime: only {probe.FreeRamMB}MB free, the smaller model for now");
                    (model, path, bytes, SteppedIn) = (now, now.LocalPath!, new FileInfo(now.LocalPath!).Length, true);
                    Volatile.Write(ref _tellSmall, 1);
                }
            }
            var plan = Tiers.ForModel(Tiers.Plan(probe, s.MindUseGpu, s.MindBackend), probe, bytes);   // 0.18: bigger than the GPU → llama.cpp fits it
            if (plan.Tier == Tier.None) plan = plan with { Context = 4096 };
            try
            {
                try { return await StartAsync(model, path, plan, Tiers.Best(probe), bytes, ct); }
                catch (MindRuntimeException e) when (plan.Backend != Backend.Cpu && e.Code is "load-failed" or "oom")
                {
                    MindLog.Write($"runtime: {plan.Backend} load failed ({e.Code}), trying the CPU");
                    return await StartAsync(model, path, plan with { Backend = Backend.Cpu, Offload = Offload.None }, null, bytes, ct);
                }
            }
            catch (MindRuntimeException e) when (model.Id == ModelCatalog.BigId && e.Code is "load-failed" or "oom" or "timeout")
            {
                MindLog.Write($"runtime: big brain failed ({e.Code})");
                if (FallBack(model)) throw new MindRuntimeException("big-failed");
                throw;
            }
        }
        finally { _gate.Release(); }
    }

    /// <summary>0.18: the big brain did not run — the default (or any other installed model) becomes active again.</summary>
    private bool FallBack(ModelEntry failed)
    {
        if (failed.Id != ModelCatalog.BigId || Model is not null) return false;   // the research runtime never switches his brain
        var back = registry.List().Where(m => m.Installed && m.Id != failed.Id).OrderBy(m => m.Id == ModelCatalog.DefaultId ? 0 : 1).FirstOrDefault();
        if (back is null || !registry.Use(back.Id)) return false;
        MindLog.Write("runtime: back to the small brain");
        FellBack?.Invoke();
        return true;
    }

    private readonly Dictionary<string, IReadOnlyList<LlamaDevice>> _devices = [];

    private async Task<RuntimeReady> StartAsync(ModelEntry model, string path, TierPlan plan, Gpu? gpu, long bytes, CancellationToken ct)
    {
        var appDir = AppContext.BaseDirectory;
        var dir = ServerArgs.RuntimeDir(appDir, MindPaths.Runtime, plan.Backend);
        if (!File.Exists(Path.Combine(dir, "llama-server.exe")))
        {
            dir = ServerArgs.RuntimeDir(appDir, MindPaths.Runtime, Backend.Vulkan);
            if (!File.Exists(Path.Combine(dir, "llama-server.exe"))) { dir = ServerArgs.RuntimeDir(appDir, MindPaths.Runtime, Backend.Cpu); plan = plan with { Backend = Backend.Cpu, Offload = Offload.None }; }
            else if (plan.Backend == Backend.Cuda) plan = plan with { Backend = Backend.Vulkan };
        }
        var exe = Path.Combine(dir, "llama-server.exe");
        if (!File.Exists(exe)) throw new MindRuntimeException("load-failed");
        // 0.14.1 fix 7: one named GPU — llama.cpp's Vulkan default also takes an Optimus laptop's Intel iGPU.
        IReadOnlyList<LlamaDevice> before = [];
        LlamaDevice? device = null;
        if (plan.Backend != Backend.Cpu && plan.Offload != Offload.None)
        {
            // 0.17.2: listed once per Mind process (each listing started Vulkan on both his GPUs).
            if (!_devices.TryGetValue(exe, out var listed) || listed.Count == 0) _devices[exe] = listed = await ListDevicesAsync(exe, dir, plan.Backend, ct);
            before = listed;
            device = Devices.Pick(before, gpu);
            MindLog.Write($"runtime: devices {(before.Count == 0 ? "none" : string.Join(", ", before.Select(d => $"{d.Id} {d.Name} {d.TotalMB}MB")))}; using {device?.Id ?? "llama.cpp's choice"}");
        }
        int port = FreePort();
        var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = dir,
            RedirectStandardError = true, RedirectStandardOutput = true,
        };
        var projector = Projector(model);
        var args = ServerArgs.For(plan, path, port, key, ServerArgs.Threads(Environment.ProcessorCount, 0), device?.Id, projector, PrimedFolder());
        _started = (args, bytes);
        foreach (var a in args) psi.ArgumentList.Add(a);
        // 0.17.2: the CPU side as launched (numbers only), for «ابعت سجلّي».
        string Flag(string f) => args.ToList().IndexOf(f) is var i && i >= 0 && i + 1 < args.Count ? args[i + 1] : "-";
        MindLog.Write($"runtime: server -t {Flag("-t")} -tb {Flag("-tb")} --poll {Flag("--poll")} --prio {Flag("--prio")} (cpus {Environment.ProcessorCount})");
        if (plan.Backend == Backend.Cuda) psi.Environment["PATH"] = CudaPath();
        _vramMB = 0;
        _bufferMB = 0;
        _gpu = plan.Backend != Backend.Cpu && plan.Offload != Offload.None;
        _oom = false;
        var sw = Stopwatch.StartNew();
        var p = Process.Start(psi) ?? throw new MindRuntimeException("load-failed");
        Native.KillWithMe(p.Handle);
        try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception) { }
        p.EnableRaisingEvents = true;
        p.Exited += (_, _) => { try { if (ReferenceEquals(_server, p)) MindLog.Write($"runtime: server exited by itself (code {p.ExitCode})"); } catch (Exception) { } };
        p.ErrorDataReceived += (_, e) => Read(e.Data);
        p.OutputDataReceived += (_, e) => Read(e.Data);
        p.BeginErrorReadLine();
        p.BeginOutputReadLine();
        _server = p;
        var client = new OpenAiClient(new SocketsHttpHandler { UseProxy = false }, port, key);
        var deadline = ServerArgs.LoadDeadline(bytes);   // 0.18: 120 s, more for a big file (20.5 GB: 265 s)
        try
        {
            while (true)
            {
                ct.ThrowIfCancellationRequested();
                if (p.HasExited) { _server = null; throw new MindRuntimeException(_oom ? "oom" : "load-failed"); }
                if (await client.HealthyAsync(ct)) break;
                if (sw.Elapsed > deadline) { Kill(); throw new MindRuntimeException("timeout"); }
                await Task.Delay(250, ct);
            }
        }
        catch (OperationCanceledException) { Kill(); throw; }   // audit 2026-12-12: a cancelled load never leaves llama-server running alone
        _client = client;
        Volatile.Write(ref _seat, new Seat(new Uri($"http://127.0.0.1:{port}/"), key, model.Id));
        Vision = projector is not null;
        int ram = 0;
        try { p.Refresh(); ram = (int)(p.WorkingSet64 / (1024 * 1024)); } catch (Exception) { }
        long loadMs = sw.ElapsedMilliseconds;
        // 0.15.0 T9: what llama-server holds in video memory, from Windows' own counter (0.14.x logged vram=0MB on his
        // RTX 4050: b12207's default verbosity hides the "buffer size" lines, and the device's free memory before and
        // after often does not move); those two stay as fallbacks, in that order.
        int pid = p.Id;
        // Review I3: Windows' counter is asked off this thread and waited for 2 s at most (stuck or failing → 0, fallback).
        int pdh = _gpu ? await Sahar.Core.Mind.Runtime.Probe.WithinAsync(() => GpuPdh.ProcessMB(pid), TimeSpan.FromSeconds(2)) : 0, buffers = Volatile.Read(ref _bufferMB), delta = 0;
        if (pdh == 0 && buffers == 0 && device is not null) delta = Devices.UsedMB(before, await ListDevicesAsync(exe, dir, plan.Backend, ct), device.Id);
        var (vram, source) = GpuMemory.Best(pdh, buffers, delta);
        _vramMB = vram;
        _ready = new RuntimeReady(model.Name, model.Quant, plan.Tier, plan.Backend, (int)loadMs, _vramMB, ram);
        MindLog.Write(FormattableString.Invariant($"runtime: ready model={model.Name} {model.Quant} offload={plan.Offload} backend={plan.Backend} device={device?.Name ?? (plan.Backend == Backend.Cpu ? "cpu" : "default")} tier={plan.Tier} load={loadMs}ms vram={_vramMB}MB ({source}) ram={ram}MB{(Vision ? " eyes" : "")}"));
        return _ready;
    }

    /// <summary>26/12: made here, as llama-server ends when its slot folder is not there; null: it keeps nothing this time.</summary>
    private static string? PrimedFolder()
    {
        try { return Directory.CreateDirectory(MindPaths.Primed).FullName; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    private string Primed(string system) => PrimedFile.Name(_started.Args, RuntimePins.Load().Build + "/" + _ready?.Backend, _started.Bytes, system);

    /// <summary>26/12: what an earlier server read of these instructions is given to this one. False: they are to be read.</summary>
    public async Task<bool> RestoreAsync(string system, CancellationToken ct)
    {
        var file = Primed(system);
        return _client is { } c && File.Exists(Path.Combine(MindPaths.Primed, file)) && await c.SlotAsync("restore", file, ct);
    }

    /// <summary>26/12: right after the instructions were read, before a word of his: kept for the next server.</summary>
    public async Task<bool> KeepAsync(string system, CancellationToken ct)
    {
        string file = Primed(system), half = file + PrimedFile.Half;
        if (_client is not { } c || !await c.SlotAsync("save", half, ct)) return false;
        try { File.Move(Path.Combine(MindPaths.Primed, half), Path.Combine(MindPaths.Primed, file), overwrite: true); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
        PrimedFile.Tidy(MindPaths.Primed);
        return true;
    }

    private static string CudaPath() => Path.Combine(MindPaths.Runtime, "cudart") + ";" + Environment.GetEnvironmentVariable("PATH");

    private Task<string?>? _card;

    /// <summary>25/12: the graphics card her larger ear runs on, by its number among the Vulkan devices; null when there is none of its own (an
    /// integrated one was no faster than the processor) or he keeps her off it. Asked once per Mind process.</summary>
    public Task<string?> CardAsync()
    {
        if (!settings().MindUseGpu) return Task.FromResult<string?>(null);
        lock (_loadingGate) return _card ??= Task.Run(async () =>
        {
            var dir = ServerArgs.RuntimeDir(AppContext.BaseDirectory, MindPaths.Runtime, Backend.Vulkan);
            var exe = Path.Combine(dir, "llama-server.exe");
            if (!File.Exists(exe)) return null;
            return Devices.VulkanNumber(Devices.Pick(await ListDevicesAsync(exe, dir, Backend.Vulkan, CancellationToken.None), null));
        });
    }

    /// <summary><c>llama-server --list-devices</c> (≈ 1 s; 15 s at most): the GPUs this runtime sees, names and memory.</summary>
    private static async Task<IReadOnlyList<LlamaDevice>> ListDevicesAsync(string exe, string dir, Backend backend, CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true };
            psi.ArgumentList.Add("--list-devices");
            if (backend == Backend.Cuda) psi.Environment["PATH"] = CudaPath();
            using var p = Process.Start(psi);
            if (p is null) return [];
            try
            {
                var err = p.StandardError.ReadToEndAsync(ct);
                var outText = await p.StandardOutput.ReadToEndAsync(ct).WaitAsync(TimeSpan.FromSeconds(15), ct);
                await err.WaitAsync(TimeSpan.FromSeconds(2), ct);
                return Devices.Parse(outText);
            }
            finally
            {
                try { if (!p.WaitForExit(2000)) p.Kill(); } catch (Exception) { }   // a stuck driver never leaves it behind
            }
        }
        catch (Exception e) when (e is TimeoutException or System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
        {
            MindLog.Write($"runtime: list-devices failed ({e.GetType().Name})");
            return [];
        }
    }

    /// <summary>The server's GPU buffers (model, KV, compute) and a memory failure; the line itself is dropped.</summary>
    private void Read(string? line)
    {
        if (line is null) return;
        foreach (Match m in GpuBuffer().Matches(line))
            Interlocked.Add(ref _bufferMB, (int)Math.Round(double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture)));
        if (line.Contains("out of memory", StringComparison.OrdinalIgnoreCase) || line.Contains("failed to allocate", StringComparison.OrdinalIgnoreCase)) _oom = true;
    }

    /// <summary>Now (the bench asks after its rows): Windows' counter again when she runs on a GPU, else the number
    /// from the load.</summary>
    public (int VramMB, int RamMB) Memory()
    {
        try
        {
            if (_server is not { HasExited: false } s) return (_vramMB, 0);
            s.Refresh();
            int ram = (int)(s.WorkingSet64 / (1024 * 1024));
            int id = s.Id;
            if (_gpu && Sahar.Core.Mind.Runtime.Probe.Within(() => GpuPdh.ProcessMB(id), TimeSpan.FromSeconds(1)) is > 0 and var now) _vramMB = now;   // review I3
            return (_vramMB, ram);
        }
        catch (Exception) { return (_vramMB, 0); }
    }

    /// <summary>Under the load's gate (audit 2026-12-12): an unload never disposes the server a load is still waiting on.</summary>
    public async Task UnloadAsync()
    {
        await _gate.WaitAsync();
        try { Kill(); }
        finally { _gate.Release(); }
    }

    private void Kill()
    {
        var p = _server;
        _server = null;
        _client = null;
        Volatile.Write(ref _seat, null);
        _ready = null;
        Vision = false;
        if (p is null) return;
        try
        {
            if (!p.HasExited) { p.Kill(entireProcessTree: true); p.WaitForExit(3000); }
        }
        catch (Exception) { }
        p.Dispose();
        MindLog.Write("runtime: unloaded");
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }
}

/// <summary>The hardware probe (spec §4.3): RAM, DXGI adapters, AVX2, free disk under the models folder.</summary>
internal static class Probe
{
    public static HardwareProbe Read()
    {
        var gpus = Native.Adapters().Select(a => new Gpu(a.Vendor, a.DedicatedMB, a.Software, a.Name)).ToList();
        long free = 0;
        try { Directory.CreateDirectory(MindPaths.Models); free = new DriveInfo(Path.GetPathRoot(Path.GetFullPath(MindPaths.Models))!).AvailableFreeSpace / (1024 * 1024); }
        catch (Exception) { }
        return new HardwareProbe(Native.TotalRamMB(), gpus, Native.Avx2(), free, Native.FreeRamMB());
    }
}

/// <summary>CI's fake model (<c>--script file</c>): every request gets the next scripted line, streamed in chunks.
/// No llama-server runs; the protocol, the tool calls and the unload are tested around it.</summary>
internal sealed class ScriptRuntime(string file) : IMindRuntime, ILlm
{
    private readonly Sahar.Core.Mind.Runtime.ScriptLines _lines = new(File.ReadAllLines(file));   // diary lines answer by schema
    private bool _loaded;

    public bool Loaded => _loaded;
    public ILlm Llm => this;

    public async Task<RuntimeReady> WarmAsync(CancellationToken ct)
    {
        await Task.Delay(200, ct);
        _loaded = true;
        return new RuntimeReady("script", "", Tier.None, Backend.Cpu, 200, 0, 0);
    }

    public Task UnloadAsync() { _loaded = false; MindLog.Write("runtime: unloaded (script)"); return Task.CompletedTask; }

    /// <summary>0.24 CI: pictures her eyes sent (count, the last one's PNG size in pixels and bytes) and the glance's
    /// scripted answer (the test pipe may set it); pictures never take a line of the chat script.</summary>
    public int Pictures, PictureWidth, PictureHeight, PictureBytes;
    public string Glance { get; set; } = "{\"kind\":\"code\",\"stuck\":false,\"note\":\"ci glance\"}";
    public const string Deep = "شايفة شباك فيه كتابة 👀 (جواب CI)";

    public async Task<LlmReply> CompleteAsync(LlmRequest request, Action<string>? partial, CancellationToken ct)
    {
        if (!_loaded) await WarmAsync(ct);
        if (request.Messages.LastOrDefault(m => m.Png is { Length: > 24 }) is { Png: { } png })
        {
            Interlocked.Increment(ref Pictures);
            PictureBytes = png.Length;
            PictureWidth = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(16));   // the PNG's IHDR
            PictureHeight = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(png.AsSpan(20));
            await Task.Delay(150, ct);
            var seen = request.JsonSchema is null ? Deep : Glance;
            partial?.Invoke(seen);
            return new LlmReply(seen, 300, 20, TimeSpan.FromMilliseconds(150), TimeSpan.FromMilliseconds(150));
        }
        var text = _lines.Next(request.JsonSchema, request.Messages[^1].Content) ?? "{\"say\":\"\"}";
        if (text.StartsWith("#sleep ", StringComparison.Ordinal))
        {
            await Task.Delay(int.Parse(text[7..], CultureInfo.InvariantCulture), ct);
            text = _lines.Following() ?? "{\"say\":\"\"}";
        }
        int third = Math.Max(1, text.Length / 3);
        for (int i = 0; i < text.Length; i += third)
        {
            await Task.Delay(40, ct);
            partial?.Invoke(text.Substring(i, Math.Min(third, text.Length - i)));
        }
        return new LlmReply(text, 50, 20, TimeSpan.FromMilliseconds(40), TimeSpan.FromMilliseconds(160));
    }
}
