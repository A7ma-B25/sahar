using Sahar.Core.Jobs;
using Sahar.Core.Mind.Bench;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Teams;

namespace Sahar.Core.Tests.Teams;

/// <summary>2د spec §2 / §4.3 step 5: the leader writes only from checked material; the engine places every <c>[n]</c>.</summary>
public sealed class TeamComposeTests
{
    private const string Question = "شو أحسن لابتوب للدراسة؟";
    private const string QA = "هاد اقتباس حرفي طويل من الصفحة الأولى تماماً", QB = "وهاد اقتباس تاني طويل من الصفحة التانية كمان";
    private const string QC = "اقتباس تالت طويل من صفحة تالتة بالموقع نفسو";
    private const string UA = "https://a.example/x", UB = "https://b.example/y", UC = "https://c.example/z";

    private static TeamSectionIn Part(int staff, params (string Text, string Url, string Quote, SourceCheck Check)[] claims) =>
        Titled(staff, "عنوان القسم", claims);

    private static TeamSectionIn Titled(int staff, string title, params (string Text, string Url, string Quote, SourceCheck Check)[] claims)
    {
        var options = claims.Select((c, i) => new VerifiedOption(
            new ReportOption($"P1C{i + 1}", title, c.Text, [], [], [new ReportSource(c.Url, c.Quote)]),
            [c.Check], c.Check == SourceCheck.Verified)).ToList();
        return new TeamSectionIn(staff, "سؤال صغير", new VerifiedReport(options, null, null, []), null);
    }

    private static TeamSectionIn Failed(int staff) => new(staff, "سؤال صغير", null, "failed");

    private static string S(string text, params string[] from) =>
        $"{{\"text\":\"{text}\",\"from\":[{string.Join(",", from.Select(f => $"\"{f}\""))}]}}";

    private static string Reply(string summary, string sections, string conclusion = "{\"text\":\"\",\"from\":[]}", string missing = "") =>
        $"{{\"summary\":[{summary}],\"sections\":[{sections}],\"conclusion\":{conclusion},\"missing\":[{missing}]}}";

    private static string Sec(int part, string intro, params string[] sentences) =>
        $"{{\"part\":{part},\"intro\":\"{intro}\",\"sentences\":[{string.Join(",", sentences)}]}}";

    [Fact]
    public void Compose_CitesOnlyVerified()
    {
        IReadOnlyList<TeamSectionIn> parts = [Part(2, ("ادعاء مفحوص", UA, QA, SourceCheck.Verified), ("ادعاء ما انفحص", UB, QB, SourceCheck.NotFound))];
        var prompt = string.Join("\n", TeamCompose.Prompt(Question, parts).Select(m => m.Content));
        Assert.Contains("ادعاء مفحوص", prompt);
        Assert.DoesNotContain("ادعاء ما انفحص", prompt);
        Assert.Contains("1-1", prompt);

        var r = TeamCompose.Parse(Reply(S("ملخص بسيط"), Sec(1, "", S("جملة مفحوصة", "1-1"), S("جملة من شي ما انفحص", "1-2"))), parts)!;
        var sec = Assert.Single(r.Sections);
        var sentence = Assert.Single(sec.Sentences);
        Assert.Equal("جملة مفحوصة", sentence.Text);
        Assert.Equal([1], sentence.Cites);
        Assert.Equal([new TeamSourceOut(1, UA, QA)], r.Sources);
        Assert.Equal([new TeamUnchecked(UB, SourceCheck.NotFound)], r.Unchecked);
        Assert.True(r.Composed);
    }

    [Fact]
    public void Compose_UnknownRef_Dropped()
    {
        IReadOnlyList<TeamSectionIn> parts = [Part(2, ("ادعاء مفحوص", UA, QA, SourceCheck.Verified))];
        var r = TeamCompose.Parse(Reply(S("ملخص بسيط", "9-9"), Sec(1, "", S("جملة مخترعة", "9-9"), S("جملة صح", "1-1"))), parts)!;
        Assert.Equal(["جملة صح"], r.Sections[0].Sentences.Select(s => s.Text));
        Assert.Single(r.Sources);
        Assert.Empty(r.Summary[0].Cites);   // a summary line with only an unknown ref carries no number
    }

    [Fact]
    public void Compose_LeaderTypedNumber_StrippedFromCitedText()
    {
        IReadOnlyList<TeamSectionIn> parts = [Part(2, ("ادعاء مفحوص", UA, QA, SourceCheck.Verified))];
        var r = TeamCompose.Parse(Reply(S("ملخص بسيط") + "," + S("ملخص تاني [7]"), Sec(1, "", S("جملة صح [5]", "1-1"))), parts)!;
        Assert.Equal(["ملخص بسيط", "ملخص تاني"], r.Summary.Select(s => s.Text));
        Assert.All(r.Summary, s => Assert.Empty(s.Cites));   // a number the leader typed is never a cite
        Assert.Equal("جملة صح", r.Sections[0].Sentences[0].Text);
        Assert.Equal([1], r.Sections[0].Sentences[0].Cites);
    }

    [Fact]
    public void Compose_NumbersFollowPartOrder_Deduped()
    {
        IReadOnlyList<TeamSectionIn> parts =
        [
            Part(2, ("أ", UA, QA, SourceCheck.Verified), ("ب", UB, QB, SourceCheck.Verified)),
            Part(3, ("أ تاني", UA, QA, SourceCheck.Verified), ("ج", UC, QC, SourceCheck.Verified)),
        ];
        var r = TeamCompose.Parse(Reply(S("ملخص بسيط"), Sec(2, "", S("من أ", "2-1"), S("من ج", "2-2"))), parts)!;
        Assert.Equal([new TeamSourceOut(1, UA, QA), new TeamSourceOut(2, UB, QB), new TeamSourceOut(3, UC, QC)], r.Sources);
        var part2 = r.Sections.Single(s => s.Staff == 3);
        Assert.Equal([1], part2.Sentences[0].Cites);
        Assert.Equal([3], part2.Sentences[1].Cites);
    }

    [Fact]
    public void Compose_SectionsFollowPlanOrder()
    {
        IReadOnlyList<TeamSectionIn> parts = [Part(5, ("أ", UA, QA, SourceCheck.Verified)), Part(3, ("ب", UB, QB, SourceCheck.Verified))];
        var r = TeamCompose.Parse(Reply(S("ملخص بسيط"), Sec(2, "", S("تانية", "2-1")) + "," + Sec(1, "", S("أولى", "1-1"))), parts)!;
        Assert.Equal([5, 3], r.Sections.Select(s => s.Staff));
        Assert.Equal("أولى", r.Sections[0].Sentences[0].Text);
    }

    [Fact]
    public void Compose_PartTheLeaderSkipped_KeepsItsCheckedClaims()
    {
        IReadOnlyList<TeamSectionIn> parts = [Part(5, ("أ", UA, QA, SourceCheck.Verified)), Part(3, ("ب", UB, QB, SourceCheck.Verified))];
        var r = TeamCompose.Parse(Reply(S("ملخص بسيط"), Sec(1, "", S("أولى", "1-1"))), parts)!;
        Assert.Equal([5, 3], r.Sections.Select(s => s.Staff));
        Assert.Equal("ب", r.Sections[1].Sentences[0].Text);
        Assert.Equal([2], r.Sections[1].Sentences[0].Cites);
    }

    [Fact]
    public void Compose_UncitedDigitOrLatin_Dropped()
    {
        IReadOnlyList<TeamSectionIn> parts = [Part(2, ("ادعاء", UA, QA, SourceCheck.Verified))];
        var reply = Reply(
            S("GPU سريع") + "," + S("المؤرّخ بيقول") + "," + S("صار في ٢٠٢٤") + "," + S("في 2024 صار هيك", "1-1"),
            Sec(1, "في 2024 صار…", S("جملة", "1-1")),
            S("الخلاصة إنو RAM أهم"),
            "\"ناقص 3 أسئلة\",\"ناقص شغلة\"");
        var r = TeamCompose.Parse(reply, parts)!;
        Assert.Equal(["المؤرّخ بيقول", "في 2024 صار هيك"], r.Summary.Select(s => s.Text));
        Assert.Equal([1], r.Summary[1].Cites);
        Assert.Null(r.Sections[0].Intro);
        Assert.Null(r.Conclusion);
        Assert.Equal(["ناقص شغلة"], r.Missing);
    }

    [Fact]
    public void Compose_CitedConclusion_Kept()
    {
        IReadOnlyList<TeamSectionIn> parts = [Part(2, ("ادعاء", UA, QA, SourceCheck.Verified))];
        var r = TeamCompose.Parse(Reply(S("ملخص"), Sec(1, "بداية", S("جملة", "1-1")), S("الخلاصة إنو RAM أهم", "1-1")), parts)!;
        Assert.Equal("الخلاصة إنو RAM أهم", r.Conclusion!.Text);
        Assert.Equal([1], r.Conclusion.Cites);
        Assert.Equal("بداية", r.Sections[0].Intro);
    }

    [Fact]
    public void Compose_TitleWithDigitOrLatin_Untitled()
    {
        IReadOnlyList<TeamSectionIn> parts = [Titled(2, "نماذج GPU", ("أ", UA, QA, SourceCheck.Verified)), Titled(3, "سنة ٢٠٢٤", ("ب", UB, QB, SourceCheck.Verified))];
        Assert.Equal([TeamCompose.Untitled, TeamCompose.Untitled], TeamCompose.Fallback(parts).Sections.Select(s => s.Title));
    }

    [Fact]
    public void Compose_SummaryKeptToSix()
    {
        IReadOnlyList<TeamSectionIn> parts = [Part(2, ("ادعاء", UA, QA, SourceCheck.Verified))];
        var lines = string.Join(",", Enumerable.Range(0, 8).Select(_ => S("سطر ملخص")));
        Assert.Equal(6, TeamCompose.Parse(Reply(lines, Sec(1, "", S("جملة", "1-1"))), parts)!.Summary.Count);
    }

    [Fact]
    public void Compose_PartWithNoVerified_MissingLineNoCite()
    {
        IReadOnlyList<TeamSectionIn> parts = [Part(2, ("أ", UA, QA, SourceCheck.Verified)), Part(3, ("ب", UB, QB, SourceCheck.NotFound)), Failed(4)];
        var r = TeamCompose.Parse(Reply(S("ملخص بسيط"), Sec(1, "", S("أولى", "1-1")) + "," + Sec(2, "", S("تانية", "2-1"))), parts)!;
        Assert.Equal([2], r.Sections.Select(s => s.Staff));
        Assert.Equal([ToolTemplates.MissingLine, ToolTemplates.MissingLine], r.Missing);
        Assert.Equal([new TeamUnchecked(UB, SourceCheck.NotFound)], r.Unchecked);
        Assert.Single(r.Sources);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("مو JSON")]
    [InlineData("{\"summary\":[],\"sections\":[]}")]
    [InlineData("{\"summary\":[{\"text\":\"GPU\",\"from\":[]}],\"sections\":[]}")]
    [InlineData("{\"sections\":[]}")]
    [InlineData("[1,2]")]
    public void Compose_BadReply_Null(string? reply) =>
        Assert.Null(TeamCompose.Parse(reply, [Part(2, ("ادعاء", UA, QA, SourceCheck.Verified))]));

    [Fact]
    public void Fallback_NoIntro_SummaryIsNoSummary()
    {
        IReadOnlyList<TeamSectionIn> parts = [Part(2, ("أ في 2024", UA, QA, SourceCheck.Verified), ("ما انفحص", UB, QB, SourceCheck.Unreachable)), Failed(3)];
        var r = TeamCompose.Fallback(parts);
        Assert.False(r.Composed);
        Assert.Equal([TeamCompose.NoSummary], r.Summary.Select(x => x.Text));
        Assert.Empty(r.Summary[0].Cites);
        Assert.Null(r.Conclusion);
        var sec = Assert.Single(r.Sections);
        Assert.Null(sec.Intro);
        Assert.Equal("عنوان القسم", sec.Title);
        var s = Assert.Single(sec.Sentences);
        Assert.Equal("أ في 2024", s.Text);
        Assert.Equal([1], s.Cites);
        Assert.Equal([ToolTemplates.MissingLine], r.Missing);
        Assert.Equal([new TeamUnchecked(UB, SourceCheck.Unreachable)], r.Unchecked);
    }

    [Fact]
    public void Nothing_SummaryIsNothingFound_NoSources()
    {
        var r = TeamCompose.Nothing([Failed(2), Part(3, ("ب", UB, QB, SourceCheck.NotFound))]);
        Assert.Empty(r.Sections);
        Assert.Empty(r.Sources);
        Assert.Equal([ToolTemplates.NothingFound], r.Summary.Select(x => x.Text));
        Assert.Empty(r.Summary[0].Cites);
        Assert.Equal([ToolTemplates.MissingLine, ToolTemplates.MissingLine], r.Missing);
        Assert.False(r.Composed);
    }

    [Fact]
    public void Lines_AreSyrian()
    {
        Assert.Equal("ما لقيت شي متأكدة منو عن هالسؤال.", ToolTemplates.NothingFound);
        Assert.Equal("ما لقينا شي متأكدين منو لواحد من الأسئلة.", ToolTemplates.MissingLine);
        Assert.True(DialectScore.Pass(ToolTemplates.NothingFound));
        Assert.True(DialectScore.Pass(ToolTemplates.MissingLine));
    }

    [Theory]
    [InlineData("في 2024 صار", true)]
    [InlineData("صار في ٢٠٢٤", true)]
    [InlineData("GPU سريع", true)]
    [InlineData("المؤرّخ بيقول", false)]
    [InlineData("", false)]
    [InlineData("الحاسوب أسرع¹", true)]
    [InlineData("［3］", true)]
    [InlineData("Ｇpu", true)]
    [InlineData("ＧＰＵ", true)]
    [InlineData("［３］", true)]
    [InlineData("سرعة ٣ أضعاف", true)]
    public void NeedsCite(string text, bool needs) => Assert.Equal(needs, TeamText.NeedsCite(text));

    [Theory]
    [InlineData("جملة ［3］ صح", "جملة صح")]
    [InlineData("جملة ［３］ صح", "جملة صح")]
    [InlineData("جملة [٣، ٤] صح", "جملة صح")]
    [InlineData("جملة [⁷] صح", "جملة صح")]
    public void Plain_StripsTypedCites(string text, string plain) => Assert.Equal(plain, TeamText.Plain(text));

    [Fact]
    public void Compose_UncitedSuperscriptOrFullwidth_Dropped()
    {
        IReadOnlyList<TeamSectionIn> parts = [Part(2, ("ادعاء", UA, QA, SourceCheck.Verified))];
        var r = TeamCompose.Parse(Reply(S("الحاسوب أسرع¹") + "," + S("Ｇpu سريع") + "," + S("المؤرّخ بيقول ［3］"), Sec(1, "", S("جملة", "1-1"))), parts)!;
        Assert.Equal(["المؤرّخ بيقول"], r.Summary.Select(s => s.Text));
        Assert.Empty(r.Summary[0].Cites);
    }
}
