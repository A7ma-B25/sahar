using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Tests.Mind.Tools;

/// <summary>0.19 final review: a busy or locked box is never read as "no servers" (an op would then overwrite his
/// servers and every server's secret with nothing).</summary>
public sealed class ToolsBoxTests
{
    private sealed class Box : ISecretBox
    {
        public readonly Dictionary<string, byte[]> Files = [];
        public bool Busy;
        public byte[]? Read(string name) => Busy ? null : Files.GetValueOrDefault(name);
        public bool TryRead(string name, out byte[]? data) { data = Read(name); return !Busy; }
        public void Write(string name, ReadOnlySpan<byte> data) => Files[name] = data.ToArray();
        public void Delete(string name) => Files.Remove(name);
        public bool KeepAside(string name) { if (!Files.Remove(name, out var b)) return false; Files[name + ".bad"] = b; return true; }
    }

    private static McpToolsFile OneServer() =>
        McpCatalog.Empty with { Servers = [new McpServer("s1", "Files", "files", "url", "https://a.example/mcp", null, [], null, null, null, false, [])] };

    [Fact]
    public void Busy_LoadsNothing_NotEmpty()
    {
        var box = new Box();
        var tb = new ToolsBox(box);
        tb.Save(OneServer());
        tb.SaveSecrets(new() { ["s1"] = "k" });
        box.Busy = true;
        Assert.Null(tb.Load());
        Assert.Null(tb.Secrets());
        box.Busy = false;
        Assert.Single(tb.Load()!.Servers);
        Assert.Equal("k", tb.Secrets()!["s1"]);
    }

    /// <summary>1أ: his servers and their secrets are kept aside when they make no sense, never written over.</summary>
    [Fact]
    public void Senseless_IsKeptAside()
    {
        var box = new Box();
        box.Files[ToolsBox.ConfigName] = "{ half"u8.ToArray();
        box.Files[ToolsBox.SecretsName] = "{ half"u8.ToArray();
        var tb = new ToolsBox(box);
        Assert.Empty(tb.Load()!.Servers);
        Assert.Empty(tb.Secrets()!);
        Assert.Equal([ToolsBox.SecretsName + ".bad", ToolsBox.ConfigName + ".bad"], box.Files.Keys.OrderByDescending(k => k.Length));
    }

    [Fact]
    public void Missing_IsEmpty()
    {
        var tb = new ToolsBox(new Box());
        Assert.Empty(tb.Load()!.Servers);
        Assert.Empty(tb.Secrets()!);
    }
}
