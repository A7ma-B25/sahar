using System.Diagnostics;
using System.IO.Pipes;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using Sahar.Core.Link;
using Sahar.Engine.Diagnostics;
using Windows.System;

namespace Sahar.Engine.Link;

/// <summary>
/// 0.21 «باب Claude» (spec §2): her second pipe, <c>\\.\pipe\sahar-link-&lt;SID&gt;</c>, apart from the settings pipe and
/// never reaching its command table. It exists only while the door is open; its ACL is this Windows user alone (the
/// network denied); one client served at a time — 0.21.1: the newest connection wins (the old one is dropped), so a
/// Claude that started Sahar.Link again is never locked out by its own older copy; closing the door drops the client at once. Every request passes Core's
/// <see cref="LinkGate"/> (the closed list, the level) and <see cref="LinkArgs"/> before a handler, and only the
/// handlers registered here for <see cref="LinkCatalog"/> names exist. Logs <see cref="LinkLog"/> lines only.
/// </summary>
internal sealed class LinkServer : IDisposable
{
    private static readonly UTF8Encoding Utf8 = new(false);
    private readonly DispatcherQueue _ui;
    private readonly Func<LinkLevel> _level;
    private readonly Dictionary<string, Func<JsonElement, CancellationToken, Task<LinkReply>>> _handlers = new(StringComparer.Ordinal);
    /// <summary>One opening of the door: its own stop and its own client (review M7: an older opening's late end never
    /// touches a newer one's client or state).</summary>
    private sealed class Opening
    {
        public readonly CancellationTokenSource Stop = new();
        /// <summary>0.21.1: the served client; a newer one replaces it (newest wins).</summary>
        public readonly LinkClients<NamedPipeServerStream> Clients = new();
    }

    /// <summary>The served client and one waiting instance (for the next client, who takes over).</summary>
    private const int Instances = 2;
    private Opening? _open;
    private bool _connected;
    private bool _toldNoPipe;
    private readonly DispatcherQueueTimer _leave;

    /// <summary>A client connected (true) or left (false); raised on the UI thread.</summary>
    public event Action<bool>? ConnectedChanged;
    public bool Connected => _connected;
    public bool IsOpen => _open is not null;

    public LinkServer(DispatcherQueue ui, Func<LinkLevel> level)
    {
        (_ui, _level) = (ui, level);
        // 0.21.1: a leave turns the sign off only when no new client came within the debounce (a takeover never flickers).
        _leave = ui.CreateTimer();
        _leave.IsRepeating = false;
        _leave.Interval = LinkClients<NamedPipeServerStream>.LeaveDebounce;
        _leave.Tick += (_, _) => { if (_open is { } o && o.Clients.Served is null) Changed(false); };
    }

    /// <summary>A handler for one catalog name (anything else is refused before it could be registered).</summary>
    public void Handle(string tool, Func<JsonElement, CancellationToken, Task<LinkReply>> handler)
    {
        if (LinkCatalog.Find(tool) is null) throw new ArgumentException("not a link tool", nameof(tool));
        _handlers[tool] = handler;
    }

    /// <summary>Runs <paramref name="f"/> on her UI thread (every engine touch from a handler goes through here).</summary>
    public Task<T> OnUi<T>(Func<T> f)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (!_ui.TryEnqueue(() => { try { done.SetResult(f()); } catch (Exception e) { done.SetException(e); } }))
            done.SetException(new OperationCanceledException());
        return done.Task;
    }

    /// <summary>The door's level changed (or she started): the pipe exists exactly while it is not off.</summary>
    public void Apply(LinkLevel level)
    {
        if (level == LinkLevel.Off) { Close(); return; }
        if (_open is not null) return;
        var opening = _open = new Opening();
        _ = Task.Run(() => AcceptLoop(opening));
        Log.Write("link: door open");
    }

    private void Close()
    {
        if (_open is not { } opening) return;
        _open = null;
        opening.Stop.Cancel();
        try { opening.Clients.Clear()?.Dispose(); } catch (IOException) { }   // the client goes at once
        _leave.Stop();
        Changed(false);   // review M7: closed is disconnected now, not when the old loop gets round to it
        Log.Write("link: door closed");
    }

    private static PipeSecurity Security()
    {
        using var id = WindowsIdentity.GetCurrent();
        var me = id.User ?? throw new InvalidOperationException("no user");
        var s = new PipeSecurity();
        s.SetAccessRuleProtection(isProtected: true, preserveInheritance: false);
        // The owner is the token's default owner — what a CurrentUserOnly client checks (CI 46248338497: with the user's
        // own SID as owner an elevated runner's client refused the pipe); only the user himself may read or write it.
        s.SetOwner(id.Owner ?? me);
        s.AddAccessRule(new PipeAccessRule(me, PipeAccessRights.FullControl, AccessControlType.Allow));   // him alone (no other user, no group)
        s.AddAccessRule(new PipeAccessRule(new SecurityIdentifier(WellKnownSidType.NetworkSid, null), PipeAccessRights.FullControl, AccessControlType.Deny));
        return s;
    }

    private async Task AcceptLoop(Opening opening)
    {
        var stop = opening.Stop.Token;
        string name;
        try { name = LinkPipe.Name(WindowsIdentity.GetCurrent().User!.Value); }
        catch (Exception e) { Log.Write($"link: no pipe ({e.GetType().Name})"); return; }
        // Review M1: the opening's first instance must be the first of that name (a pipe another program made first is
        // never joined). 0.21.1: from then on one of ours always exists — the next waiting instance is made while the
        // connected one is still held — so a later instance is never someone else's.
        bool first = true;
        while (!stop.IsCancellationRequested)
        {
            NamedPipeServerStream pipe;
            try
            {
                pipe = NamedPipeServerStreamAcl.Create(name, PipeDirection.InOut, Instances, PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | (first ? PipeOptions.FirstPipeInstance : 0), 0, 0, Security());
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                if (!_toldNoPipe) { _toldNoPipe = true; Log.Write($"link: pipe not made ({e.GetType().Name})"); }   // once, not every second
                first = opening.Clients.Served is null;   // nothing of ours holds the name: the next must be the first again
                try { await Task.Delay(1000, stop); } catch (OperationCanceledException) { return; }
                continue;
            }
            first = false;
            try { await pipe.WaitForConnectionAsync(stop); }
            catch (Exception)
            {
                await pipe.DisposeAsync();
                if (stop.IsCancellationRequested) return;
                first = opening.Clients.Served is null;
                continue;
            }
            _toldNoPipe = false;
            if (opening.Clients.Arrived(pipe) is { } old)
            {
                Log.Write("link: client replaced");   // the newest wins: the older one is dropped (never two served)
                try { old.Dispose(); } catch (IOException) { }
            }
            SetConnected(opening, true);
            _ = ServeClient(opening, pipe, stop);
        }
    }

    private async Task ServeClient(Opening opening, NamedPipeServerStream pipe, CancellationToken stop)
    {
        try { await Serve(opening, pipe, stop); }
        finally
        {
            try { await pipe.DisposeAsync(); } catch (IOException) { }
            if (opening.Clients.Left(pipe)) Left(opening);   // a replaced client's end is not a leave
        }
    }

    private void SetConnected(Opening opening, bool on) =>
        _ui.TryEnqueue(() => { if (opening == _open) { _leave.Stop(); Changed(on); } });   // an opening that was closed says nothing more

    /// <summary>0.21.1: the served client left: the sign goes off after the debounce unless a new one came.</summary>
    private void Left(Opening opening) =>
        _ui.TryEnqueue(() => { if (opening == _open && opening.Clients.Served is null) { _leave.Stop(); _leave.Start(); } });

    private void Changed(bool on)
    {
        if (_connected == on) return;
        _connected = on;
        Log.Write(on ? "link: client connected" : "link: client left");
        try { ConnectedChanged?.Invoke(on); } catch (Exception e) { Log.Write($"link: sign failed ({e.GetType().Name})"); }
    }

    private async Task Serve(Opening opening, NamedPipeServerStream pipe, CancellationToken stop)
    {
        try
        {
            using var reader = new StreamReader(pipe, Utf8, false, 1 << 14);
            await using var writer = new StreamWriter(pipe, Utf8, 1 << 16) { NewLine = "\n", AutoFlush = true };
            while (!stop.IsCancellationRequested)
            {
                var line = await ReadLine(reader, stop);
                if (line is null) return;
                if (!ReferenceEquals(opening.Clients.Served, pipe)) return;   // 0.21.1: replaced — only the newest is served
                var reply = await Dispatch(line, stop);
                await writer.WriteLineAsync(LinkWire.Encode(reply).AsMemory(), stop);
            }
        }
        catch (Exception e) when (e is IOException or OperationCanceledException or ObjectDisposedException) { }
    }

    /// <summary>A line of at most <see cref="LinkPipe.RequestMax"/> characters; a longer one ends the connection.</summary>
    private static async Task<string?> ReadLine(StreamReader reader, CancellationToken stop)
    {
        var b = new StringBuilder();
        var one = new char[1];
        while (true)
        {
            int n = await reader.ReadAsync(one.AsMemory(), stop);
            if (n == 0) return null;
            if (one[0] == '\n') return b.ToString().TrimEnd('\r');
            if (b.Length >= LinkPipe.RequestMax) return null;
            b.Append(one[0]);
        }
    }

    private async Task<LinkReply> Dispatch(string line, CancellationToken stop)
    {
        var sw = Stopwatch.StartNew();
        var request = LinkWire.DecodeRequest(line);
        if (request is null) { Log.Write(LinkLog.Line(null, "refused", sw.ElapsedMilliseconds)); return new LinkReply(0, false, LinkWords.Unknown, Code: "unknown"); }
        var level = await OnUi(_level);
        var verdict = LinkGate.Check(request.Tool, level);
        LinkReply reply;
        if (verdict != LinkVerdict.Ok)
            reply = new LinkReply(request.Id, false, verdict switch { LinkVerdict.Closed => LinkWords.Closed, LinkVerdict.NeedsTry => LinkWords.NeedsTry, _ => LinkWords.Unknown },
                Code: verdict switch { LinkVerdict.Closed => "closed", LinkVerdict.NeedsTry => "refused", _ => "unknown" });
        else if (LinkArgs.Check(request.Tool, request.Args ?? default) is { } bad)
            reply = new LinkReply(request.Id, false, bad, Code: "bad-args");
        else if (!_handlers.TryGetValue(request.Tool, out var handler))
            reply = new LinkReply(request.Id, false, LinkWords.Unknown, Code: "unknown");
        else
        {
            try { reply = (await handler(request.Args ?? default, stop)) with { Id = request.Id }; }
            catch (Exception e) when (e is not OperationCanceledException || !stop.IsCancellationRequested)
            {
                Log.Write($"link: handler failed ({e.GetType().Name})");
                reply = new LinkReply(request.Id, false, "ما زبطت هلق.", Code: "error");
            }
        }
        Log.Write(LinkLog.Line(request.Tool, reply.Ok ? "ok" : reply.Code is "refused" or "closed" or "unknown" or "bad-args" ? "refused" : "error", sw.ElapsedMilliseconds));
        return reply;
    }

    public void Dispose() => Close();
}
