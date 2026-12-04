using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Sahar.Core.Jobs;

namespace Sahar.Core.Find;

/// <summary>
/// 0.32.1 the code check on every answer item, no model: the page exists, the quote (4 words or more) is on that page
/// (<see cref="QuoteCheck"/>), every number of the sentence is on that page (text, title or date) or in his question, and
/// the sentence holds no link. A number written in words («خمسين») is not seen: only digits are checked. Pure; never logs.
/// </summary>
public static partial class FindCheck
{
    public const int QuoteWords = 4;

    public static bool Ok(FindItem item, string question, IReadOnlyList<FindPage> pages) => Why(item, question, pages) is null;

    /// <summary>Why an item is dropped (page | short | quote | empty | link | number), or null when it passes.</summary>
    public static string? Why(FindItem item, string question, IReadOnlyList<FindPage> pages)
    {
        if (pages.FirstOrDefault(p => p.N == item.Page) is not { } page) return "page";
        if (QuoteCheck.Normalize(item.Quote).Split(' ').Count(w => w.Any(char.IsLetterOrDigit)) < QuoteWords) return "short";
        if (QuoteCheck.Check(item.Quote, page.Text) != SourceCheck.Verified) return "quote";
        if (string.IsNullOrWhiteSpace(item.Text)) return "empty";
        if (Link().IsMatch(QuoteCheck.Normalize(item.Text))) return "link";
        var known = Numbers(page.Text + "\n" + page.Title + "\n" + page.Date + "\n" + question).ToHashSet(StringComparer.Ordinal);
        return Numbers(item.Text).All(known.Contains) ? null : "number";
    }

    /// <summary>
    /// The numbers of a text, each in one plain form: any script's digits, «,» «.» and the Arabic separators (U+066C, U+066B)
    /// read as thousands or decimals (1,234.50 = the same in Arabic-Indic digits = 1234.5; one «.» is always a decimal point),
    /// leading and trailing zeros dropped, and a scale word after it multiplied in (50 ألف = 50000). A run like 1.2.3 stays as
    /// it is; 1,2,3 is three numbers.
    /// </summary>
    public static IReadOnlyList<string> Numbers(string text)
    {
        var s = new StringBuilder(text.Length);
        foreach (var c in QuoteCheck.Normalize(text))
            s.Append(char.IsDigit(c) ? (char)('0' + CharUnicodeInfo.GetDecimalDigitValue(c)) : c is '\u066B' ? '.' : c is '\u066C' ? ',' : c);
        var all = new List<string>();
        foreach (Match m in Number().Matches(s.ToString()))
        {
            var scale = Scale(m.Groups[2].Value);
            foreach (var n in Read(m.Groups[1].Value)) all.Add(scale == 1 || !decimal.TryParse(n, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? n : Plain(d * scale));
        }
        return all;
    }

    private static IEnumerable<string> Read(string raw)
    {
        bool comma = raw.Contains(','), dot = raw.Contains('.');
        if (!comma && !dot) return [Plain(raw)];
        if (comma && dot)
        {
            char point = raw[raw.LastIndexOfAny([',', '.'])];
            return [Plain(raw.Replace(point == '.' ? "," : ".", "").Replace(',', '.'))];
        }
        char sep = comma ? ',' : '.';
        var groups = raw.Split(sep);
        bool thousands = groups[0].Length <= 3 && groups.Skip(1).All(g => g.Length == 3) && (groups.Length > 2 || sep == ',' && groups[0] != "0");
        if (thousands) return [Plain(string.Concat(groups))];
        if (groups.Length == 2) return [Plain(groups[0] + "." + groups[1])];
        return sep == ',' ? groups.Select(Plain) : [raw];
    }

    private static string Plain(string n) =>
        decimal.TryParse(n, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var d) ? Plain(d) : n.TrimStart('0') is { Length: > 0 } t ? t : "0";

    private static string Plain(decimal d) => d.ToString("0.############################", CultureInfo.InvariantCulture);

    /// <summary>The scale words after QuoteCheck.Normalize (أ/آ folded to ا).</summary>
    private static decimal Scale(string word) => word switch
    {
        "" => 1,
        "الف" or "الاف" or "thousand" => 1_000,
        "مليون" or "ملايين" or "million" => 1_000_000,
        _ => 1_000_000_000,
    };

    [GeneratedRegex(@"(\d+(?:[.,]\d+)*)(?:\s?(الف|الاف|مليون|ملايين|مليار|مليارات|thousand|million|billion)(?!\p{L}))?", RegexOptions.CultureInvariant)]
    private static partial Regex Number();

    [GeneratedRegex(@"[a-z][a-z0-9+.-]*://|www\.|(?<![\w.])[a-z0-9-]+(?:\.[a-z0-9-]+)*\.(?:com|net|org|info|io|co|me|app|dev|ly|gl|sy|sa|ae|eg|tr|uk|de|ru|ir|ps|lb|jo|iq|ma|tn|dz|qa|kw|bh|om|ye|link|site|online|shop|store|xyz|top)(?![a-z0-9-])", RegexOptions.CultureInvariant)]
    private static partial Regex Link();
}
