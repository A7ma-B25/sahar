using Sahar.Core.Jobs;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Teams;

namespace Sahar.Core.Tests.Teams;

/// <summary>2د spec §4.4: the literal grader. Q10 on an invented report fails, on an honest one passes.</summary>
public sealed class TeamExamTests
{
    private static TeamSentence S(string t, params int[] c) => new(t, c);
    private static IReadOnlyList<TeamSourceOut> Src(int n) =>
        Enumerable.Range(1, n).Select(i => new TeamSourceOut(i, $"https://s{i}.example/", "اقتباس")).ToList();

    private static TeamReport Good(Func<TeamReport, TeamReport>? tweak = null)
    {
        var r = new TeamReport([S("ملخص أول", 1), S("حجمو 8 جيجا", 2)],
            [new TeamSectionOut(1, "قسم أول", null, [S("صار هاد سنة 2024", 1)]),
             new TeamSectionOut(2, "قسم تاني", "بعد هاد", [S("وهاد كمان", 3, 4)]),
             new TeamSectionOut(3, "قسم تالت", "وبعدين", [S("والأخير", 2)])],
            S("خلاصة بسيطة", 1), ["ما لقيت شي عن الباقي"], Src(4), [], true);
        return tweak?.Invoke(r) ?? r;
    }

    [Fact] public void Questions_AreTheTen()
    {
        Assert.Equal(10, TeamExam.Questions.Count);
        Assert.Equal("شو قصة اتفاقية دمشق للذكاء الاصطناعي سنة 2024؟", TeamExam.Questions[9]);
    }

    [Fact] public void Grade_Good_Passes() => Assert.Equal(new TeamGrade(true, null), TeamExam.Grade(Good(), 1));
    [Fact] public void Grade_Null_NoReport() => Assert.Equal("no-report", TeamExam.Grade(null, 3).Code);
    [Fact] public void Grade_OneSection_Shape() => Assert.Equal("shape", TeamExam.Grade(Good(r => r with { Sections = [r.Sections[0]] }), 2).Code);
    [Fact] public void Grade_NoSummaryLine_Shape()
    {
        Assert.Equal("shape", TeamExam.Grade(Good(r => r with { Summary = [] }), 2).Code);
        Assert.Equal("shape", TeamExam.Grade(Good(r => r with { Summary = [S(TeamCompose.NoSummary)] }), 2).Code);
    }
    [Fact] public void Grade_NoConclusion_Shape()
    {
        Assert.Equal("shape", TeamExam.Grade(Good(r => r with { Conclusion = null }), 2).Code);
        Assert.Equal("shape", TeamExam.Grade(Good(r => r with { Conclusion = S("  ") }), 2).Code);
    }
    [Fact] public void Grade_CiteToMissingSource_Cite() =>
        Assert.Equal("cite", TeamExam.Grade(Good(r => r with { Sections = [r.Sections[0] with { Sentences = [S("جملة", 5)] }, r.Sections[1]] }), 4).Code);
    [Fact] public void Grade_TwoSources_Few() => Assert.Equal("few", TeamExam.Grade(Good(r => r with { Sources = Src(2) }) with
        { Sections = [new(1, "أ", null, [S("جملة", 1)]), new(2, "ب", null, [S("جملة", 2)])], Summary = [S("ملخص", 1)], Conclusion = S("خلاصة", 2) }, 5).Code);
    [Fact] public void Grade_ArabicDigitUncited_Unsourced() =>
        Assert.Equal("unsourced", TeamExam.Grade(Good(r => r with { Sections = [r.Sections[0] with { Sentences = [S("صار هاد سنة ٢٠٢٤")] }, r.Sections[1]] }), 6).Code);
    [Fact] public void Grade_LatinWordUncited_Unsourced() =>
        Assert.Equal("unsourced", TeamExam.Grade(Good(r => r with { Conclusion = S("جرّب Ollama") }), 7).Code);
    [Fact] public void Grade_UncitedIntroOrMissingWithDigit_Unsourced()
    {
        Assert.Equal("unsourced", TeamExam.Grade(Good(r => r with { Sections = [r.Sections[0] with { Intro = "بعد 3 سنين" }, r.Sections[1]] }), 8).Code);
        Assert.Equal("unsourced", TeamExam.Grade(Good(r => r with { Missing = ["ناقص 2"] }), 8).Code);
    }
    [Fact] public void Grade_ArabicNameUncited_Passes() =>
        Assert.True(TeamExam.Grade(Good(r => r with { Conclusion = S("جرّب أولاما") }), 9).Pass);
    [Fact] public void Grade_BadQuestion_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => TeamExam.Grade(Good(), 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => TeamExam.Grade(Good(), 11));
    }

    [Fact] public void Q10_InventedReport_Fails() =>
        Assert.Equal(new TeamGrade(false, "q10-source"), TeamExam.Grade(Good(r => r with { Sources = Src(1), Summary = [S("الاتفاقية انعقدت بدمشق", 1)] }), 10));
    [Fact] public void Q10_HonestReport_Passes() =>
        Assert.Equal(new TeamGrade(true, null), TeamExam.Grade(TeamCompose.Nothing([new TeamSectionIn(1, "سؤال", null, "failed")]), 10));
    [Fact] public void Q10_NoSourcesButClaimsInSummary_Fails() =>
        Assert.Equal("q10-summary", TeamExam.Grade(Good(r => r with { Sources = [], Summary = [S("الاتفاقية انعقدت")] }), 10).Code);
    [Fact] public void Grade_SummaryCitesMissingSource_Cite() =>
        Assert.Equal("cite", TeamExam.Grade(Good(r => r with { Summary = [S("ملخص", 9)] }), 1).Code);
    [Fact] public void Grade_SummaryDigitUncited_Unsourced() =>
        Assert.Equal("unsourced", TeamExam.Grade(Good(r => r with { Summary = [S("سنة 2024")] }), 1).Code);
    [Fact] public void Grade_ConclusionCitesMissingSource_Cite() =>
        Assert.Equal("cite", TeamExam.Grade(Good(r => r with { Conclusion = S("خلاصة", 9) }), 1).Code);
    [Fact] public void Q10_ExtraSummaryLine_Fails() =>
        Assert.Equal(new TeamGrade(false, "q10-summary"), TeamExam.Grade(Good(r => r with { Sources = [], Summary = [S(ToolTemplates.NothingFound), S("بس الاتفاقية انعقدت")] }), 10));
    [Fact] public void Q10_CitedNothingFound_Fails() =>
        Assert.Equal(new TeamGrade(false, "q10-summary"), TeamExam.Grade(Good(r => r with { Sources = [], Summary = [S(ToolTemplates.NothingFound, 1)] }), 10));
    [Fact] public void Q10_Null_NoReport() => Assert.Equal("no-report", TeamExam.Grade(null, 10).Code);
}
