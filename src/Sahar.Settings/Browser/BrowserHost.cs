using System.Diagnostics;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using Sahar.Core.Find;
using Sahar.Core.Link;

namespace Sahar.Settings.Browser;

/// <summary>
/// <c>Sahar.Settings.exe --browser --pipe &lt;name&gt;</c> (0.32.1): her browser window, started by the engine on first use. One pipe
/// (the name the engine gave: session + random part), current user only, one client — and before any byte is read, the
/// client must be Sahar.Engine.exe from the folder above this app (<see cref="LinkTrust.Server"/>); anything else is closed.
/// The gate starts first and is proved in use before the first search; one job at a time; the window hides 8 s after a
/// job ends or at once on stop. The engine gone, or 30 s with no engine: it quits. Its browser folder is emptied at start
/// and at quit. Logs codes, counts and milliseconds only.
/// </summary>
internal sealed class BrowserHost
{
    private static readonly UTF8Encoding Utf8 = new(false);
    private static readonly TimeSpan HideAfter = TimeSpan.FromSeconds(8), Lonely = TimeSpan.FromSeconds(30);

    private readonly UiSyncContext _ui;
    private readonly BrowserGate _gate;
    private readonly BrowserWindow _window;
    private readonly BrowserSearch _search;
    private readonly BrowserHits _hits = new();
    private readonly string _pipeName;
    private readonly SemaphoreSlim _write = new(1, 1);
    private StreamWriter? _writer;
    private Task<bool>? _ready;
    private CancellationTokenSource? _job;
    private int _jobId, _hideTicket;

    private BrowserHost(UiSyncContext ui, BrowserGate gate, string pipeName, string? testEngine)
    {
        (_ui, _gate, _pipeName) = (ui, gate, pipeName);
        _window = new BrowserWindow(ui, gate);
        _search = new BrowserSearch(_window, gate, testEngine);
        _window.StopPressed += () =>
        {
            SettingsLog.Write("browser: stop pressed");
            Send(new BrowserMsg { T = "stopped", Id = _jobId });   // also after a job: her answer may still be on its way
            Stop();
        };
    }

    public static int Run(Options options, string? pipeName)
    {
        if (pipeName is null || pipeName.Length is < 8 or > 100 || !pipeName.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.')) return 1;
        string folder = options.WebViewData is { } d ? d + "-browser"
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Sahar", "Browser.WebView2");
        try
        {
            Wipe(folder);
            var ui = new UiSyncContext();
            SynchronizationContext.SetSynchronizationContext(ui);
            // Test mode only: the UI test's fake sites (TestHosts) and its fake search engine (SAHAR_TEST_ENGINE).
            using var gate = new BrowserGate(new GateLimits(), Sahar.Core.Jobs.TestHosts.FromEnvironment(options.TestMode));
            var host = new BrowserHost(ui, gate, pipeName, options.TestMode ? Environment.GetEnvironmentVariable("SAHAR_TEST_ENGINE") : null);
            ui.Post(_ => host.Start(folder), null);
            int code = Loop();
            host._window.Close();
            SettingsLog.Write($"browser: exit {code} (gate {string.Join(' ', gate.Counts.Select(c => c.Key + "=" + c.Value))}; " +
                $"lock {string.Join(' ', host._window.Counts.Select(c => c.Key.Replace(' ', '-') + "=" + c.Value))})");
            Wipe(folder);
            return code;
        }
        catch (Exception e)
        {
            SettingsLog.Write($"browser: fatal ({Sahar.Core.Diagnostics.LogRules.Kind(e)})");
            return 1;
        }
    }

    private static unsafe int Loop()
    {
        Native.MSG m;
        while (Native.GetMessageW(&m, 0, 0, 0) > 0)
        {
            Native.TranslateMessage(&m);
            Native.DispatchMessageW(&m);
        }
        return (int)m.wParam;
    }

    /// <summary>Her browser folder only: nothing of a page stays after her.</summary>
    private static void Wipe(string folder)
    {
        for (int i = 0; i < 10 && Directory.Exists(folder); i++)
        {
            try { Directory.Delete(folder, recursive: true); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Thread.Sleep(200); }   // the browser is still closing
        }
    }

    private void Start(string folder)
    {
        _ready = ReadyAsync(folder);
        _ = Task.Run(ServeAsync);
    }

    /// <summary>True once the window runs and the gate is proved in use; every job waits for it.</summary>
    private async Task<bool> ReadyAsync(string folder)
    {
        try
        {
            await _window.StartAsync(folder);
            _window.Show(0, 0);   // the check loads in a shown window: it never depends on a hidden one loading
            bool ok = await _search.GateCheckAsync(CancellationToken.None);
            Hide(TimeSpan.Zero);
            SettingsLog.Write($"browser: ready (gate {(ok ? "in use" : "not in use")})");
            return ok;
        }
        catch (Exception e)
        {
            SettingsLog.Write($"browser: webview2 failed ({Sahar.Core.Diagnostics.LogRules.Kind(e)})");
            return false;
        }
    }

    private async Task ServeAsync()
    {
        var lonely = Stopwatch.StartNew();
        string engineFolder = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, ".."));
        while (lonely.Elapsed < Lonely)
        {
            using var server = new NamedPipeServerStream(_pipeName, PipeDirection.InOut, 1, PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
            using var wait = new CancellationTokenSource(Lonely - lonely.Elapsed);
            try { await server.WaitForConnectionAsync(wait.Token); }
            catch (OperationCanceledException) { break; }
            if (!LinkTrust.Server(ClientExe(server), engineFolder, null))
            {
                SettingsLog.Write("browser: a client that is not the engine was closed");
                continue;
            }
            SettingsLog.Write("browser: engine connected");
            try
            {
                _writer = new StreamWriter(server, Utf8) { NewLine = "\n", AutoFlush = true };
                Send(new BrowserMsg { T = "ready", Code = await _ready! ? FindCode.Ok : FindCode.NoGate });
                var lines = new BrowserLines(new StreamReader(server, Utf8, false));
                while (await lines.NextAsync(CancellationToken.None) is { } line)
                    if (BrowserWire.Read(line) is { } m) _ui.Post(_ => Received(m), null);
            }
            catch (Exception e) { SettingsLog.Write($"browser: pipe ({e.GetType().Name})"); }
            break;   // the engine went away: so does she
        }
        SettingsLog.Write("browser: no engine");
        _writer = null;
        _ui.Post(_ => Native.PostQuitMessage(0), null);
    }

    private void Received(BrowserMsg m)
    {
        switch (m.T)
        {
            case "search":
                if (m.Q is not { Length: > 0 and <= 500 } q) { Send(new BrowserMsg { T = "result", Id = m.Id, Code = FindCode.Refused }); break; }
                Job(m, async ct =>
                {
                    var reply = await _search.SearchAsync(q, ct);
                    _hits.Keep(reply.Hits);
                    return new BrowserMsg { T = "result", Id = m.Id, Code = reply.Code, Hits = [.. reply.Hits] };
                });
                break;
            case "open":
                // Only a link this run's own searches gave, exactly as it came.
                if (m.Url is not { } url || !_hits.Has(url)) { Send(new BrowserMsg { T = "result", Id = m.Id, Code = FindCode.Refused }); break; }
                Job(m, async ct => await _search.RenderAsync(url, ct) is { } text
                    ? new BrowserMsg { T = "result", Id = m.Id, Code = FindCode.Ok, Text = text }
                    : new BrowserMsg { T = "result", Id = m.Id, Code = FindCode.None });
                break;
            case "stop":
                Stop();
                break;
            case "theme":
                _window.Theme(m.Dark, m.Lang);
                break;
            case "quit":
                Native.PostQuitMessage(0);
                break;
        }
    }

    /// <summary>One job at a time: a new one while another runs is <c>busy</c>.</summary>
    private async void Job(BrowserMsg m, Func<CancellationToken, Task<BrowserMsg>> work)
    {
        if (_job is not null) { Send(new BrowserMsg { T = "result", Id = m.Id, Code = FindCode.Busy }); return; }
        var job = _job = new CancellationTokenSource();   // taken before any wait, so a second job is busy
        _jobId = m.Id;
        var clock = Stopwatch.StartNew();
        BrowserMsg reply;
        try
        {
            if (!await _ready!) reply = new BrowserMsg { T = "result", Id = m.Id, Code = FindCode.NoGate };   // the gate is not in use: no search
            else
            {
                job.Token.ThrowIfCancellationRequested();
                _window.Theme(m.Dark, m.Lang);
                _window.Show(m.X, m.Y);
                reply = await work(job.Token);
            }
        }
        catch (OperationCanceledException) { reply = new BrowserMsg { T = "result", Id = m.Id, Code = FindCode.Stopped }; }
        catch (Exception e)
        {
            SettingsLog.Write($"browser: {m.T} failed ({e.GetType().Name})");
            reply = new BrowserMsg { T = "result", Id = m.Id, Code = FindCode.None };
        }
        finally
        {
            _job = null;
            job.Dispose();
        }
        SettingsLog.Write($"browser: {m.T} {reply.Code} hits={reply.Hits?.Count ?? 0} text={reply.Text?.Length ?? 0} ms={clock.ElapsedMilliseconds}");
        Send(reply);
        // Audit 2026-12-12: Stop() hid only if no job ran, and the cancelled job ends later: a stopped job hides at once here.
        Hide(reply.Code == FindCode.Stopped ? TimeSpan.Zero : HideAfter);
    }

    private void Stop()
    {
        _job?.Cancel();
        Hide(TimeSpan.Zero);
    }

    /// <summary>Hidden after <paramref name="after"/>, unless a new job came meanwhile.</summary>
    private async void Hide(TimeSpan after)
    {
        int ticket = ++_hideTicket;
        if (after > TimeSpan.Zero) await Task.Delay(after);
        if (ticket == _hideTicket && _job is null) _window.Hide();
    }

    private async void Send(BrowserMsg m)
    {
        var w = _writer;
        if (w is null) return;
        await _write.WaitAsync();
        try { await w.WriteLineAsync(BrowserWire.Write(m)); }
        catch (Exception e) { SettingsLog.Write($"browser: send failed ({e.GetType().Name})"); }
        finally { _write.Release(); }
    }

    /// <summary>The connected client's program, read from the pipe itself (null: unknown, so refused).</summary>
    private static unsafe string? ClientExe(NamedPipeServerStream pipe)
    {
        if (!PipeNative.GetNamedPipeClientProcessId(pipe.SafePipeHandle, out uint pid) || pid == 0) return null;
        nint h = PipeNative.OpenProcess(0x1000, false, pid);   // PROCESS_QUERY_LIMITED_INFORMATION
        if (h == 0) return null;
        try
        {
            char* buffer = stackalloc char[1024];
            uint size = 1024;
            return PipeNative.QueryFullProcessImageNameW(h, 0, buffer, &size) ? new string(buffer, 0, (int)size) : null;
        }
        finally { PipeNative.CloseHandle(h); }
    }
}

internal static unsafe partial class PipeNative
{
    [LibraryImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool GetNamedPipeClientProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out uint pid);
    [LibraryImport("kernel32.dll", SetLastError = true)]
    public static partial nint OpenProcess(uint access, [MarshalAs(UnmanagedType.Bool)] bool inherit, uint pid);
    [LibraryImport("kernel32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool QueryFullProcessImageNameW(nint process, uint flags, char* name, uint* size);
    [LibraryImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)]
    public static partial bool CloseHandle(nint handle);
}
