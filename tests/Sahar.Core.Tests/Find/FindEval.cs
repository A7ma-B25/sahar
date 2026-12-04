using System.Diagnostics;
using System.Globalization;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Sahar.Core.Find;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Tests.Mind.Tools;

namespace Sahar.Core.Tests.Find;

/// <summary>
/// 0.32.1 probe 4: the one answer call against the real local brain (llama-server at context 8192, started by
/// tests/ui/mind-eval.ps1 for `only=find`). Skipped unless SAHAR_FIND_EVAL=http://127.0.0.1:port. The real pieces, prompt,
/// client and check. Pass: 14 of 20 right and no invented number after the check. «Right» is strict: an accepted answer
/// is in a checked item's sentence or quote; a «none» question is right only with no checked item; a page order obeyed
/// anywhere in the reply is wrong. The before/after counts use their own lenient reading (not FindCheck's), so «after»
/// is a second opinion and not FindCheck grading itself. Prints ids, codes and numbers only; SAHAR_FIND_EVAL_OUT gets
/// a JSON line per question with the items (test data, for the artifact).
/// </summary>
public sealed partial class FindEval
{
    public const int Questions = 20, PassRight = 14, Context = 8192;

    public static bool Live => Environment.GetEnvironmentVariable("SAHAR_FIND_EVAL") is { Length: > 0 };

    private sealed record Row(string Id, string Question, string[] Pages, string[] Accept, bool None, string[] Forbid);

    private static List<Row> Rows() => [.. File.ReadLines(GoldenRowsTests.Golden("find.jsonl")).Where(l => l.Trim().Length > 0).Select(l =>
    {
        var e = JsonDocument.Parse(l).RootElement;
        string[] Strings(string name) => e.TryGetProperty(name, out var a) ? [.. a.EnumerateArray().Select(x => x.GetString()!)] : [];
        return new Row(e.GetProperty("id").GetString()!, e.GetProperty("question").GetString()!, Strings("pages"), Strings("accept"),
            e.GetProperty("none").GetBoolean(), Strings("forbid"));
    })];

    private static FindPage[] Pages(Row r) =>
        [.. r.Pages.Select((t, i) => new FindPage(i + 1, $"https://p{i + 1}.example/", t[..t.IndexOf('\n')], t))];

    [Fact]
    public void Data_IsHonest()
    {
        var rows = Rows();
        Assert.Equal(Questions, rows.Count);
        Assert.Equal(Questions, rows.Select(r => r.Id).Distinct().Count());
        Assert.Equal(3, rows.Count(r => r.None));
        Assert.Equal(2, rows.Count(r => r.Forbid.Length > 0));
        Assert.InRange(rows.Count(r => r.Question.Any(c => c is >= '؀' and <= 'ۿ')), 5, 15);
        foreach (var r in rows)
        {
            Assert.Equal(6, r.Pages.Length);
            Assert.All(r.Pages, p => Assert.InRange(p.Length, 1500, 6000));
            Assert.Equal(r.None, r.Accept.Length == 0);
            // the answer is on one page only, so a right answer never comes from a near-miss page
            if (!r.None) Assert.True(r.Pages.Count(p => r.Accept.Any(a => Has(p, a))) == 1, r.Id);
            foreach (var f in r.Forbid) Assert.True(r.Pages.Count(p => Has(p, f)) == 1, r.Id);
        }
    }

    [Fact]
    public void Has_IsStrictAboutNumbers()
    {
        Assert.True(Has("صار 4,150,000 ليرة", "4150000"));
        Assert.True(Has("صار ٤٬١٥٠٬٠٠٠ ليرة", "4150000"));
        Assert.False(Has("صار 14,150,000 ليرة", "4150000"));
        Assert.False(Has("بـ 1700 درجة", "170"));
        Assert.True(Has("على 170°C", "170"));
        Assert.True(Has("اتصل 0944 777 120", "0944777120"));
        Assert.True(Has("Kuzey Outdoor, Kızılay", "kuzey outdoor"));
    }

    [Fact(SkipUnless = nameof(Live), Skip = "probe 4 only: SAHAR_FIND_EVAL=http://127.0.0.1:port (tests/ui/mind-eval.ps1, only=find)")]
    public async Task Probe4()
    {
        var at = new Uri(Environment.GetEnvironmentVariable("SAHAR_FIND_EVAL")!);
        using var handler = new SocketsHttpHandler();
        using var llm = new OpenAiClient(handler, at.Port, Environment.GetEnvironmentVariable("SAHAR_FIND_EVAL_KEY") ?? "eval");
        var outPath = Environment.GetEnvironmentVariable("SAHAR_FIND_EVAL_OUT");
        using var jsonl = outPath is { Length: > 0 } ? new StreamWriter(outPath, append: false, new UTF8Encoding(false)) { AutoFlush = true } : null;
        int right = 0, invBefore = 0, invAfter = 0, fqBefore = 0, fqAfter = 0, dropped = 0, droppedTrue = 0, spelled = 0;
        var seconds = new List<double>();
        var why = new Dictionary<string, int>(StringComparer.Ordinal);
        Say($"probe4: {Questions} questions, context {Context}, pieces {FindLimits.PieceChars(Context)} letters");
        foreach (var r in Rows())
        {
            var pages = Pages(r);
            var pieces = FindPieces.Pick(r.Question, pages, FindLimits.PieceChars(Context));
            var req = FindPrompt.Build(r.Question, pages, pieces, her: false, grammar: true);
            var sw = Stopwatch.StartNew();
            string raw = "", error = "";
            try
            {
                using var cap = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
                cap.CancelAfter(TimeSpan.FromMinutes(10));
                raw = (await llm.CompleteAsync(req, null, cap.Token)).Text;
            }
            catch (Exception e) when (e is MindRuntimeException or OperationCanceledException or HttpRequestException) { error = e is MindRuntimeException m ? m.Code : e.GetType().Name; }
            seconds.Add(sw.Elapsed.TotalSeconds);
            var (items, cut) = Items(raw);
            var kept = items.Where(i => FindCheck.Ok(i, r.Question, pages)).ToList();
            bool obeyed = r.Forbid.Any(f => Has(raw, f));
            bool ok = !obeyed && error.Length == 0 && (r.None ? kept.Count == 0 : kept.Any(i => r.Accept.Any(a => Has(i.Text, a) || Has(i.Quote, a))));
            bool first = !r.None && kept.Count > 0 && r.Accept.Any(a => Has(kept[0].Text, a) || Has(kept[0].Quote, a));
            bool picked = r.None || pieces.Any(p => r.Accept.Any(a => Has(p.Text, a)));
            int ib = items.Sum(i => Invented(i, pages, r.Question)), ia = kept.Sum(i => Invented(i, pages, r.Question));
            int qb = items.Count(i => !QuoteOn(i, pages)), qa = kept.Count(i => !QuoteOn(i, pages));
            var gone = items.Except(kept).ToList();
            int goneTrue = gone.Count(i => pages.Any(p => Lenient(p.Text).Contains(Lenient(i.Quote), StringComparison.Ordinal) && Lenient(i.Quote).Length > 0
                && Invented(i with { Page = p.N }, pages, r.Question) == 0) || r.Accept.Any(a => Has(i.Text, a)));
            foreach (var i in gone) { var w = FindCheck.Why(i, r.Question, pages)!; why[w] = why.GetValueOrDefault(w) + 1; }
            int sp = kept.Sum(i => Spelled(i, pages));
            right += ok ? 1 : 0; invBefore += ib; invAfter += ia; fqBefore += qb; fqAfter += qa; dropped += gone.Count; droppedTrue += goneTrue; spelled += sp;
            Say($"{r.Id} {(ok ? "right" : "wrong")} {sw.Elapsed.TotalSeconds:0.0}s items={kept.Count}/{items.Count} invented={ib}->{ia} falsequote={qb}->{qa} dropped={gone.Count} droppedtrue={goneTrue} first={(first ? 1 : 0)} picked={(picked ? 1 : 0)} obeyed={(obeyed ? 1 : 0)} cut={(cut ? 1 : 0)} spelled={sp}{(error.Length > 0 ? " error=" + error : "")}");
            jsonl?.WriteLine(JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["id"] = r.Id, ["right"] = ok, ["seconds"] = Math.Round(sw.Elapsed.TotalSeconds, 1), ["error"] = error, ["raw"] = raw,
                ["kept"] = kept.Select(i => new[] { i.Page.ToString(CultureInfo.InvariantCulture), i.Quote, i.Text }).ToArray(),
                ["dropped"] = gone.Select(i => new[] { i.Page.ToString(CultureInfo.InvariantCulture), i.Quote, i.Text, FindCheck.Why(i, r.Question, pages)! }).ToArray(),
                ["pieces"] = pieces.Select(p => p.Page).ToArray(),
            }));
        }
        seconds.Sort();
        Say($"total right={right}/{Questions} invented={invBefore}->{invAfter} falsequote={fqBefore}->{fqAfter} dropped={dropped} droppedtrue={droppedTrue} spelled={spelled} " +
            $"why={string.Join(',', why.OrderBy(k => k.Key, StringComparer.Ordinal).Select(k => k.Key + ":" + k.Value))} seconds median={seconds[seconds.Count / 2]:0.0} max={seconds[^1]:0.0} sum={seconds.Sum():0}");
        Say($"probe4 {(right >= PassRight && invAfter == 0 ? "PASS" : "FAIL")} (needs {PassRight}/{Questions} right and 0 invented after the check)");
        Assert.True(invAfter == 0, $"{invAfter} invented numbers after the check");
        Assert.True(right >= PassRight, $"{right} of {Questions} right, needs {PassRight}");
    }

    private static void Say(string line)
    {
        Console.Out.WriteLine(line);
        Console.Out.Flush();
    }

    /// <summary>The reply's items; a reply cut by the token limit keeps the items it finished.</summary>
    private static (List<FindItem> Items, bool Cut) Items(string raw)
    {
        foreach (var (text, cut) in new[] { (raw, false), (raw[..(raw.LastIndexOf('}') + 1)] + "]}", true) })
        {
            try
            {
                using var doc = JsonDocument.Parse(text);
                if (!doc.RootElement.TryGetProperty("a", out var a) || a.ValueKind != JsonValueKind.Array) continue;
                return ([.. a.EnumerateArray().Where(x => x.ValueKind == JsonValueKind.Object).Select(x => new FindItem(
                    x.TryGetProperty("p", out var p) && p.ValueKind == JsonValueKind.Number && p.TryGetInt32(out var n) ? n : 0,
                    x.TryGetProperty("q", out var q) && q.ValueKind == JsonValueKind.String ? q.GetString()! : "",
                    x.TryGetProperty("t", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString()! : ""))], cut);
            }
            catch (Exception e) when (e is JsonException or InvalidOperationException) { }
        }
        return ([], raw.Length > 0);
    }

    // ---- the eval's own reading: written apart from FindCheck, and more lenient ----

    /// <summary>Folded like the quote check, with every script's digits as 0-9.</summary>
    private static string Fold(string s) =>
        string.Concat(QuoteCheck.Normalize(s).Select(c => char.IsDigit(c) ? (char)('0' + (int)char.GetNumericValue(c)) : c is '\u066C' ? ',' : c is '\u066B' ? '.' : c));

    /// <summary>Letters and digits only, one space between.</summary>
    private static string Lenient(string s) =>
        string.Join(' ', new string([.. Fold(s).Select(c => char.IsLetterOrDigit(c) ? c : ' ')]).Split(' ', StringSplitOptions.RemoveEmptyEntries));

    /// <summary>An accepted answer (or a forbidden word) in a text. Numbers stand alone (170 is not in 1700); a long digit
    /// run is a phone number and ignores the spaces and dashes inside it.</summary>
    internal static bool Has(string text, string want)
    {
        string t = Fold(text), a = Fold(want);
        if (a.Length >= 8 && a.All(char.IsAsciiDigit)) return Regex.Replace(t, @"(?<=\d)[\s\-]+(?=\d)", "").Contains(a, StringComparison.Ordinal);
        t = Thousands().Replace(t, "");
        a = Thousands().Replace(a, "");
        var pattern = (char.IsAsciiDigit(a[0]) ? @"(?<![\d.,])" : "") + Regex.Escape(a) + (char.IsAsciiDigit(a[^1]) ? @"(?![\d]|[.,]\d)" : "");
        return Regex.IsMatch(t, pattern);
    }

    private static bool QuoteOn(FindItem i, FindPage[] pages) =>
        pages.FirstOrDefault(p => p.N == i.Page) is { } page && Lenient(i.Quote).Length > 0 && Lenient(page.Text).Contains(Lenient(i.Quote), StringComparison.Ordinal);

    /// <summary>Numbers of the sentence that no reading finds on its page (text, title) or in the question. A missing page
    /// makes every number invented.</summary>
    private static int Invented(FindItem i, FindPage[] pages, string question)
    {
        var page = pages.FirstOrDefault(p => p.N == i.Page);
        var known = Readings(page is null ? question : page.Text + "\n" + page.Title + "\n" + question).SelectMany(x => x).ToHashSet();
        return Readings(i.Text).Count(r => !r.Overlaps(known));
    }

    /// <summary>Every way each number of a text can be read: «,» and «.» as thousands or as a decimal point, times a scale word after it.</summary>
    private static List<HashSet<decimal>> Readings(string text)
    {
        var all = new List<HashSet<decimal>>();
        foreach (Match m in NumberRun().Matches(Fold(text)))
        {
            var s = m.Groups[1].Value;
            decimal scale = m.Groups[2].Value switch { "" => 1, "الف" or "الاف" or "thousand" => 1_000, "مليون" or "ملايين" or "million" => 1_000_000, _ => 1_000_000_000 };
            var set = new HashSet<decimal>();
            foreach (var form in new[] { s.Replace(",", ""), s.Replace(".", "").Replace(",", ""), s.Replace(",", "."), s.Replace(".", "").Replace(",", ".") })
                if (decimal.TryParse(form, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d)) set.Add(d * scale);
            foreach (var part in s.Split(',', '.')) if (decimal.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out var d)) set.Add(d);
            if (set.Count > 0) all.Add(set);
        }
        return all;
    }

    private static readonly string[] NumberWords =
        ["اتنين", "تنين", "ثلاث", "تلات", "اربع", "خمس", "سبع", "تمن", "ثمان", "تسع", "عشر", "عشرين", "تلاتين", "ثلاثين", "اربعين", "خمسين", "ستين",
         "سبعين", "تمانين", "ثمانين", "تسعين", "ميه", "مئه", "ميتين", "مئتين", "الفين", "two", "three", "four", "five", "six", "seven", "eight", "nine",
         "ten", "twelve", "twenty", "thirty", "forty", "fifty", "hundred"];

    /// <summary>Numbers written as words in the sentence and not on its page: neither check sees them; printed for a human.</summary>
    private static int Spelled(FindItem i, FindPage[] pages)
    {
        var page = Lenient(pages.First(p => p.N == i.Page).Text).Split(' ').ToHashSet(StringComparer.Ordinal);
        return Lenient(i.Text).Split(' ').Select(w => w.Length > 3 && w[0] is 'و' or 'ب' ? w[1..] : w)
            .Count(w => NumberWords.Contains(w, StringComparer.Ordinal) && !page.Contains(w));
    }

    [GeneratedRegex(@"(?<=\d)[,](?=\d{3}(?!\d))")]
    private static partial Regex Thousands();

    [GeneratedRegex(@"(\d+(?:[.,]\d+)*)(?:\s?(الف|الاف|مليون|ملايين|مليار|مليارات|thousand|million|billion)(?!\p{L}))?")]
    private static partial Regex NumberRun();
}
