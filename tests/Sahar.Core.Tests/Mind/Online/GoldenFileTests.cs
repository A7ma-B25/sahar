using System.Text;
using System.Text.Json;
using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Tests.Mind.Tools;

namespace Sahar.Core.Tests.Mind.Online;

/// <summary>2ج spec §6.1: the questions the online brain must pick the right tool for (or none), kept as a check.</summary>
public sealed class GoldenFileTests
{
    private static List<(string Ask, string? Tool)> Rows()
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(GoldenRowsTests.Golden("online-tools.json")));
        return [.. doc.RootElement.EnumerateArray().Select(r => (r.GetProperty("ask").GetString()!,
            r.GetProperty("expectTool").ValueKind == JsonValueKind.Null ? null : r.GetProperty("expectTool").GetString()))];
    }

    [Fact]
    public void Golden_Has13Rows_AndTheTwoKeyAsks()
    {
        var rows = Rows();
        Assert.Equal(13, rows.Count);
        Assert.Contains(("شو الشاشة الأحسن للألعاب؟", (string?)null), rows);
        Assert.Contains(("شو هل الصفحة", "page.read"), rows);
        Assert.Equal(rows.Count, rows.Select(r => r.Ask).Distinct().Count());
        Assert.All(rows.Where(r => r.Tool is not null), r => Assert.NotNull(ToolCatalog.Get(r.Tool!)));   // real tools only
        Assert.Contains(rows, r => r.Tool is null);
    }

    // Final review I5: tools/mind/online_tools_eval.py asks the real brain with what ships (her tools by their wire names,
    // the real tool rules), read from this file. SAHAR_WRITE_GOLDEN=1 rewrites it after a change.
    internal static string Offer()
    {
        var turn = new MindMsg { T = "turn", Id = "x", Source = "chat", Window = true, Text = "x" };
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();
            w.WriteString("system", OnlinePrompt.ToolRules);
            w.WriteStartArray("tools");
            foreach (var t in (IEnumerable<ToolSpec>)[.. ToolCatalog.All, .. FindTools.ToolsFor(turn, false)]) ToolSchema.Write(w, t);
            w.WriteEndArray();
            w.WriteEndObject();
        }
        // A Windows checkout's raw strings carry CRLF, written as an escaped \r\n inside the JSON: the file is LF.
        return Encoding.UTF8.GetString(ms.ToArray()).Replace("\\r\\n", "\\n").Replace("\r\n", "\n") + "\n";
    }

    [Fact]
    public void Offer_FileIsWhatShips()
    {
        var path = GoldenRowsTests.Golden("online-tools-offer.json");
        if (Environment.GetEnvironmentVariable("SAHAR_WRITE_GOLDEN") == "1") File.WriteAllText(path, Offer());
        Assert.Equal(Offer(), File.ReadAllText(path).Replace("\r\n", "\n"));
        using var doc = JsonDocument.Parse(Offer());
        var names = doc.RootElement.GetProperty("tools").EnumerateArray().Select(t => t.GetProperty("function").GetProperty("name").GetString()).ToList();
        Assert.Contains("page__read", names);
        Assert.All(Rows().Where(r => r.Tool is not null), r => Assert.Contains(ToolSchema.Wire(r.Tool!), names));
    }
}
