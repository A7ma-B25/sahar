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
        CallToolHandler = async (ctx, ct) =>
        {
            var p = ctx.Params!;
            if (LinkCatalog.Find(p.Name) is null) return Text(LinkWords.Unknown, error: true);
            var reply = await link.CallAsync(p.Name, Args(p.Arguments), ct);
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
/// sign shows while it is open); a broken pipe is tried once more on the next call.</summary>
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
            if (!await ConnectAsync(ct)) return new LinkReply(0, false, LinkWords.Closed, Code: "closed");
            int id = ++_id;
            try
            {
                await _writer!.WriteLineAsync(LinkWire.Encode(new LinkRequest(id, tool, args)).AsMemory(), ct);
                using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
                limit.CancelAfter(TimeSpan.FromSeconds(LinkCatalog.WaitMax + 30));
                var line = await _reader!.ReadLineAsync(limit.Token);
                if (LinkWire.DecodeReply(line) is { } reply && reply.Id == id) return reply;
                Drop();
                return new LinkReply(id, false, LinkWords.Closed, Code: "closed");
            }
            catch (Exception e) when (e is IOException or ObjectDisposedException or OperationCanceledException && !ct.IsCancellationRequested)
            {
                Drop();   // the door closed (or she quit) under the call
                return new LinkReply(id, false, LinkWords.Closed, Code: "closed");
            }
        }
        finally { _one.Release(); }
    }

    private async Task<bool> ConnectAsync(CancellationToken ct)
    {
        if (_pipe is { IsConnected: true }) return true;
        Drop();
        string? sid;
        try { sid = WindowsIdentity.GetCurrent().User?.Value; }
        catch (PlatformNotSupportedException) { return false; }
        if (sid is null) return false;
        // CurrentUserOnly: the pipe must be owned by this same Windows user (never another user's or a planted one).
        var pipe = new NamedPipeClientStream(".", LinkPipe.Name(sid), PipeDirection.InOut, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
        try { await pipe.ConnectAsync(1000, ct); }
        catch (Exception e) when (e is TimeoutException or IOException or UnauthorizedAccessException)
        {
            await pipe.DisposeAsync();
            return false;
        }
        _pipe = pipe;
        _reader = new StreamReader(pipe, Utf8, false, 1 << 16);
        _writer = new StreamWriter(pipe, Utf8, 1 << 12) { NewLine = "\n", AutoFlush = true };
        return true;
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
