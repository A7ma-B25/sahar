using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Sahar.Core.Jobs.Hermes;

/// <summary>One event of a run's SSE stream. <see cref="ArgsDigest"/> is the SHA-256 hex of the args (or preview) JSON, null when the event
/// carries none; the args themselves are never kept (spec §3, §9).</summary>
public sealed record HermesEvent(string Type, string? Tool, string? ArgsDigest)
{
    public override string ToString() => $"HermesEvent {{ Type = {Type}, Tool = {Tool} }}";
}

/// <summary>
/// Reads Hermes' <c>GET /v1/runs/{id}/events</c> SSE stream (spec §3): <c>:</c> comment lines (keepalive) and blank lines are skipped;
/// the type comes from the JSON <c>type</c>/<c>event</c> field, else from the preceding <c>event:</c> line. The docs say
/// <c>tool.started</c> carries <c>tool</c> and <c>preview</c> (an argument preview; final fix wave C2); the older guesses are still
/// read: tool = <c>tool</c>/<c>name</c>/<c>tool_name</c>, args = <c>preview</c>/<c>args</c>/<c>arguments</c>/<c>input</c> (also inside a
/// <c>data</c>/<c>payload</c> object). An event with none of them has no digest (null): the runner never feeds it to the loop
/// breaker. Never logs; nothing but the type, tool name and digest leaves this file.
/// </summary>
public static class HermesEvents
{
    private static readonly string[] ToolNames = ["tool", "name", "tool_name"];
    private static readonly string[] ArgNames = ["preview", "args", "arguments", "input"];

    public static async IAsyncEnumerable<HermesEvent> ReadAsync(TextReader reader, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        string? eventName = null;
        var data = new StringBuilder();
        while (true)
        {
            var line = await reader.ReadLineAsync(ct);
            if (line is null)
            {
                if (Build(eventName, data) is { } last) yield return last;
                yield break;
            }
            if (line.Length == 0)
            {
                if (Build(eventName, data) is { } ev) yield return ev;
                eventName = null;
                data.Clear();
                continue;
            }
            if (line[0] == ':') continue;   // «: keepalive»
            if (line.StartsWith("event:", StringComparison.Ordinal)) eventName = line[6..].Trim();
            else if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                if (data.Length > 0) data.Append('\n');
                data.Append(line[5..].TrimStart());
            }
        }
    }

    private static HermesEvent? Build(string? eventName, StringBuilder data)
    {
        if (data.Length == 0 && eventName is null) return null;
        string? type = eventName, tool = null, digest = null;
        if (data.Length > 0)
        {
            try
            {
                using var doc = JsonDocument.Parse(data.ToString());
                var root = doc.RootElement;
                if (root.ValueKind == JsonValueKind.Object)
                {
                    type = Str(root, "type") ?? Str(root, "event") ?? type;
                    (tool, digest) = ToolAndDigest(root);
                    if (tool is null && digest is null)
                        foreach (var inner in new[] { "data", "payload" })
                            if (root.TryGetProperty(inner, out var d) && d.ValueKind == JsonValueKind.Object) { (tool, digest) = ToolAndDigest(d); break; }
                }
            }
            catch (JsonException) { /* a data line that is not JSON: keep only the event name */ }
        }
        return type is null ? null : new HermesEvent(type, tool, digest);
    }

    private static (string? Tool, string? Digest) ToolAndDigest(JsonElement o)
    {
        string? tool = null, digest = null;
        foreach (var n in ToolNames) if ((tool = Str(o, n)) is not null) break;
        foreach (var n in ArgNames)
            if (o.TryGetProperty(n, out var a) && a.ValueKind != JsonValueKind.Null)
            {
                digest = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(a.GetRawText())));
                break;
            }
        return (tool, digest);
    }

    private static string? Str(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
