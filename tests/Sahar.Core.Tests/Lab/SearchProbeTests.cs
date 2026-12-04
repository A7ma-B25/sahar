using Sahar.Lab;

namespace Sahar.Core.Tests.Lab;

/// <summary>0.32.1 experiment 1: the pure parts of tools/lab/SearchProbe (linked in, the probe itself is Windows only). Synthetic pages only.</summary>
public class SearchProbeTests
{
    private static readonly IReadOnlyList<Question> All = ProbeParts.Questions(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "questions.json")));

    private const string HtmlPage = """
        <html><body><form id="search_form"></form>
        <div class="result results_links result--ad"><a rel="nofollow" class="result__a" href="https://duckduckgo.com/y.js?ad_domain=shop.example&amp;u3=x">Ad</a></div>
        <div class="result"><a rel="nofollow" class="result__a" href="//duckduckgo.com/l/?uddg=https%3A%2F%2Fone.example%2Fa%3Fx%3D1%26y%3D2&amp;rut=abc">One > two</a>
        <a class="result__snippet" href="//duckduckgo.com/l/?uddg=https%3A%2F%2Fsnippet.example%2F&amp;rut=abc">text</a></div>
        <div class="result"><a title="a > b" class="big result__a" href="//duckduckgo.com/l/?uddg=https%3A%2F%2Fone.example%2Fa%3Fx%3D1%26y%3D2">again</a></div>
        <div class="result"><a class='result__a' href='//duckduckgo.com/l/?uddg=https%3A%2F%2Far.example%2F%25D8%25AF'>Arabic</a></div>
        <div class="result"><a class="result__a" href="//duckduckgo.com/l/?uddg=https%3A%2F%2F192.168.1.1%2F">router</a></div>
        <div class="result"><a class="result__a" href="//duckduckgo.com/l/?uddg=https%3A%2F%2Fduckduckgo.com%2Fy.js%3Fad_domain%3Dx">wrapped ad</a></div>
        </body></html>
        """;

    private const string NormalPage = """
        <ol><li><article data-testid="ad"><a data-testid="result-title-a" href="https://duckduckgo.com/y.js?ad_domain=x">Ad</a></article></li>
        <li><article data-testid="result"><a href="https://two.example/">icon</a><a href="https://two.example/page?a=1&amp;b=2" data-testid="result-title-a" target="_self"><span>Two</span></a></article></li></ol>
        """;

    private static string Many(int n) => string.Concat(Enumerable.Range(1, n).Select(i => $"<a class=\"result__a\" href=\"//duckduckgo.com/l/?uddg=https%3A%2F%2Fs{i}.example%2F\">x</a>"));

    [Fact]
    public void Links_of_the_html_page_without_ads_repeats_or_private_hosts() =>
        Assert.Equal(["https://one.example/a?x=1&y=2", "https://ar.example/%D8%AF"], ProbeParts.Links(HtmlPage));

    [Fact]
    public void Links_of_the_normal_page() => Assert.Equal(["https://two.example/page?a=1&b=2"], ProbeParts.Links(NormalPage));

    [Fact]
    public void At_most_ten_links() => Assert.Equal(10, ProbeParts.Links(Many(14)).Count);

    [Theory]
    [InlineData("//duckduckgo.com/l/?uddg=https%3A%2F%2Fa.example%2Fx%3Fq%3D1&rut=9", "https://a.example/x?q=1")]
    [InlineData("/l/?kh=-1&uddg=https%3A%2F%2Fa.example%2F%25D8%25A8", "https://a.example/%D8%A8")]   // decoded once only
    [InlineData("https://a.example/direct", "https://a.example/direct")]
    [InlineData("http://a.example/", null)]
    [InlineData("//duckduckgo.com/l/?rut=9", null)]
    [InlineData("//duckduckgo.com/about", null)]
    [InlineData("//duckduckgo.com/l/?uddg=javascript%3Aalert(1)", null)]
    [InlineData("//duckduckgo.com/l/?uddg=https%3A%2F%2Fuser%40printer.local%2F", null)]
    [InlineData("//duckduckgo.com/l/?uddg=https%3A%2F%2F127.0.0.1%2F", null)]
    [InlineData("", null)]
    public void Decodes_the_redirect(string href, string? want) => Assert.Equal(want, ProbeParts.Decode(href));

    [Theory]
    [InlineData(0, "", "offline")]
    [InlineData(202, "<div></div>", "blocked")]
    [InlineData(403, "<div>no</div>", "blocked")]
    [InlineData(429, "<a class=\"result__a\" href=\"https://a.example/\">x</a>", "blocked")]
    [InlineData(200, "<p>something else</p>", "blocked")]   // zero links and no «no results» = not a real answer
    [InlineData(202, "<form id=\"challenge-form\"></form>", "captcha")]
    [InlineData(200, "<div class=\"anomaly-modal__title\">Select all squares</div>", "captcha")]
    [InlineData(200, "<div class=\"no-results\">No results.</div>", "none")]
    [InlineData(200, "<p data-testid=\"no-results-message\">x</p>", "none")]
    [InlineData(200, "<a class=\"result__a\" href=\"https://a.example/\">what is an anomaly-modal</a>", "ok")]
    public void Names_the_engine_status(int http, string html, string want) => Assert.Equal(want, ProbeParts.Status(http, html));

    [Fact]
    public void Picks_six_in_order_and_two_per_site() => Assert.Equal(
        ["https://a.example/1", "https://www.a.example/2", "https://b.example/", "https://c.example/", "https://d.example/", "https://e.example/"],
        ProbeParts.Pick(["https://a.example/1", "https://www.a.example/2", "https://a.example/3", "https://b.example/", "https://c.example/",
            "https://d.example/", "https://e.example/", "https://f.example/"]));

    [Fact]
    public void Useful_is_300_characters_and_two_topic_words()
    {
        var q = All.Single(x => x.Id == 15);
        var pad = new string('x', 300);
        Assert.Equal(6, ProbeParts.UsefulChars(" ab \n cd ef"));
        Assert.True(ProbeParts.Useful("Samsung Galaxy " + pad, q));
        Assert.False(ProbeParts.Useful("Samsung phone " + pad, q));
        Assert.False(ProbeParts.Useful("Samsung Galaxy", q));
    }

    [Fact]
    public void The_questions_are_20_neutral_ones()
    {
        Assert.Equal(20, All.Count);
        Assert.Equal(Enumerable.Range(1, 20), All.Select(q => q.Id));
        Assert.Equal(12, All.Count(q => q.Lang == "ar"));
        Assert.Equal(8, All.Count(q => q.Lang == "en"));
        Assert.All(All, q => Assert.InRange(q.Queries.Length, 1, 2));
        Assert.All(All, q => Assert.InRange(q.Topic.Length, 2, 9));
        // the check runs on folded text, so a pattern with an unfolded letter could never match
        Assert.All(All, q => Assert.DoesNotContain(q.Pattern, c => "أإآٱؤئةى".Contains(c)));
    }

    [Fact]
    public void Every_answer_check_takes_its_example_and_refuses_the_other() => Assert.All(All, q =>
    {
        Assert.True(ProbeParts.Answered(q.Yes, q), $"q{q.Id} yes");
        Assert.False(ProbeParts.Answered(q.No, q), $"q{q.Id} no");
    });

    [Fact]
    public void The_answer_must_be_near_the_thing_itself()
    {
        var q = All.Single(x => x.Id == 1);
        Assert.False(ProbeParts.Answered("iPhone 17 Pro Max " + new string('x', 400) + " AED 4,999", q));
        Assert.True(ProbeParts.Answered("iPhone 17 Pro Max " + new string('x', 400) + " 17 Pro Max AED 4,999", q));
    }

    private static Row R(int q, string status, int answered, long ms, string lang = "ar") =>
        new(q, lang, "price", status, 200, 1, 10, 6, 5, 0, 0, 3, answered, ms / 2, ms - ms / 2, ms + 50);

    [Fact]
    public void Counts_and_passes_at_the_exact_edge()
    {
        var s = ProbeParts.Count([.. Enumerable.Range(1, 20).Select(i => R(i, "ok", i <= 16 ? 1 : 0, 12000, i <= 12 ? "ar" : "en"))], 20);
        Assert.Equal((20, 16, 12, 4, 12000L, true), (s.Asked, s.Answered, s.AnsweredAr, s.AnsweredEn, s.MedianMs, s.Pass));
        Assert.Equal(20, s.Status["ok"]);
    }

    [Fact]
    public void Fails_on_15_answers_on_slow_searches_and_on_a_run_that_stopped()
    {
        Assert.False(ProbeParts.Count([.. Enumerable.Range(1, 20).Select(i => R(i, "ok", i <= 15 ? 1 : 0, 5000))], 20).Pass);
        Assert.False(ProbeParts.Count([.. Enumerable.Range(1, 20).Select(i => R(i, "ok", 1, 12001))], 20).Pass);
        Assert.False(ProbeParts.Count([.. Enumerable.Range(1, 18).Select(i => R(i, "ok", 1, 5000))], 20).Pass);
        Assert.False(ProbeParts.Count([], 20).Pass);
    }

    [Fact]
    public void A_fast_block_does_not_make_the_median_look_good()
    {
        Row[] rows = [R(1, "blocked", 0, 8), R(2, "blocked", 0, 8), R(3, "captcha", 0, 8), R(4, "ok", 1, 9000), R(5, "ok", 1, 14000)];
        var s = ProbeParts.Count(rows, 20);
        Assert.Equal(11500, s.MedianMs);
        Assert.Equal((2, 1, 2), (s.Status["blocked"], s.Status["captcha"], s.Status["ok"]));
    }
}
