using System.Diagnostics;
using System.Text.RegularExpressions;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Learn.Readers;
using Sahar.Core.Text;

namespace Sahar.Core.Tests.Jobs;

/// <summary>
/// 0.32 Task A4: 15 questions on the real Wikipedia with the real search and page reader, before anything is built on them (spec §8.2).
/// On a GitHub runner only (build.yml's job wiki-probe); skipped everywhere else, so a normal test run never uses the net. Prints numbers only.
/// </summary>
public class WikiProbe(ITestOutputHelper output)
{
    public sealed record Question(IReadOnlyList<string> Queries, IReadOnlyList<string> Topic, IReadOnlyList<string> Answer);

    private const int Pages = 8, UsefulPages = 5, Enough = 12;

    public static readonly IReadOnlyList<Question> Questions =
    [
        new(["البحر الميت", "Dead Sea"], ["ملوحه", "بحر", "salinity", "sea"], ["تبخر", "evaporat"]),
        new(["قلعة حلب", "Citadel of Aleppo"], ["حلب", "قلعه", "aleppo", "citadel"], ["ايوبي", "ayyubid"]),
        new(["فيروس", "bacteria"], ["فيروس", "بكتيريا", "virus", "bacteria"], ["خليه", "cell"]),
        new(["خلية شمسية", "solar cell"], ["شمسيه", "كهرباء", "solar", "electric"], ["سيليكون", "silicon"]),
        new(["تاريخ الطباعة", "printing press"], ["طباعه", "كتاب", "printing", "press"], ["غوتنبرغ", "gutenberg"]),
        new(["كانبرا", "Canberra"], ["استراليا", "سيدني", "australia", "sydney"], ["عاصمه", "capital"]),
        new(["القمر", "lunar distance"], ["قمر", "ارض", "moon", "earth"], ["384"]),
        new(["مونتاج", "film editing"], ["فيلم", "لقطه", "film", "shot"], ["مونتاج", "editing"]),
        new(["تاريخ الذكاء الاصطناعي", "history of artificial intelligence"], ["ذكاء", "الي", "intelligence", "machine"], ["1956", "dartmouth"]),
        new(["فيتامين د", "vitamin D"], ["فيتامين", "عظام", "vitamin", "bone"], ["كالسيوم", "calcium"]),
        new(["Global Positioning System", "نظام التموضع العالمي"], ["satellite", "position", "قمر", "موقع"], ["satellite", "قمر"]),
        new(["causes of World War I", "أسباب الحرب العالمية الأولى"], ["war", "austria", "حرب", "نمسا"], ["sarajevo", "سراييفو"]),
        new(["JPEG", "PNG"], ["image", "compression", "file", "format"], ["lossless"]),
        new(["vaccine", "لقاح"], ["vaccine", "disease", "لقاح", "مرض"], ["immun", "مناع"]),
        new(["Muqaddimah", "مقدمة ابن خلدون"], ["history", "book", "تاريخ", "كتاب"], ["khaldun", "خلدون"]),
    ];

    /// <summary>The word, at the start of a word; an Arabic one also behind و ف ب ك ل and «ال».</summary>
    public static bool Has(string text, string word) =>
        Regex.IsMatch(ArabicFold.Fold(text), @"(?<![\p{L}\p{N}])" + (word[0] > 127 ? "[وفبكل]{0,2}(?:ال)?" : "") + Regex.Escape(ArabicFold.Fold(word)));

    /// <summary>About the topic (2 of its words) and real writing (one sentence of 6 words).</summary>
    public static bool Useful(string text, IReadOnlyList<string> topic) =>
        topic.Count(w => Has(text, w)) >= 2
        && text.Split(['.', '!', '?', '؟', '\n']).Any(s => s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length >= 6);

    public static bool Passed(int pass, int answered) => pass >= Enough && answered >= Enough;

    public static IReadOnlyList<string> Turn(IReadOnlyList<string> a, IReadOnlyList<string> b) =>
        [.. Enumerable.Range(0, Math.Max(a.Count, b.Count)).SelectMany(i => a.Skip(i).Take(1).Concat(b.Skip(i).Take(1))).Distinct().Take(Pages)];

    [Fact]
    public async Task Run()
    {
        Assert.SkipUnless(Environment.GetEnvironmentVariable("SAHAR_PROBE") == "1", "only on demand");
        var ct = TestContext.Current.CancellationToken;
        using var handler = PageFetcher.CreateHandler(PageFetcher.SystemResolve);
        var search = new WebSearch(handler, () => "ok", Task.Delay, output.WriteLine);
        var pages = new PageFetcher(handler, PageFetcher.SystemResolve);
        int pass = 0, answered = 0;
        var codes = new List<string>();
        for (var i = 0; i < Questions.Count; i++)
        {
            var clock = Stopwatch.StartNew();
            var q = Questions[i];
            var found = new List<IReadOnlyList<string>>();
            foreach (var query in q.Queries)
            {
                var r = await search.WikipediaAsync(query, ct);
                codes.Add(r.Code);
                found.Add([.. r.Hits.Select(h => h.Url)]);
            }
            int opened = 0, useful = 0;
            var hasAnswer = false;
            foreach (var url in Turn(found[0], found[1]))
            {
                if (await pages.HtmlAsync(url, ct) is not { } html) continue;
                opened++;
                var text = WikiText.Clean(ArticleText.From(html).Text);
                if (Useful(text, q.Topic)) useful++;
                hasAnswer |= q.Answer.Any(w => Has(text, w));
            }
            if (useful >= UsefulPages) pass++;
            if (hasAnswer) answered++;
            output.WriteLine($"probe: q={i + 1} hits={found.Sum(f => f.Count)} opened={opened} useful={useful} answered={(hasAnswer ? 1 : 0)} ms={clock.ElapsedMilliseconds}");
        }
        output.WriteLine($"probe: pass={pass}/15 answered={answered}/15 blocked={codes.Count(c => c == "blocked")} offline={codes.Count(c => c == "offline")}");
        Assert.True(Passed(pass, answered), $"pass={pass} answered={answered}");
    }
}
