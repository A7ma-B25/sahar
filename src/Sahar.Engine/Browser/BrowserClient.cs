using System.Diagnostics;
using System.IO.Pipes;
using System.Security.Cryptography;
using System.Text;
using Sahar.Core.Find;
using Sahar.Engine.Diagnostics;
using Sahar.Engine.Host;

namespace Sahar.Engine.Browser;

/// <summary>
/// 0.32.1 her browser window from the engine's side (modelled on <c>SurfaceClient</c>): starts <c>Sahar.Settings.exe
/// --browser --pipe &lt;name&gt;</c> on first use with a pipe name of this session and a random part, talks only to that very
/// process, and quits it after 2 minutes with nothing to do. One job at a time. Stop: asks, and after 2 s ends only the
/// process it started itself. The window's start check failed (the gate is not in use): every search is <c>blocked</c>.
/// Logs codes and counts only.
/// </summary>
internal sealed class BrowserClient(bool testMode) : IDisposable
{
    private static readonly UTF8Encoding Utf8 = new(false);
    private static readonly TimeSpan Idle = TimeSpan.FromMinutes(2), StartWait = TimeSpan.FromSeconds(60);

    private readonly SemaphoreSlim _one = new(1, 1);
    private readonly SemaphoreSlim _write = new(1, 1);
    private Process? _host;
    private NamedPipeClientStream? _pipe;
    private StreamWriter? _writer;
    private TaskCompletionSource<string>? _ready;
    private TaskCompletionSource<BrowserMsg>? _reply;
    private int _id, _idleTicket;

    /// <summary>Her body's top left (px): the window opens beside her.</summary>
    public Func<(int X, int Y)> Near { get; set; } = () => (0, 0);
    public Func<bool> Dark { get; set; } = () => false;
    public Func<string> Lang { get; set; } = () => "ar";
    /// <summary>He pressed «وقّفي» in her window.</summary>
    public event Action? StopPressed;

    public async Task<SearchReply> SearchAsync(string query, CancellationToken ct)
    {
        var r = await AskAsync(new BrowserMsg { T = "search", Q = query }, ct);
        return new(r.Code ?? FindCode.None, r.Hits ?? []);
    }

    /// <summary>The page's text, or null. Only a link of this run's own hits is opened (the window checks it again).</summary>
    public async Task<string?> RenderAsync(string url, CancellationToken ct)
    {
        var r = await AskAsync(new BrowserMsg { T = "open", Url = url }, ct);
        return r.Code == FindCode.Ok ? r.Text : null;
    }

    /// <summary>Asks the window to stop; a job still running 2 s later ends with the process this client started.</summary>
    public async Task StopAsync()
    {
        var reply = _reply;
        await WriteAsync(new BrowserMsg { T = "stop", Id = _id });
        if (reply is null) return;
        try { await reply.Task.WaitAsync(FindLimits.StopWithin); }
        catch (TimeoutException) { End("stop"); }
    }

    private async Task<BrowserMsg> AskAsync(BrowserMsg m, CancellationToken ct)
    {
        await _one.WaitAsync(ct);
        try
        {
            if (await EnsureAsync(ct) is { } code) return new BrowserMsg { Code = code };
            var reply = _reply = new TaskCompletionSource<BrowserMsg>(TaskCreationOptions.RunContinuationsAsynchronously);
            m.Id = ++_id;
            (m.X, m.Y) = Near();
            (m.Dark, m.Lang) = (Dark(), Lang());
            await WriteAsync(m);
            try { return await reply.Task.WaitAsync(ct); }
            catch (OperationCanceledException)
            {
                await StopAsync();
                throw;
            }
        }
        finally
        {
            _reply = null;
            _one.Release();
            QuitWhenIdle();
        }
    }

    /// <summary>Null when the window is up and its gate in use; else the code every job gets.</summary>
    private async Task<string?> EnsureAsync(CancellationToken ct)
    {
        if (_writer is null && !await StartAsync(ct)) return FindCode.NoWindow;
        string ready;
        try { ready = await _ready!.Task.WaitAsync(StartWait, ct); }
        catch (TimeoutException) { ready = FindCode.NoWindow; }
        if (ready == FindCode.NoWindow) End("not ready");
        return ready == FindCode.Ok ? null : ready;
    }

    private async Task<bool> StartAsync(CancellationToken ct)
    {
        if (!SettingsLauncher.Available) { Log.Write("browser: window not available"); return false; }
        string name = $"sahar-browser-{Process.GetCurrentProcess().SessionId}-{Convert.ToHexString(RandomNumberGenerator.GetBytes(12))}";
        try
        {
            _host = Process.Start(new ProcessStartInfo(SettingsLauncher.ExePath)
            { UseShellExecute = false, Arguments = $"--browser --pipe {name}" + (testMode ? " --test-mode" : "") });
        }
        catch (Exception e) { Log.Write($"browser: window not started ({e.GetType().Name})"); return false; }
        if (_host is null) return false;
        var clock = Stopwatch.StartNew();
        while (clock.Elapsed < TimeSpan.FromSeconds(30) && !_host.HasExited)
        {
            var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            try { await pipe.ConnectAsync(500, ct); }
            catch (Exception e) when (e is TimeoutException or IOException) { await pipe.DisposeAsync(); continue; }
            if (ServerPid(pipe) != _host.Id)
            {
                // Someone else answered on her pipe name: never talk to it.
                Log.Write("browser: pipe server is not the window she started");
                await pipe.DisposeAsync();
                End("impostor");
                return false;
            }
            _pipe = pipe;
            _ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
            _writer = new StreamWriter(pipe, Utf8) { NewLine = "\n", AutoFlush = true };
            _ = Task.Run(() => ReadAsync(pipe));
            Log.Write($"browser: window connected in {clock.ElapsedMilliseconds} ms");
            return true;
        }
        Log.Write(_host.HasExited ? $"browser: window exited ({_host.ExitCode})" : "browser: window never answered");
        End("no pipe");
        return false;
    }

    private static unsafe int ServerPid(NamedPipeClientStream pipe)
    {
        uint pid = 0;
        return Native.GetNamedPipeServerProcessId(pipe.SafePipeHandle.DangerousGetHandle(), &pid) != 0 ? (int)pid : 0;
    }

    private async Task ReadAsync(NamedPipeClientStream pipe)
    {
        try
        {
            var lines = new BrowserLines(new StreamReader(pipe, Utf8, false));
            while (await lines.NextAsync(CancellationToken.None) is { } line)
            {
                if (BrowserWire.Read(line) is not { } m) continue;
                if (m.T == "ready") _ready?.TrySetResult(m.Code ?? FindCode.NoWindow);
                else if (m.T == "result" && m.Id == _id) _reply?.TrySetResult(m);
                else if (m.T == "stopped" && m.Id == _id)
                {
                    Log.Write("browser: stop pressed");
                    StopPressed?.Invoke();
                }
            }
        }
        catch (Exception e) { Log.Write($"browser: pipe ({e.GetType().Name})"); }
        if (pipe != _pipe) return;
        Log.Write("browser: window went away");
        Drop();
    }

    private void Drop()
    {
        _writer = null;
        try { _pipe?.Dispose(); } catch (Exception) { }
        _pipe = null;
        _ready?.TrySetResult(FindCode.NoWindow);
        _reply?.TrySetResult(new BrowserMsg { T = "result", Id = _id, Code = FindCode.NoWindow });
    }

    private async Task WriteAsync(BrowserMsg m)
    {
        var w = _writer;
        if (w is null) return;
        await _write.WaitAsync();
        try { await w.WriteLineAsync(BrowserWire.Write(m)); }
        catch (Exception e) { Log.Write($"browser: send failed ({e.GetType().Name})"); }
        finally { _write.Release(); }
    }

    /// <summary>«انسي كل شي»: the window quits now (asked; ended if it does not within 2 s), so her browser folder is free
    /// to go. The window wipes the folder itself as it quits.</summary>
    public async Task QuitAsync()
    {
        if (_writer is null) return;
        await WriteAsync(new BrowserMsg { T = "quit" });
        Drop();
        if (_host is { } h && !await Task.Run(() => h.WaitForExit(FindLimits.StopWithin))) End("forget");
        Log.Write("browser: window closed for forget");
    }

    /// <summary>Two minutes with no job: the window quits (asked; ended if it does not).</summary>
    private async void QuitWhenIdle()
    {
        int ticket = Interlocked.Increment(ref _idleTicket);
        await Task.Delay(Idle);
        if (ticket != _idleTicket || _writer is null || !await _one.WaitAsync(0)) return;
        try
        {
            await WriteAsync(new BrowserMsg { T = "quit" });
            Drop();
            if (_host is { } h && !h.WaitForExit(FindLimits.StopWithin)) End("idle");
            Log.Write("browser: window closed after 2 min idle");
        }
        catch (Exception e)
        {
            // Audit 2026-12-12: async void — a process that went meanwhile (WaitForExit throws) must never end her.
            Log.Write($"browser: idle quit failed ({e.GetType().Name})");
            End("idle");
        }
        finally { _one.Release(); }
    }

    /// <summary>Ends only the process this client started (never one it did not).</summary>
    private void End(string why)
    {
        Drop();
        try
        {
            if (_host is { HasExited: false } h) { h.Kill(); Log.Write($"browser: window ended ({why})"); }
        }
        catch (Exception e) { Log.Write($"browser: end failed ({e.GetType().Name})"); }
        _host = null;
    }

    public void Dispose()
    {
        try { if (_writer is { } w && _write.Wait(500)) { try { w.WriteLine(BrowserWire.Write(new BrowserMsg { T = "quit" })); } finally { _write.Release(); } } }
        catch (Exception) { }
        Drop();
    }
}
