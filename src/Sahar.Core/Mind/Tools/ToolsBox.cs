using System.Text;
using System.Text.Json;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Mind.Tools;

/// <summary>
/// 0.19: her tool config (<c>tools</c>) and the servers' secrets (<c>tools-secrets</c>) in her sealed box. Final review:
/// a busy or locked box reads as null — never as "nothing" — so no op can overwrite his servers or their secrets with
/// an empty list; a missing entry is empty.
/// </summary>
public sealed class ToolsBox(ISecretBox box)
{
    public const string ConfigName = "tools", SecretsName = "tools-secrets";

    public McpToolsFile? Load()
    {
        if (!box.TryRead(ConfigName, out var b)) return null;
        var f = McpCatalog.Parse(b is null ? null : Encoding.UTF8.GetString(b));
        return b is { Length: > 0 } && ReferenceEquals(f, McpCatalog.Empty) && !box.KeepAside(ConfigName) ? null : f;   // 1أ: makes no sense: never written over
    }

    public void Save(McpToolsFile f) => box.Write(ConfigName, Encoding.UTF8.GetBytes(McpCatalog.Serialize(f)));

    public Dictionary<string, string>? Secrets()
    {
        if (!box.TryRead(SecretsName, out var b)) return null;
        if (b is null) return [];
        try { return JsonSerializer.Deserialize(b, ToolsJson.Default.DictionaryStringString) ?? []; }
        catch (JsonException) { return box.KeepAside(SecretsName) ? [] : null; }
    }

    public void SaveSecrets(Dictionary<string, string> s) => box.Write(SecretsName, JsonSerializer.SerializeToUtf8Bytes(s, ToolsJson.Default.DictionaryStringString));
}
