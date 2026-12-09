using System.Text.Json;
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
}
