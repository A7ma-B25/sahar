using Sahar.Core.Jobs;

namespace Sahar.Core.Tests.Jobs;

public class ResearchReportTests
{
    private const string Q = "this quote has exactly six words";

    private static string Opt(string id, string url = "https://a.example/x", string quote = Q) =>
        $$"""{ "id": "{{id}}", "title": "t{{id}}", "summary": "s", "pros": ["p"], "cons": ["c"], "sources": [ { "url": "{{url}}", "quote": "{{quote}}" } ] }""";

    private static string Report(string options, string rec = """{ "option": "A", "why": "w" }""") =>
        $$"""{ "options": [ {{options}} ], "recommendation": {{rec}}, "gaps": ["g"] }""";

    [Fact]
    public void Parse_Fenced()
    {
        var r = ResearchReport.Parse("هاد التقرير:\n```json\n" + Report(Opt("A")) + "\n```\nخلص");
        Assert.NotNull(r);
        Assert.Single(r!.Options);
        Assert.Equal("A", r.RecommendOption);
        Assert.Equal("w", r.RecommendWhy);
        Assert.Equal(["g"], r.Gaps);
        Assert.Equal(Q, r.Options[0].Sources[0].Quote);
    }

    [Fact]
    public void Parse_FourOptions_KeepsThree()
    {
        var r = ResearchReport.Parse(Report(string.Join(",", new[] { Opt("A"), Opt("B"), Opt("C"), Opt("D") })));
        Assert.Equal(["A", "B", "C"], r!.Options.Select(o => o.Id));
    }

    [Fact]
    public void Parse_HttpSource_Dropped()
    {
        var r = ResearchReport.Parse(Report(Opt("A", url: "http://a.example/x")));
        Assert.NotNull(r);
        Assert.Empty(r!.Options[0].Sources);
    }

    [Fact]
    public void Parse_ShortQuote_Dropped()
    {
        var r = ResearchReport.Parse(Report(Opt("A", quote: "only five words in here")));
        Assert.Empty(r!.Options[0].Sources);
        var long301 = string.Join(" ", Enumerable.Repeat("word", 60)) + "xxxxxx"; // 60*4+59+6 = 305
        var r2 = ResearchReport.Parse(Report(Opt("A", quote: long301)));
        Assert.Empty(r2!.Options[0].Sources);
    }

    [Fact]
    public void Parse_RecommendsMissing_Nulled()
    {
        var r = ResearchReport.Parse(Report(Opt("A"), """{ "option": "Z", "why": "w" }"""));
        Assert.Null(r!.RecommendOption);
        Assert.Null(r.RecommendWhy);
    }

    [Fact]
    public void Parse_Garbage_Null()
    {
        Assert.Null(ResearchReport.Parse("not json at all"));
        Assert.Null(ResearchReport.Parse("{ \"options\": [] }"));
        Assert.Null(ResearchReport.Parse(""));
    }

    [Fact]
    public void Instructions_NameTheRules()
    {
        Assert.Contains("web_search", ResearchReport.Instructions);
        Assert.Contains("web_extract", ResearchReport.Instructions);
        Assert.Contains("recommendation", ResearchReport.Instructions);
        Assert.Contains("3", ResearchReport.Instructions);
    }
}
