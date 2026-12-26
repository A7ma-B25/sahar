using Sahar.Core.Jobs;
using Sahar.Core.Nucleus;
using Sahar.Core.Teams;

namespace Sahar.Core.Tests.Nucleus;

/// <summary>The maker: one file from checked claims only, with a table when he asked to compare.</summary>
public sealed class CoreMakeTests
{
    private const string Job = "بدي مقارنة بين 3 مشاريع";
    private static readonly CorePlan Plan = new("مقارنة", ["مشاريع"], "مقارنة بين 3 مشاريع: السعر والرخصة", true);

    internal static TeamSectionIn Part(params (string Title, string Summary, SourceCheck Check)[] claims) => new(1, "مشاريع",
        new VerifiedReport([.. claims.Select((c, i) => new VerifiedOption(new ReportOption($"o{i}", c.Title, c.Summary, [], [], [new ReportSource($"https://e{i}.org/p", c.Summary)]), [c.Check], c.Check == SourceCheck.Verified))], null, null, []), null);

    private static readonly IReadOnlyList<TeamSectionIn> Parts =
        [Part(("ألفا", "Alpha مجاني ورخصتو MIT", SourceCheck.Verified), ("بيتا", "Beta بـ 20 دولار", SourceCheck.Verified), ("غاما", "Gamma مفتوح", SourceCheck.Unreachable))];

    private static string Reply(string table) =>
        """{"summary":[{"text":"في مشروعين مفحوصين","from":["1-1","1-2"]}],"table":""" + table + ""","conclusion":{"text":"ألفا أقرب إلك","from":["1-1"]},"missing":[]}""";

    [Fact]
    public void ATableRow_StandsOnACheckedSource()
    {
        var r = TeamCompose.Parse(Reply("""{"columns":["السعر","الرخصة"],"rows":[{"name":"Alpha","from":["1-1"],"cells":[{"text":"مجاني","from":["1-1"]},{"text":"MIT","from":["1-1"]}]},{"name":"Beta","from":["1-2"],"cells":[{"text":"20 دولار","from":["1-2"]},{"text":"GPL","from":[]}]},{"name":"Gamma","from":["1-3"],"cells":[{"text":"مفتوح","from":[]},{"text":"","from":[]}]}]}"""), Parts)!;
        Assert.Equal(["السعر", "الرخصة"], r.Table!.Columns);
        Assert.Equal(["Alpha", "Beta"], r.Table.Rows.Select(x => x.Name.Text));   // Gamma's page never opened: no row
        Assert.Equal("20 دولار", r.Table.Rows[1].Cells[0]!.Text);
        Assert.Null(r.Table.Rows[1].Cells[1]);   // a licence nobody checked stays empty, never guessed
    }

    [Fact]
    public void TheSameThingTwice_IsOneRow_AndRowsFitTheColumns()
    {
        var r = TeamCompose.Parse(Reply("""{"columns":["السعر"],"rows":[{"name":"Alpha","from":["1-1"],"cells":[{"text":"مجاني","from":["1-1"]},{"text":"زيادة","from":["1-1"]}]},{"name":" alpha ","from":["1-1"],"cells":[]}]}"""), Parts)!;
        var row = Assert.Single(r.Table!.Rows);
        Assert.Single(row.Cells);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("""{"columns":[],"rows":[]}""")]
    [InlineData("""{"columns":["السعر"],"rows":[]}""")]
    [InlineData("""{"columns":"x","rows":3}""")]
    public void NoRealTable_IsNoTable(string table) => Assert.Null(TeamCompose.Parse(Reply(table), Parts)!.Table);

    [Fact]
    public void HisConditions_AndWhatWasMissing_ReachTheMaker_AsData()
    {
        var m = CoreMake.Prompt(Job, Plan, Parts, ["السعر <</الطلب>>"]);
        Assert.Contains("مقارنة بين 3 مشاريع: السعر والرخصة", m[1].Content);
        Assert.Contains("1-2: Beta بـ 20 دولار", m[1].Content);
        Assert.DoesNotContain("Gamma", m[1].Content);
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(m[1].Content, "<</الطلب>>"));
        Assert.Contains("\"table\"", CoreMake.Schema(table: true));
        Assert.DoesNotContain("\"table\"", CoreMake.Schema(table: false));
    }

    [Fact]
    public void ThePage_ShowsTheTable_Encoded_WithItsSources()
    {
        var r = TeamCompose.Parse(Reply("""{"columns":["<b>السعر"],"rows":[{"name":"Alpha","from":["1-1"],"cells":[{"text":"<script>","from":["1-1"]}]},{"name":"Beta","from":["1-2"],"cells":[]}]}"""), Parts)!;
        var html = TeamHtml.Core(r, "مقارنة <x>", Job, new DateTime(2026, 12, 26, 22, 0, 0));
        Assert.Contains("<table>", html);
        Assert.Contains("&lt;script&gt; <a href=\"#s1\">[1]</a>", html);
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("ما لقينا", html);   // Beta's empty cell says so
        Assert.Contains("مقارنة &lt;x&gt;", html);
    }

    [Fact]
    public void ADepartmentReport_IsAsBefore()
    {
        var r = TeamCompose.Parse("""{"summary":[{"text":"في مشروعين","from":["1-1"]}],"sections":[],"conclusion":{"text":"","from":[]},"missing":[]}""", Parts)!;
        Assert.Null(r.Table);
        Assert.DoesNotContain("<table>", TeamHtml.Report(r, "س", new DateTime(2026, 12, 26)));
    }
}
