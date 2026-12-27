using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Safety;
using Sahar.Core.Text;

namespace Sahar.Core.Find;

/// <summary>
/// 0.32.1 B3 «دوّري»: his whole line read for the fast path. A search verb at the start (after courtesies) and a subject →
/// <see cref="FindKind.Hers"/>, or <see cref="FindKind.Chrome"/> when he names his Chrome; «شو مكتوب بهالصفحة؟» →
/// <see cref="FindKind.ThisPage"/>; «ادخلي أعمق» → <see cref="FindKind.Deeper"/> only right after a find (its question is the
/// engine's, from that find). «ابحثيلي» is the quick search too (spec §12). His files and PC are never the web. Any other line
/// is null and takes today's road (the brain). Pure.
/// </summary>
public static class FindAsk
{
    // ponytail: word lists; a phrasing not listed here goes to the brain, which has the same tools (spec §12 #2).
    private static readonly string[][] Verbs = Words("دوري", "دوريلي", "دوريلنا", "فتشي", "فتشيلي", "ابحثي", "ابحثيلي", "search for", "look up");
    private static readonly HashSet<string> About = Asked.Set("على عن ع");
    private static readonly string[][] ChromeWords = Words("بكرومي", "بكروم", "in my chrome");
    private static readonly string[][] PageAsks = Words("شو مكتوب بهالصفحه", "شو مكتوب بالصفحه", "اقريلي هالصفحه", "اقريلي الصفحه", "what does this page say");
    private static readonly string[][] DeeperAsks = Words("ادخلي اعمق", "كملي بحث", "كملي البحث", "go deeper");
    private static readonly HashSet<string> Her = Asked.Set($"يا {HerName.Plain}");
    private static readonly HashSet<string> StopWords = Asked.Set("وقفي وقف خلص stop");

    /// <summary>BrainRouter's NotResearchWords without «بكروم» (that one is his Chrome here): his files, PC, screen, notes, another browser.</summary>
    private static readonly string[] NotWeb = Phrases.FoldAll([
        "متصفح", "بغوغل", "بجوجل", "بقوقل", "على غوغل", "على جوجل", "on google", "in chrome", "browser",
        "عن ملف", "على ملف", "ملفي", "ملفاتي", "بالملفات", "مجلداتي", "بالمجلد", "بمجلد", "جهازي", "عالجهاز", "بالجهاز", "كمبيوتري",
        "تنزيلاتي", "بالتنزيلات", "سطح المكتب", "مستنداتي", "بالمستندات", "my files", "my documents",
        "شاشتي", "عالشاشة", "بالشاشة", "ذاكرتك", "ملاحظاتي", "دفترك", "عندي", "اكتبي*", "اكتبلي*",
    ]);

    private static readonly char[] Marks = ['؟', '?', '!', '.', '،', ',', '؛', ';', ':', '«', '»', '"'];

    public static FindRequest? Parse(string line, bool afterFind)
    {
        var raw = (line ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(w => w.Trim(Marks)).Where(w => w.Length > 0).ToArray();
        var f = raw.Select(ArabicFold.Fold).ToArray();
        int at = Skip(f, 0);
        if (At(f, at, PageAsks) > 0 || At(f, at, Verbs) == 0 && IsPageAsk(line!)) return new FindRequest(FindKind.ThisPage, line!.Trim());
        if (At(f, at, DeeperAsks) is var deep and > 0)
            return afterFind ? new FindRequest(FindKind.Deeper, string.Join(' ', raw[(at + deep)..Back(f, at + deep)])) : null;

        int verb = At(f, at, Verbs);
        if (verb == 0 || Phrases.Any(Phrases.Fold(line), NotWeb)) return null;
        at += verb;
        while (at < f.Length && (About.Contains(f[at]) || f[at] is "لي" or "الي")) at++;

        var kind = FindKind.Hers;
        var words = new List<string>();
        for (int i = at, to = Back(f, at); i < to; i++)
            if (At(f, i, ChromeWords) is var chrome and > 0) { kind = FindKind.Chrome; i += chrome - 1; }
            else words.Add(raw[i]);
        while (words.Count > 0 && About.Contains(ArabicFold.Fold(words[0]))) words.RemoveAt(0);   // «دوري بكروم عن …»
        return words.Count == 0 ? null : new FindRequest(kind, string.Join(' ', words));
    }

    private static readonly HashSet<string> PageWords = Asked.Set("الصفحه هالصفحه بهالصفحه بالصفحه الموقع هالموقع");
    private static readonly HashSet<string> PageAskWords = Asked.Set("اقري اقريلي لخص لخصيلي فيها مكتوب what read");
    private static readonly HashSet<string> PageGap = Asked.Set("في مكتوب هون");

    /// <summary>Bug 14: «شو هالصفحة؟» — a short line (≤ 8 words) with a whole page word and an ask word; «شو» counts only right
    /// before the page word (في/مكتوب/هون may sit between), so «شو رأيك بالصفحة» is chat, and 1ج: only when nothing is said about the
    /// page after it («شو الموقع الرسمي لـ…» asks for a site, not for the page before him). The fixed list stays as extra positives.</summary>
    public static bool IsPageAsk(string line)
    {
        var f = (line ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(w => ArabicFold.Fold(w.Trim(Marks))).Where(w => w.Length > 0).ToArray();
        if (f.Length is 0 or > 8 || !f.Any(PageWords.Contains)) return false;
        bool What(int i)   // «شو» then only gap words, then the page word
        {
            if (f[i] != "شو") return false;
            int j = i + 1;
            while (j < f.Length && PageGap.Contains(f[j])) j++;
            return j < f.Length && PageWords.Contains(f[j]) && f[(j + 1)..Back(f, j + 1)].All(w => PageGap.Contains(w) || Her.Contains(w));
        }
        return f.Any(PageAskWords.Contains) || Enumerable.Range(0, f.Length).Any(What);
    }

    /// <summary>The whole line is «وقّفي» (her name may come first): «وقفي الموسيقى» is not.</summary>
    public static bool Stop(string line)
    {
        var f = (line ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(w => ArabicFold.Fold(w.Trim(Marks))).Where(w => w.Length > 0).ToArray();
        int at = 0;
        while (at < f.Length - 1 && Her.Contains(f[at])) at++;
        return at == f.Length - 1 && StopWords.Contains(f[at]);
    }

    private static string[][] Words(params string[] phrases) => phrases.Select(p => ArabicFold.Fold(p).Split(' ')).ToArray();

    /// <summary>How many words of the longest phrase that starts at <paramref name="at"/>; 0: none.</summary>
    internal static int At(string[] f, int at, string[][] phrases) =>
        phrases.Where(p => at + p.Length <= f.Length && p.Select((w, i) => f[at + i] == w).All(x => x)).Select(p => p.Length).DefaultIfEmpty(0).Max();

    /// <summary>Past the courtesies at the start («يا سحر، لو سمحتي …»).</summary>
    internal static int Skip(string[] f, int at)
    {
        while (at < f.Length)
            if (Asked.Please.Any(p => at + 1 < f.Length && f[at] == p[0] && f[at + 1] == p[1])) at += 2;
            else if (Asked.Before.Contains(f[at])) at++;
            else break;
        return at;
    }

    /// <summary>The end of [from, end) without the courtesies at its end («… هلق لو سمحتي»).</summary>
    internal static int Back(string[] f, int from)
    {
        int to = f.Length;
        while (to > from)
            if (to - 2 >= from && Asked.Please.Any(p => f[to - 2] == p[0] && f[to - 1] == p[1])) to -= 2;
            else if (Asked.After.Contains(f[to - 1])) to--;
            else break;
        return to;
    }
}
