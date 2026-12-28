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
        var r = TeamCompose.Parse(Reply("""{"each":"المشروع","columns":["المشروع","السعر","الرخصة"],"rows":[{"name":"Alpha","from":["1-1"],"cells":[{"column":"الرخصة","text":"MIT","from":["1-1"]},{"column":"السعر","text":"مجاني","from":["1-1"]}]},{"name":"Beta","from":["1-2"],"cells":[{"column":"السعر","text":"20 دولار","from":["1-2"]},{"column":"الرخصة","text":"GPL","from":[]}]},{"name":"Gamma","from":["1-3"],"cells":[{"column":"السعر","text":"مفتوح","from":[]}]}]}"""), Parts)!;
        Assert.Equal(["السعر", "الرخصة"], r.Table!.Columns);   // a cell stands under the column it names; the things' own column is their names
        Assert.Equal("MIT", r.Table.Rows[0].Cells[1]!.Text);
        Assert.Equal(["Alpha", "Beta"], r.Table.Rows.Select(x => x.Name.Text));   // Gamma's page never opened: no row
        Assert.Equal("20 دولار", r.Table.Rows[1].Cells[0]!.Text);
        Assert.Null(r.Table.Rows[1].Cells[1]);   // a licence nobody checked stays empty, never guessed
    }

    [Fact]
    public void TheSameThingTwice_IsOneRow_AndRowsFitTheColumns()
    {
        var r = TeamCompose.Parse(Reply("""{"columns":["السعر"],"rows":[{"name":"Alpha","from":["1-1"],"cells":[{"column":"السعر","text":"مجاني","from":["1-1"]},{"column":"غيرو","text":"زيادة","from":["1-1"]}]},{"name":" alpha ","from":["1-1"],"cells":[]}]}"""), Parts)!;
        var row = Assert.Single(r.Table!.Rows);
        Assert.Single(row.Cells);
    }

    /// <summary>His real brain, 26/12: «غير محدد» in a cell is nothing found, not a finding; a detail nobody found is told, not shown as an empty column.</summary>
    [Fact]
    public void WhatNobodyFound_IsSaidOnce()
    {
        var r = TeamCompose.Parse(Reply("""{"columns":["السعر","المؤسس"],"rows":[{"name":"Alpha","from":["1-1"],"cells":[{"column":"السعر","text":"مجاني","from":["1-1"]},{"column":"المؤسس","text":"غير محدد","from":["1-1"]}]}]}"""), Parts)!;
        Assert.Equal(["السعر"], r.Table!.Columns);
        Assert.Equal(["المؤسس"], r.Table.NotFound);
        Assert.Contains(CoreCheck.ByCode(Plan with { Count = 0 }, r), x => x.Contains("المؤسس"));
    }

    /// <summary>Review 27/12: a cell without a source is nobody's word; the first detail he asked for is told too when nobody found it; a column said twice is one.</summary>
    [Fact]
    public void ACellWithNoSource_IsNotShown_AndTheFirstDetailIsNotLost()
    {
        var r = TeamCompose.Parse(Reply("""{"each":"المشروع","columns":["السعر","الرخصة","الرخصة"],"rows":[{"name":"Alpha","from":["1-1"],"cells":[{"column":"السعر","text":"مجاني","from":[]},{"column":"الرخصة","text":"MIT","from":["1-1"]}]}]}"""), Parts)!;
        Assert.Equal(["الرخصة"], r.Table!.Columns);
        Assert.Equal(["السعر"], r.Table.NotFound);
        r = TeamCompose.Parse(Reply("""{"each":"المشروع","columns":["السعر","الرخصة"],"rows":[{"name":"Alpha","from":["1-1"],"cells":[{"column":"الرخصة","text":"MIT","from":["1-1"]}]}]}"""), Parts)!;
        Assert.Equal(["السعر"], r.Table!.NotFound);   // no cell at all, in the first place
        r = TeamCompose.Parse(Reply("""{"each":"مشروع","columns":["اسم المشروع","الرخصة"],"rows":[{"name":"Alpha","from":["1-1"],"cells":[{"column":"الرخصة","text":"MIT","from":["1-1"]}]}]}"""), Parts)!;
        Assert.Empty(r.Table!.NotFound);   // what each row is: its name, not a detail
        r = TeamCompose.Parse(Reply("""{"each":"مشروع","columns":["الاسم","الرخصة"],"rows":[{"name":"Alpha","from":["1-1"],"cells":[{"column":"الرخصة","text":"MIT","from":["1-1"]}]}]}"""), Parts)!;
        Assert.Empty(r.Table!.NotFound);
        // and when she writes the names there again, they are not said twice
        r = TeamCompose.Parse(Reply("""{"each":"مشروع","columns":["الاسم","الرخصة"],"rows":[{"name":"Alpha","from":["1-1"],"cells":[{"column":"الاسم","text":"alpha","from":["1-1"]},{"column":"الرخصة","text":"MIT","from":["1-1"]}]},{"name":"Beta","from":["1-2"],"cells":[{"column":"الاسم","text":"Beta","from":["1-2"]}]}]}"""), Parts)!;
        Assert.Equal(["الرخصة"], r.Table!.Columns);
        Assert.Empty(r.Table.NotFound);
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

    /// <summary>Her brain once went round in one sentence until its tokens ended, and his whole file was lost: no text and no list is without an end.</summary>
    [Fact]
    public void NoText_AndNoList_IsWithoutAnEnd()
    {
        foreach (var schema in new[] { CoreMake.Schema(true), CoreMake.Schema(true, ["السعر", "الوزن"]), CoreMake.Schema(false), TeamCompose.Schema })
        {
            using var doc = System.Text.Json.JsonDocument.Parse(schema);
            Walk(doc.RootElement);
        }

        static void Walk(System.Text.Json.JsonElement e)
        {
            if (e.ValueKind != System.Text.Json.JsonValueKind.Object) return;
            if (e.TryGetProperty("type", out var t) && t.ValueKind == System.Text.Json.JsonValueKind.String)
            {
                if (t.GetString() == "string") Assert.True(e.TryGetProperty("maxLength", out _) || e.TryGetProperty("enum", out _), e.GetRawText());
                if (t.GetString() == "array") Assert.True(e.TryGetProperty("maxItems", out _), e.GetRawText());
            }
            foreach (var p in e.EnumerateObject()) Walk(p.Value);
        }
    }

    /// <summary>A text that reached its end was cut in the middle: it goes, the rest of his file stands.</summary>
    [Fact]
    public void ATextCutAtItsEnd_Goes_TheFileStands()
    {
        string round = string.Concat(Enumerable.Repeat("ألفا مجاني، ", 200))[..TeamCompose.LineMax];
        var r = TeamCompose.Parse(
            """{"summary":[{"text":"في مشروعين مفحوصين","from":["1-1"]},{"text":"@","from":["1-1"]}],"table":{"each":"المشروع","columns":["السعر","الرخصة"],"rows":[{"name":"Alpha","from":["1-1"],"cells":[{"column":"السعر","text":"مجاني","from":["1-1"]},{"column":"الرخصة","text":"@","from":["1-1"]}]}]},"conclusion":{"text":"@","from":["1-1"]},"missing":["@"]}"""
                .Replace("@", round), Parts)!;
        Assert.Equal(["في مشروعين مفحوصين"], r.Summary.Select(s => s.Text));
        Assert.Equal(["السعر"], r.Table!.Columns);
        Assert.Null(r.Conclusion);
        Assert.DoesNotContain(r.Missing, m => m.Contains("ألفا مجاني"));
    }

    [Fact]
    public void ThePage_ShowsTheTable_Encoded_WithItsSources()
    {
        var r = TeamCompose.Parse(Reply("""{"columns":["<b>السعر"],"rows":[{"name":"Alpha","from":["1-1"],"cells":[{"column":"<b>السعر","text":"<script>","from":["1-1"]}]},{"name":"Beta","from":["1-2"],"cells":[]}]}"""), Parts)!;
        var html = TeamHtml.Core(r, "مقارنة <x>", Job, new DateTime(2026, 12, 26, 22, 0, 0));
        Assert.Contains("<table>", html);
        Assert.Contains("&lt;script&gt; <a href=\"#s1\">[1]</a>", html);
        Assert.DoesNotContain("<script>", html);
        Assert.Contains("ما لقينا", html);   // Beta's empty cell says so
        Assert.Contains("مقارنة &lt;x&gt;", html);
    }

    /// <summary>The columns are the plan's: nothing the maker writes can add one, and one that nobody answered is told.</summary>
    [Fact]
    public void HisDetails_AreTheColumns()
    {
        string[] his = ["الرخصة", "السعر \"كاش\"", "الوزن"];
        var r = TeamCompose.Parse(Reply("""{"each":"المشروع","columns":["غيرو"],"rows":[{"name":"Alpha","from":["1-1"],"cells":[{"column":"الرخصة","text":"MIT","from":["1-1"]},{"column":"غيرو","text":"شي","from":["1-1"]},{"column":"السعر \"كاش\"","text":"ببلاش","from":["1-1"]}]}]}"""), Parts, his)!;
        Assert.Equal(his[..2], r.Table!.Columns);
        Assert.Equal(["الوزن"], r.Table.NotFound);
        using var doc = System.Text.Json.JsonDocument.Parse(CoreMake.Schema(true, his));
        var table = doc.RootElement.GetProperty("properties").GetProperty("table").GetProperty("properties");
        Assert.False(table.TryGetProperty("columns", out _));
        Assert.Equal(his, table.GetProperty("rows").GetProperty("items").GetProperty("properties").GetProperty("cells").GetProperty("items").GetProperty("properties").GetProperty("column").GetProperty("enum").EnumerateArray().Select(x => x.GetString()));
        Assert.Contains("الأعمدة: الرخصة | السعر", CoreMake.Prompt(Job, Plan with { Details = his }, Parts, [])[1].Content);
    }

    /// <summary>His first real job, 28/12: under the table stood the researcher's sentences again, formal and untitled.</summary>
    [Fact]
    public void UnderATable_TheResearchersSentences_AreNotSaidAgain()
    {
        string cell = """{"columns":["السعر"],"rows":[{"name":"Alpha","from":["1-1"],"cells":[{"column":"السعر","text":"ببلاش","from":["1-1"]}]}]}""";
        var with = TeamHtml.Core(TeamCompose.Parse(Reply(cell), Parts)!, "مقارنة", Job, new DateTime(2026, 12, 28));
        Assert.DoesNotContain("<p>Alpha مجاني ورخصتو MIT", with);
        Assert.Contains("<blockquote>Alpha مجاني ورخصتو MIT</blockquote>", with);   // the quote stands among the sources
        Assert.Contains("Alpha مجاني ورخصتو MIT", TeamHtml.Core(TeamCompose.Parse(Reply("null"), Parts)!, "مقارنة", Job, new DateTime(2026, 12, 28)).Split("المصادر")[0]);   // no table: they are the file
        Assert.Contains("<h2>", TeamHtml.Core(TeamCompose.Fallback(Parts), "مقارنة", Job, new DateTime(2026, 12, 28)));
    }

    /// <summary>Her brain wrote the refs into the cells too, «(1-1)»: a ref we gave is no word for him; a range that is none of ours stays.</summary>
    [Fact]
    public void ARefInTheText_IsTakenOut()
    {
        var r = TeamCompose.Parse(Reply("""{"rows":[{"name":"Alpha (1-1)","from":["1-1"],"cells":[{"column":"السعر","text":"ببلاش (1-1، 1-2) لهلق","from":["1-1"]},{"column":"الوزن","text":"بين (8-10) كيلو","from":["1-1"]}]}]}"""), Parts, ["السعر", "الوزن"])!;
        Assert.Equal("Alpha", r.Table!.Rows[0].Name.Text);
        Assert.Equal(["ببلاش لهلق", "بين (8-10) كيلو"], r.Table.Rows[0].Cells.Select(c => c!.Text));
    }

    /// <summary>Her brain writes in the order of the shape: the table is made before anything is said about it.</summary>
    [Fact]
    public void TheTable_IsWrittenBeforeWhatIsSaidOfIt()
    {
        string s = CoreMake.Schema(true, ["السعر", "الوزن"]);
        Assert.True(s.IndexOf("\"table\":{", StringComparison.Ordinal) is var at and > 0 && at < s.IndexOf("\"summary\":{", StringComparison.Ordinal));
    }

    [Fact]
    public void ADepartmentReport_IsAsBefore()
    {
        var r = TeamCompose.Parse("""{"summary":[{"text":"في مشروعين","from":["1-1"]}],"sections":[],"conclusion":{"text":"","from":[]},"missing":[]}""", Parts)!;
        Assert.Null(r.Table);
        Assert.DoesNotContain("<table>", TeamHtml.Report(r, "س", new DateTime(2026, 12, 26)));
    }
}
