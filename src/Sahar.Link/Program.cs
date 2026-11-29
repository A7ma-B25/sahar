using System.IO.Pipes;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Sahar.Core.Link;

// 0.21 «باب Claude» (spec §2): the stdio MCP server Claude's desktop app starts. It holds no logic: the tools are Core's
// closed list (LinkCatalog), and each call is one JSON line on her link pipe \\.\pipe\sahar-link-<SID>, which exists only
// while he has opened the door. No pipe: every call answers «الباب مسكّر…». Writes nothing to disk, logs nothing.
var link = new PipeLink();
var options = new McpServerOptions
{
    ServerInfo = new Implementation { Name = "sahar", Version = Sahar.Core.CoreInfo.Version },
    Capabilities = new ServerCapabilities { Tools = new ToolsCapability() },
    ServerInstructions = "Sahar, a desktop companion. These tools let you look at her and try her out while her owner watches. "
        + "What you may do depends on the door level he chose in her settings («باب Claude»); her answers are Arabic.",
    Handlers = new McpServerHandlers
    {
        ListToolsHandler = (_, _) => ValueTask.FromResult(new ListToolsResult
        {
            Tools = [.. LinkCatalog.Tools.Select(t => new Tool { Name = t.Name, Description = t.Description, InputSchema = Schema(t.Schema) })],
        }),
        // 0.21.1: nothing in a call ends this process or reaches the SDK as an exception (Claude's app dropped her tools
        // after a failing server): every trouble is a text answer.
        CallToolHandler = async (ctx, ct) =>
        {
            var p = ctx.Params!;
            if (LinkCatalog.Find(p.Name) is null) return Text(LinkWords.Unknown, error: true);
            LinkReply reply;
            try { reply = await link.CallAsync(p.Name, Args(p.Arguments), ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception) { return Text(LinkWords.Closed, error: true); }
            if (reply.Png is { Length: > 0 } png)
            {
                byte[] bytes;
                try { bytes = Convert.FromBase64String(png); }
                catch (FormatException) { return Text(LinkWords.Unknown, error: true); }
                return new CallToolResult { Content = [ImageContentBlock.FromBytes(bytes, "image/png"), new TextContentBlock { Text = reply.Text ?? "" }] };
            }
            return Text(reply.Text ?? "", error: !reply.Ok);
        },
    },
};
await using var server = McpServer.Create(new StdioServerTransport("sahar", null), options);
await server.RunAsync();
link.Dispose();

static JsonElement Schema(string json)
{
    using var doc = JsonDocument.Parse(json);
    return doc.RootElement.Clone();
}

static CallToolResult Text(string text, bool error) => new() { IsError = error, Content = [new TextContentBlock { Text = text }] };

static JsonElement Args(IDictionary<string, JsonElement>? args)
{
    var buf = new System.Buffers.ArrayBufferWriter<byte>();
    using (var w = new Utf8JsonWriter(buf))
    {
        w.WriteStartObject();
        if (args is not null)
            foreach (var (k, v) in args)
            {
                w.WritePropertyName(k);
                v.WriteTo(w);
            }
        w.WriteEndObject();
    }
    using var doc = JsonDocument.Parse(buf.WrittenMemory);
    return doc.RootElement.Clone();
}

/// <summary>One connection to her link pipe, opened on the first call and kept while Claude keeps this process (her
/// sign shows while it is open). 0.21.1: pipe trouble never ends this process — a call tries the pipe for up to ~5 s
/// (LinkRetry), a connection the engine dropped (a newer client took the door) is noticed and made again, and the words
/// say why it failed: no pipe («مسكّر»), held by another connection, or not her engine.</summary>
internal sealed class PipeLink : IDisposable
{
    private static readonly UTF8Encoding Utf8 = new(false);
    private readonly SemaphoreSlim _one = new(1, 1);
    private NamedPipeClientStream? _pipe;
    private StreamReader? _reader;
    private StreamWriter? _writer;
    private int _id;

    public async Task<LinkReply> CallAsync(string tool, JsonElement args, CancellationToken ct)
    {
        await _one.WaitAsync(ct);
        try
        {
            // Two tries: the first may meet a connection the engine already dropped for a newer client.
            for (int attempt = 0; ; attempt++)
            {
                if (!Alive()) Drop();
                if (_pipe is null)
                {
                    var dial = await LinkRetry.RunAsync(DialAsync, LinkRetry.Budget, LinkRetry.Step, ct);
                    if (dial != LinkDial.Ok) return new LinkReply(0, false, LinkWords.For(dial), Code: LinkWords.Code(dial));
                }
                int id = ++_id;
                bool sent = false;
                try
                {
                    await _writer!.WriteLineAsync(LinkWire.Encode(new LinkRequest(id, tool, args)).AsMemory(), ct);
                    sent = true;
                    using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                    limit.CancelAfter(TimeSpan.FromSeconds(LinkCatalog.WaitMax + 30));
                    // 0.21 review I10: a reply to a call Claude gave up on is skipped (never taken as this one's).
                    if (await LinkWire.ReadReplyAsync(_reader!, id, limit.Token) is { } reply) return reply;
                }
                catch (Exception e) when (e is IOException or ObjectDisposedException or InvalidOperationException
                    || e is OperationCanceledException && !ct.IsCancellationRequested) { }
                Drop();   // the door closed, she quit, or a newer client has the door
                // Not sent: it never reached her, so it is sent again on a new connection. Sent but unanswered: only a read
                // tool is asked again (a try tool may have been done already).
                if (attempt == 0 && (!sent || LinkCatalog.Find(tool)?.Kind == LinkKind.Read)) continue;
                return new LinkReply(id, false, LinkWords.Closed, Code: "closed");
            }
        }
        finally { _one.Release(); }
    }

    /// <summary>False when the engine has ended this connection (PeekNamedPipe fails on a broken pipe).</summary>
    private bool Alive()
    {
        if (_pipe is null) return true;
        try { return _pipe.IsConnected && Native.PeekNamedPipe(_pipe.SafePipeHandle, 0, 0, 0, out _, 0); }
        catch (Exception e) when (e is ObjectDisposedException or InvalidOperationException) { return false; }
    }

    private async Task<LinkDial> DialAsync(CancellationToken ct)
    {
        string? sid;
        try { sid = WindowsIdentity.GetCurrent().User?.Value; }
        catch (PlatformNotSupportedException) { return LinkDial.Missing; }
        if (sid is null) return LinkDial.Missing;
        var name = LinkPipe.Name(sid);
        // CurrentUserOnly: the pipe must be owned by this same Windows user (never another user's or a planted one).
        var pipe = new NamedPipeClientStream(".", name, PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try { await pipe.ConnectAsync(400, ct); }
        catch (Exception e) when (e is TimeoutException or IOException)
        {
            await pipe.DisposeAsync();
            return Native.PipeExists(name) ? LinkDial.Busy : LinkDial.Missing;
        }
        catch (UnauthorizedAccessException)
        {
            await pipe.DisposeAsync();   // not made by this user
            return LinkDial.Untrusted;
        }
        // 0.21 review M1, 0.21.1: the pipe's maker must be her engine, Sahar.Engine.exe from her install folder or this
        // program's own folder.
        if (!LinkTrust.Server(ServerExe(pipe), AppContext.BaseDirectory, InstallFolder()))
        {
            await pipe.DisposeAsync();
            return LinkDial.Untrusted;
        }
        _pipe = pipe;
        _reader = new StreamReader(pipe, Utf8, false, 1 << 16);
        _writer = new StreamWriter(pipe, Utf8, 1 << 12) { NewLine = "\n", AutoFlush = true };
        return LinkDial.Ok;
    }

    private static string InstallFolder()
    {
        string? at = null;
        try
        {
            using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(LinkTrust.UninstallKey);
            at = key?.GetValue("InstallLocation") as string;
        }
        catch (Exception e) when (e is System.Security.SecurityException or IOException or UnauthorizedAccessException) { }
        return LinkTrust.InstallFolder(at, Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
    }

    private static string? ServerExe(NamedPipeClientStream pipe)
    {
        try
        {
            if (!Native.GetNamedPipeServerProcessId(pipe.SafePipeHandle, out uint pid) || pid == 0) return null;
            // Limited query: works for an engine started elevated too, and reads nothing of the process but its path.
            var h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, false, pid);
            if (h == 0) return null;
            try
            {
                unsafe
                {
                    char* buf = stackalloc char[1024];
                    uint n = 1024;
                    return Native.QueryFullProcessImageName(h, 0, buf, ref n) && n > 0 ? new string(buf, 0, (int)n) : null;
                }
            }
            finally { Native.CloseHandle(h); }
        }
        catch (Exception e) when (e is ObjectDisposedException or InvalidOperationException) { return null; }
    }

    private void Drop()
    {
        try { _pipe?.Dispose(); } catch (IOException) { }
        _pipe = null;
        _reader = null;
        _writer = null;
    }

    public void Dispose() => Drop();
}

internal static partial class Native
{
    public const uint PROCESS_QUERY_LIMITED_INFORMATION = 0x1000;

    [System.Runtime.InteropServices.LibraryImport("kernel32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    public static partial bool GetNamedPipeServerProcessId(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, out uint pid);

    [System.Runtime.InteropServices.LibraryImport("kernel32.dll", SetLastError = true)]
    public static partial nint OpenProcess(uint access, [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)] bool inherit, uint pid);

    [System.Runtime.InteropServices.LibraryImport("kernel32.dll", EntryPoint = "QueryFullProcessImageNameW", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    public static unsafe partial bool QueryFullProcessImageName(nint process, uint flags, char* name, ref uint size);

    [System.Runtime.InteropServices.LibraryImport("kernel32.dll")]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    public static partial bool CloseHandle(nint handle);

    [System.Runtime.InteropServices.LibraryImport("kernel32.dll", SetLastError = true)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    public static partial bool PeekNamedPipe(Microsoft.Win32.SafeHandles.SafePipeHandle pipe, nint buffer, uint size, nint read, out uint available, nint left);

    [System.Runtime.InteropServices.LibraryImport("kernel32.dll", EntryPoint = "WaitNamedPipeW", SetLastError = true, StringMarshalling = System.Runtime.InteropServices.StringMarshalling.Utf16)]
    [return: System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.Bool)]
    private static partial bool WaitNamedPipe(string name, uint timeoutMs);

    private const int ERROR_FILE_NOT_FOUND = 2;

    /// <summary>0.21.1: whether the pipe exists at all (busy or free) — WaitNamedPipe fails with FILE_NOT_FOUND only when
    /// there is no instance. It opens nothing, so it never takes the engine's waiting instance.</summary>
    public static bool PipeExists(string name)
    {
        if (WaitNamedPipe(@"\\.\pipe\" + name, 1)) return true;
        return System.Runtime.InteropServices.Marshal.GetLastPInvokeError() != ERROR_FILE_NOT_FOUND;
    }
}
