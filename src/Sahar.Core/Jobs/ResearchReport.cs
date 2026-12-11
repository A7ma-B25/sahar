using System.Text.Json;

namespace Sahar.Core.Jobs;

/// <summary>One quoted source of an option: an https page and a sentence said to be on it (spec §5.3).</summary>
public sealed record ReportSource(string Url, string Quote);

/// <summary>One researched option with its sources.</summary>
public sealed record ReportOption(string Id, string Title, string Summary,
    IReadOnlyList<string> Pros, IReadOnlyList<string> Cons, IReadOnlyList<ReportSource> Sources);

/// <summary>Hermes's research report after the shape rules (spec §5.3). Nothing here is verified yet: see <see cref="QuoteCheck"/>.</summary>
public sealed partial record ResearchReport(IReadOnlyList<ReportOption> Options, string? RecommendOption, string? RecommendWhy, IReadOnlyList<string> Gaps)
{
    public const int MaxOptions = 3;
    public const int MinQuoteWords = 6;
    public const int MaxQuoteChars = 300;

    /// <summary>The fixed instruction text sent to Hermes with every research job (spec §5.3). Written in code, never shaped by the chat.</summary>
    public const string Instructions =
        "إنت باحث. جاوب عن سؤال المستخدم بتقرير JSON بس، بلا أي كلام برّا الـ JSON.\n" +
        "القواعد:\n" +
        "- ما تستعمل غير web_search وweb_extract.\n" +
        "- الاقتباس حرفي من الصفحة، بلغة الصفحة نفسها، وطوله بين 6 كلمات و300 حرف.\n" +
        "- لحد 3 خيارات (3 كحد أقصى).\n" +
        "- كل خيار معه مصدر واحد عالأقل، رابطو https.\n" +
        "- كل النص بالعربي (غير الاقتباس).\n" +
        "- recommendation.option لازم يكون id لخيار موجود.\n" +
        "الشكل المطلوب:\n" +
        "{ \"options\": [ { \"id\": \"A\", \"title\": \"\", \"summary\": \"\", \"pros\": [\"\"], \"cons\": [\"\"],\n" +
        "                 \"sources\": [ { \"url\": \"https://…\", \"quote\": \"كلمات حرفية من الصفحة\" } ] } ],\n" +
        "  \"recommendation\": { \"option\": \"A\", \"why\": \"\" },\n" +
        "  \"gaps\": [\"\"] }";

    public const string RepairPrompt = "رجّع نفس التقرير JSON صالح بس، بلا أي كلام تاني.";

    public const string FinishPrompt = "بلا أدوات، رجّع التقرير JSON من يلي لقيتو هلق.";

    /// <summary>Parses the JSON alone or inside a fenced block. Null when the JSON is invalid or no option survives the shape rules.</summary>
    public static ResearchReport? Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        foreach (var candidate in Candidates(text))
        {
            try
            {
                using var doc = JsonDocument.Parse(candidate, new JsonDocumentOptions { AllowTrailingCommas = true });
                var r = FromJson(doc.RootElement);
                if (r is not null) return r;
            }
            catch (JsonException) { }
        }
        return null;
    }

    internal static IEnumerable<string> Candidates(string text)
    {
        var t = text.Trim();
        var open = t.IndexOf("```", StringComparison.Ordinal);
        if (open >= 0)
        {
            var start = t.IndexOf('\n', open);
            var close = start < 0 ? -1 : t.IndexOf("```", start, StringComparison.Ordinal);
            if (start >= 0 && close > start) yield return t[(start + 1)..close];
        }
        yield return t;
        var a = t.IndexOf('{');
        var b = t.LastIndexOf('}');
        if (a >= 0 && b > a) yield return t[a..(b + 1)];
    }

    private static ResearchReport? FromJson(JsonElement root)
    {
        if (root.ValueKind != JsonValueKind.Object) return null;
        if (!root.TryGetProperty("options", out var opts) || opts.ValueKind != JsonValueKind.Array) return null;

        var options = new List<ReportOption>();
        var given = new Dictionary<string, string>(StringComparer.Ordinal);   // Hermes' id → the id kept
        foreach (var o in opts.EnumerateArray())
        {
            if (options.Count >= MaxOptions) break;
            if (o.ValueKind != JsonValueKind.Object) continue;
            var raw = Str(o, "id")?.Trim();
            if (string.IsNullOrWhiteSpace(raw)) continue;
            // Task 18 fix round 1: an id is [A-Za-z0-9]{1,8} and unique, else re-numbered (A, B, C…): no web text reaches a log
            var id = IdOk().IsMatch(raw) && options.All(x => x.Id != raw) ? raw : Fresh(options);
            given.TryAdd(raw, id);
            options.Add(new ReportOption(id, Str(o, "title") ?? "", Str(o, "summary") ?? "",
                Strings(o, "pros"), Strings(o, "cons"), Sources(o)));
        }
        if (options.Count == 0) return null;

        string? recOption = null, recWhy = null;
        if (root.TryGetProperty("recommendation", out var rec) && rec.ValueKind == JsonValueKind.Object)
        {
            var id = Str(rec, "option")?.Trim();
            if (id is not null && given.TryGetValue(id, out var kept)) { recOption = kept; recWhy = Str(rec, "why"); }
        }
        return new ResearchReport(options, recOption, recWhy, Strings(root, "gaps"));
    }

    private static string Fresh(List<ReportOption> taken)
    {
        for (var c = 'A'; c <= 'Z'; c++)
            if (taken.All(x => x.Id != c.ToString())) return c.ToString();
        return "O" + taken.Count.ToString(System.Globalization.CultureInfo.InvariantCulture);
    }

    [System.Text.RegularExpressions.GeneratedRegex("^[A-Za-z0-9]{1,8}$")] private static partial System.Text.RegularExpressions.Regex IdOk();

    private static List<ReportSource> Sources(JsonElement option)
    {
        var list = new List<ReportSource>();
        if (!option.TryGetProperty("sources", out var arr) || arr.ValueKind != JsonValueKind.Array) return list;
        foreach (var s in arr.EnumerateArray())
        {
            if (s.ValueKind != JsonValueKind.Object) continue;
            if (Source(Str(s, "url"), Str(s, "quote")) is { } ok) list.Add(ok);
        }
        return list;
    }

    /// <summary>A source that passes the rules (an https link, a quote of 6 words … 300 chars), trimmed; else null.</summary>
    internal static ReportSource? Source(string? url, string? quote)
    {
        url = url?.Trim();
        quote = quote?.Trim();
        if (url is null || quote is null) return null;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var u) || u.Scheme != Uri.UriSchemeHttps) return null;
        var words = quote.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        return words < MinQuoteWords || quote.Length > MaxQuoteChars ? null : new ReportSource(url, quote);
    }

    internal static string? Str(JsonElement o, string name) =>
        o.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    internal static List<string> Strings(JsonElement o, string name)
    {
        var list = new List<string>();
        if (o.TryGetProperty(name, out var arr) && arr.ValueKind == JsonValueKind.Array)
            foreach (var e in arr.EnumerateArray())
                if (e.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(e.GetString())) list.Add(e.GetString()!);
        return list;
    }
}
