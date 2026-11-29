using System.Text.Json;
using ModelContextProtocol.Client;
using ModelContextProtocol.Protocol;

// 0.21 CI only. LinkProbe <Sahar.Link.exe> <calls.json> [--hold <seconds>] [--png-dir <dir>]
// calls.json: [{"tool":"sahar_status","args":{}}, …] ("tool":"*list*" lists the tools). One session for all of them, like
// Claude's app; each result is one JSON line on stdout: {tool, isError, text, png (file saved under --png-dir), tools}.
// --hold keeps the session (and so her link sign) open that long after the last call.
if (args.Length < 2) { Console.Error.WriteLine("usage: LinkProbe <exe> <calls.json> [--hold s] [--png-dir d]"); return 2; }
string Opt(string name, string fallback) => Array.IndexOf(args, name) is var i and >= 0 && i + 1 < args.Length ? args[i + 1] : fallback;
var calls = JsonDocument.Parse(File.ReadAllText(args[1])).RootElement.EnumerateArray().Select(e => e.Clone()).ToList();
int hold = int.Parse(Opt("--hold", "0"));
string pngDir = Opt("--png-dir", Path.GetTempPath());

var transport = new StdioClientTransport(new StdioClientTransportOptions { Command = args[0], Name = "sahar" });
await using var client = await McpClient.CreateAsync(transport);
int n = 0;
foreach (var c in calls)
{
    var tool = c.GetProperty("tool").GetString()!;
    using var ms = new MemoryStream();
    using (var w = new Utf8JsonWriter(ms))
    {
        w.WriteStartObject();
        w.WriteString("tool", tool);
        if (tool == "*list*")
        {
            var tools = await client.ListToolsAsync();
            w.WriteStartArray("tools");
            foreach (var t in tools) w.WriteStringValue(t.Name);
            w.WriteEndArray();
        }
        else
        {
            var a = new Dictionary<string, object?>();
            if (c.TryGetProperty("args", out var args0) && args0.ValueKind == JsonValueKind.Object)
                foreach (var p in args0.EnumerateObject()) a[p.Name] = p.Value.Clone();
            var r = await client.CallToolAsync(tool, a);
            w.WriteBoolean("isError", r.IsError == true);
            w.WriteString("text", string.Join("\n", r.Content.OfType<TextContentBlock>().Select(b => b.Text)));
            if (r.Content.OfType<ImageContentBlock>().FirstOrDefault() is { } img)
            {
                var path = Path.Combine(pngDir, $"link-{++n}-{tool}.png");
                File.WriteAllBytes(path, img.DecodedData.ToArray());
                w.WriteString("png", path);
                w.WriteString("mime", img.MimeType);
            }
        }
        w.WriteEndObject();
    }
    Console.WriteLine(System.Text.Encoding.UTF8.GetString(ms.ToArray()));
}
if (hold > 0) await Task.Delay(TimeSpan.FromSeconds(hold));
return 0;
