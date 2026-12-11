using Sahar.Core.Teams;

namespace Sahar.Core.Tests.Teams;

/// <summary>2د spec §4.3: one staff member's section — its fixed instruction and its shape rules.</summary>
public sealed class TeamSectionTests
{
    private const string Quote = "the battery lasts for twelve hours easily";

    private static string Claim(string text, string url = "https://a.example/page", string quote = Quote) =>
        $$"""{ "text": "{{text}}", "url": "{{url}}", "quote": "{{quote}}" }""";

    private static string Section(params string[][] paragraphs) =>
        """{ "title": "البطارية", "paragraphs": [ """ + string.Join(",", paragraphs.Select(p => """{ "claims": [ """ + string.Join(",", p) + " ] }")) + """ ], "gaps": [] }""";

    [Fact]
    public void Parse_Section_OneOptionPerClaim()
    {
        var r = TeamSection.Parse(Section([Claim("أ1"), Claim("أ2")], [Claim("ب1"), Claim("ب2")]))!;

        Assert.Equal(["P1C1", "P1C2", "P2C1", "P2C2"], r.Options.Select(o => o.Id));
        Assert.All(r.Options, o => Assert.Equal("البطارية", o.Title));
        Assert.Equal(["أ1", "أ2", "ب1", "ب2"], r.Options.Select(o => o.Summary));
        Assert.All(r.Options, o => { Assert.Empty(o.Pros); Assert.Empty(o.Cons); });
        Assert.Equal(new Sahar.Core.Jobs.ReportSource("https://a.example/page", Quote), Assert.Single(r.Options[0].Sources));
        Assert.Null(r.RecommendOption);
    }

    [Fact]
    public void Parse_NoClaimsWithGaps_IsValidEmptySection()
    {
        var r = TeamSection.Parse("""{ "title": "", "paragraphs": [], "gaps": ["ما لقيت مصدر متأكد منو"] }""");

        Assert.NotNull(r);
        Assert.Empty(r.Options);
        Assert.Equal(["ما لقيت مصدر متأكد منو"], r.Gaps);
        Assert.Null(TeamSection.Parse("""{ "title": "", "gaps": [] }"""));     // no paragraphs array: not a section
        Assert.Null(TeamSection.Parse("ما في JSON"));
    }

    [Fact]
    public void Parse_BadSource_ClaimKeptWithoutSource()
    {
        var r = TeamSection.Parse(Section([Claim("http", url: "http://a.example/page"), Claim("قصير", quote: "three words only")]))!;

        Assert.Equal(2, r.Options.Count);
        Assert.All(r.Options, o => Assert.Empty(o.Sources));
    }

    [Fact]
    public void Parse_MoreThan12Claims_Cut()
    {
        var r = TeamSection.Parse(Section([.. Enumerable.Range(1, 8).Select(i => Claim("أ" + i))], [.. Enumerable.Range(1, 7).Select(i => Claim("ب" + i))]))!;

        Assert.Equal(TeamSection.MaxClaims, r.Options.Count);
        Assert.Equal("P2C4", r.Options[^1].Id);
    }

    [Fact]
    public void Instructions_CarryOnlyTheStaffLine()
    {
        var three = StaffRegistry.Get(3)!;
        var two = StaffRegistry.Get(2)!;
        Assert.NotEqual(three.Line, two.Line);

        var text = TeamSection.Instructions(three);

        Assert.Contains(three.Line, text, StringComparison.Ordinal);
        Assert.DoesNotContain(two.Line, text, StringComparison.Ordinal);
        Assert.DoesNotContain(three.Name, text, StringComparison.Ordinal);
        Assert.Equal(text.Replace(three.Line, "", StringComparison.Ordinal), TeamSection.Instructions(two).Replace(two.Line, "", StringComparison.Ordinal));
        Assert.Contains("إذا ما لقيت شي متأكد منو، رجّع فقرات فاضية وقول ليش بـ gaps", text, StringComparison.Ordinal);
    }
}
