using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Mind.Approvals;

/// <summary>The fingerprint of an ask: SHA-256 hex over a versioned line of everything that decides what would run.</summary>
public static class ApprovalPrint
{
    public static string Of(string tool, JsonElement args, ActSource source, string turnId, string id) =>
        Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"v1\n{tool}\n{Canonical(args)}\n{source}\n{turnId}\n{id}")));

    /// <summary>The args as JSON with object keys sorted (same canonical form the MCP pin uses).</summary>
    public static string Canonical(JsonElement args)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms)) McpSchema.Canonical(w, args);
        return Encoding.UTF8.GetString(ms.ToArray());
    }
}
