using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Learn;
using Sahar.Core.Mind.Runtime;

namespace Sahar.Mind.Learn;

/// <summary>0.28 Task 3: the search model's own llama-server — CPU only, started when asked, stopped after 5 quiet minutes,
/// inside her kill-on-close job. The UI tests name a fake's port instead (<c>SAHAR_TEST_EMBED</c>, test mode only).</summary>
internal sealed class EmbedHost : IDisposable
{
    private static readonly TimeSpan Idle = TimeSpan.FromMinutes(5), LoadLimit = TimeSpan.FromSeconds(90), ChatLimit = TimeSpan.FromSeconds(4);

    private readonly HelperFile _file;
    private readonly CancellationToken _quit;
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly SocketsHttpHandler _http = new() { UseProxy = false };
    private readonly Timer _idle;
    private readonly EmbedClient? _fake;
    private Process? _server;
    private EmbedClient? _client;
    private long _usedAt;

    public EmbedHost(HelperFile file, bool testMode, CancellationToken quit)
    {
        _file = file;
        _quit = quit;
        if (testMode && int.TryParse(Environment.GetEnvironmentVariable("SAHAR_TEST_EMBED"), out int port) && port is > 0 and < 65536)
            _fake = new EmbedClient(_http, port, "test");
        Study = new Embedder(() => Ready, ServerAsync);
        Chat = new Quick(Study);
        _idle = new Timer(_ => Rest(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }

    public bool Ready => _fake is not null || _file.Ready;

    /// <summary>For a study: waits for the server.</summary>
    public IEmbedder Study { get; }

    /// <summary>For a chat turn: no vector in 4 s (a cold start) and she searches by words this time.</summary>
    public IEmbedder Chat { get; }

    private sealed class Quick(IEmbedder inner) : IEmbedder
    {
        public async Task<EmbedResult> EmbedAsync(IReadOnlyList<string> texts, bool query, CancellationToken ct)
        {
            // off this thread: the first look at the file checks 639 MB
            try { return await Task.Run(() => inner.EmbedAsync(texts, query, CancellationToken.None), ct).WaitAsync(ChatLimit, ct); }
            catch (TimeoutException) { return new("failed", []); }
        }
    }

    private async Task<EmbedClient?> ServerAsync(CancellationToken ct)
    {
        Volatile.Write(ref _usedAt, Environment.TickCount64);
        if (_fake is not null) return _fake;
        await _gate.WaitAsync(ct);
        try
        {
            if (_server is { HasExited: false } && _client is { } up) return up;
            var dir = ServerArgs.RuntimeDir(AppContext.BaseDirectory, MindPaths.Runtime, Backend.Cpu);
            var exe = Path.Combine(dir, "llama-server.exe");
            if (!File.Exists(exe)) return null;
            int port = FreePort();
            var key = Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(24));
            var psi = new ProcessStartInfo(exe) { UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = dir, RedirectStandardError = true, RedirectStandardOutput = true };
            foreach (var a in EmbedArgs.For(_file.FullPath, port, key, Math.Clamp(Environment.ProcessorCount / 2, 2, 6))) psi.ArgumentList.Add(a);
            var sw = Stopwatch.StartNew();
            if (Process.Start(psi) is not { } p) return null;
            Native.KillWithMe(p.Handle);
            try { p.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception) { }
            p.OutputDataReceived += (_, _) => { };   // drained, never read
            p.ErrorDataReceived += (_, _) => { };
            p.BeginOutputReadLine();
            p.BeginErrorReadLine();
            var client = new EmbedClient(_http, port, key);
            while (!p.HasExited && sw.Elapsed < LoadLimit && !_quit.IsCancellationRequested)
            {
                if (await client.HealthyAsync(_quit))
                {
                    (_server, _client) = (p, client);
                    MindLog.Write($"learn: search model ready {sw.ElapsedMilliseconds}ms");
                    return client;
                }
                await Task.Delay(250, _quit);
            }
            MindLog.Write("learn: search model did not start");
            Kill(p);
            return null;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { return null; }
        finally { _gate.Release(); }
    }

    private void Rest()
    {
        if (Environment.TickCount64 - Volatile.Read(ref _usedAt) < Idle.TotalMilliseconds || !_gate.Wait(0)) return;
        try
        {
            if (_server is not { } p) return;
            (_server, _client) = (null, null);
            Kill(p);
            MindLog.Write("learn: search model rests");
        }
        finally { _gate.Release(); }
    }

    private static void Kill(Process p)
    {
        try { if (!p.HasExited) p.Kill(); } catch (Exception) { }
        p.Dispose();
    }

    private static int FreePort()
    {
        var l = new TcpListener(IPAddress.Loopback, 0);
        l.Start();
        int port = ((IPEndPoint)l.LocalEndpoint).Port;
        l.Stop();
        return port;
    }

    public void Dispose()
    {
        _idle.Dispose();
        if (_server is { } p) Kill(p);
        _server = null;
    }
}
