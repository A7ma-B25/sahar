using System.Text.Json;
using Sahar.Core.Mind.Learn;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Text;

namespace Sahar.Core.Find;

/// <summary>
/// 0.32.1 B3 the words sent to the search engine, written before any page is read (so a page can never write one). The brain
/// may write up to <see cref="FindLimits.Queries"/>; a query that shares no word with his question is dropped, except a
/// second one in another script (a translation). Anything wrong → his own words. ≤ 12 words each. Pure; never logs.
/// </summary>
public static class FindQuery
{
    public const int MaxWords = 12;

    private const string Schema = """{"type":"object","properties":{"q":{"type":"array","maxItems":2,"items":{"type":"string"}}},"required":["q"],"additionalProperties":false}""";

    private const string Rules = """
        اكتبي كلمات بحث لمحرك بحث من سؤاله بس: لحد 2، كل وحدة لحد 12 كلمة. التانية ممكن تكون نفسها بالإنكليزي.
        جاوبي بـ JSON بس، بهالشكل:
        """;

    private static readonly Sampling Sampling = new(Temperature: 0.2, TopP: 0.9, TopK: 40, MaxTokens: 80);

    public static LlmRequest Ask(string question) =>
        new([new("system", Rules + "\n" + Schema), new("user", "سؤاله: " + PromptBuilder.Quote(question))], Schema, Sampling);

    /// <summary>His words, without courtesies or a search verb, cut to <see cref="MaxWords"/>; empty when nothing is left.</summary>
    public static IReadOnlyList<string> FromWords(string question)
    {
        var raw = question.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim('؟', '?', '!', '.', '،', ',', '«', '»', '"')).Where(w => w.Length > 0).ToArray();
        var f = raw.Select(ArabicFold.Fold).ToArray();
        int from = FindAsk.Skip(f, 0);
        var words = raw[from..FindAsk.Back(f, from)].Take(MaxWords).ToArray();
        return words.Length == 0 ? [] : [string.Join(' ', words)];
    }

    public static IReadOnlyList<string> FromModel(string json, string question)
    {
        var kept = new List<string>();
        try
        {
            int a = json.IndexOf('{'), b = json.LastIndexOf('}');
            if (a >= 0 && b > a)
                using (var doc = JsonDocument.Parse(json[a..(b + 1)]))
                    if (doc.RootElement.TryGetProperty("q", out var q) && q.ValueKind == JsonValueKind.Array)
                        foreach (var e in q.EnumerateArray())
                        {
                            if (kept.Count == FindLimits.Queries) break;
                            if (e.ValueKind != JsonValueKind.String) continue;
                            var text = string.Join(' ', e.GetString()!.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Take(MaxWords));
                            bool shares = LibrarySearch.Shared(question, text) > 0;
                            bool translation = kept.Count == 1 && Arabic(text) != Arabic(question);
                            if (text.Length > 0 && (shares || translation) && !kept.Contains(text)) kept.Add(text);
                        }
        }
        catch (JsonException) { }
        return kept.Count > 0 ? kept : FromWords(question);
    }

    private static bool Arabic(string s) => s.Any(c => c is >= '؀' and <= 'ۿ');
}
