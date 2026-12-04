using System.Globalization;
using System.Text.RegularExpressions;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Hands;
using Sahar.Core.Text;

namespace Sahar.Core.Open;

/// <summary>
/// 0.32.1 A1 «افتحي»: his whole line read for one plain «افتحي X» (courtesies allowed around it). Anything else is null and
/// takes today's road: a «no», a question, a second request, a time or a condition, a file, her own cards, a word that
/// points at something else («هالرابط» with no link). A link must be https to a public host; a bare domain counts. Pure.
/// </summary>
public static partial class OpenAsk
{
    // ponytail: word lists; a phrasing not listed here only means today's road.
    private static readonly HashSet<string> Orders = Asked.Set("افتحي افتحيلي فتحي فتحيلي open");
    private static readonly HashSet<string> AfterCan = Asked.Set("تفتحي تفتحيلي");
    private static readonly HashSet<string> Can = Asked.Set("ممكن بدي");
    private static readonly HashSet<string> ForMe = Asked.Set("لي الي");
    private static readonly HashSet<string> SiteWord = Asked.Set("موقع site website");
    private static readonly HashSet<string> LinkWord = Asked.Set("رابط الرابط هالرابط link");
    private static readonly HashSet<string> AppWord = Asked.Set("برنامج تطبيق app");

    /// <summary>Not a plain request: a no, a question, another request or a joint, a time, a condition.</summary>
    private static readonly HashSet<string> Unplain = Asked.Set(
        "لا ما مو مش مب بلا مافي ماحدا not no dont never " +
        "ليش لشو شو وين كيف شلون ايمت ايمتى امتى متى مين قديش اديش كم هل why what how when where who which " +
        "و او ثم تم بعدين بعد كمان مشان عشان لحتى حتى كرمال لما اذا لو الا غير بس قبل بكرا بكره بكرة الساعه كل يوميا دقيقه دقايق ساعه " +
        "and or then also plus if after before until unless but tomorrow later every " +
        "على علي ع عن من جوا in on with from " +
        "افتحي افتحيلي فتحي فتحيلي اكتبي اكتبيلي شغلي شغليلي دوري دوريلي ابحثي ابحثيلي سكري سكريلي ابعتي ابعتيلي حطي حطيلي العبي " +
        "احكي قولي قوليلي اعملي اعمليلي نزلي نزليلي احذفي امسحي ارسلي اضغطي كبسي سجلي وقفي طفي رتبي اقفلي " +
        "open close write type play search find send delete download click press");

    /// <summary>His files, her own cards (her tools open them), and words that point at something not named here.</summary>
    private static readonly HashSet<string> NotAName = Asked.Set(
        "ملف ملفات ملفي ملفاتي مجلد مجلدات مجلدي فولدر فولدرات صوره صور صوري صورتي مستند مستندات مستنداتي وثيقه وثائق " +
        "file files folder folders document documents photo photos picture pictures image images " +
        "اعدادات اعداداتك اعداداتي settings قران مصحف صلاه اذان العاب لعبه رف رفي رفك درج درجي ملاحظات ملاحظاتي مؤقت موقت تايمر " +
        "موسيقى موسيقا اغنيه اغاني طقس محادثه حكي عيون عيونك ذاكره ذاكرتك " +
        "هاد هاي هادا هدا هيدا هيدي هالموقع هالرابط هالشي هالصفحه هي هو ياه ياها this that it them موقع صفحه رابط localhost");

    /// <summary>Names that start with «و» and are not «و + another request».</summary>
    private static readonly HashSet<string> WaNames = Asked.Set("وورد واتساب واتس ويب ويندوز ويكيبيديا");

    /// <summary>File types a «name.ext» may be that no site is (TidyFolder knows the rest).</summary>
    private static readonly HashSet<string> FileExt = new(StringComparer.OrdinalIgnoreCase)
        { ".json", ".xml", ".html", ".htm", ".psd", ".log", ".ini", ".css", ".php", ".cpp", ".java", ".sql", ".yml", ".yaml", ".bak", ".db", ".srt" };

    [GeneratedRegex(@"[،؛؟\r\n]|[,;!?.]+(?=\s|$)")] private static partial Regex Joints();
    [GeneratedRegex(@"(\S*://\S*?)([?؟]*)(?=\s|$)")] private static partial Regex LinkBody();
    [GeneratedRegex(@"^[a-z0-9-]+(\.[a-z0-9-]+)*\.[a-z]{2,}(/\S*)?$", RegexOptions.IgnoreCase)] private static partial Regex BareDomain();

    public static OpenTarget? Parse(string? line)
    {
        var l = new string((line ?? "").Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.Format).ToArray()).Trim();
        if (l.Length == 0 || l.Length > HandsCatalog.UrlMax || l.Any(char.IsControl)) return null;   // a pasted block is not a request
        bool question = LinkBody().Replace(l, "$2").IndexOfAny(['؟', '?']) >= 0;
        string[]? ask = null;
        foreach (var clause in Joints().Split(l))
        {
            var w = clause.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            if (Trim(w, 0, w.Length) is var (a, b) && a == b) continue;   // «يا سحر،» «لو سمحتي»
            if (ask is not null) return null;                             // a second clause that asks something
            ask = w;
        }
        if (ask is null) return null;
        var f = ask.Select(Fold).ToArray();
        int at = 0;
        bool can = false, may = false;
        while (at < f.Length)
        {
            if (PleaseAt(f, at)) at += 2;
            else if (Can.Contains(f[at])) { can = true; may |= f[at] == "ممكن"; at++; }
            else if (Asked.Before.Contains(f[at])) at++;
            else break;
        }
        if (at == f.Length || !(can ? AfterCan : Orders).Contains(f[at])) return null;
        if (question && !may) return null;   // only «ممكن تفتحيلي …؟» is a request with a question mark
        while (at + 1 < f.Length && ForMe.Contains(f[at + 1])) at++;
        var (from, to) = Trim(f, at + 1, f.Length);
        while (from < to && ForMe.Contains(f[from])) from++;
        if (from == to) return null;
        var raw = ask[from..to];
        var words = f[from..to];
        if (words.Any(Unplain.Contains)) return null;

        int links = raw.Count(Linkish);
        if (links > 0)
        {
            bool lead = words.Length == 2 && (LinkWord.Contains(words[0]) || SiteWord.Contains(words[0]));
            return links == 1 && (words.Length == 1 || lead) && Link(raw[^1]) is { } url ? new OpenTarget(OpenWhat.Link, url) : null;
        }

        var what = OpenWhat.AppOrSite;
        if (SiteWord.Contains(words[0])) { what = OpenWhat.Site; raw = raw[1..]; words = words[1..]; }
        else if (AppWord.Contains(words[0])) { raw = raw[1..]; words = words[1..]; }
        var name = new List<string>();
        for (int i = 0; i < raw.Length; i++)
        {
            var r = raw[i].Trim('«', '»', '"', '“', '”', '\'');
            if (r.Length == 0 || r.All(Decor)) continue;   // an emoji
            var w = Fold(r);
            if (!r.Any(char.IsLetterOrDigit) || r.Any(c => !char.IsLetterOrDigit(c) && char.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && c is not ('+' or '-' or '&' or '\'' or '_' or '#'))) return null;
            if (NotAName.Contains(w) || (w.StartsWith("ال", StringComparison.Ordinal) && NotAName.Contains(w[2..]))) return null;
            if (w.Length > 1 && w[0] == 'و' && !WaNames.Contains(w) && (i > 0 || Unplain.Contains(w[1..]))) return null;   // «… وفيسبوك», «واكتبي»
            name.Add(r);
        }
        if (name.Count is 0 or > 6 || name.All(n => n.All(char.IsDigit))) return null;   // «افتحي 3» picks from a list she showed
        return new OpenTarget(what, string.Join(' ', name));
    }

    /// <summary>The https link he typed («https://…» or a bare «github.com/x»), to a public host with a real top-level
    /// name; null for anything else (http, file:, a private address, a file name like «x.pdf»).</summary>
    private static string? Link(string token)
    {
        var t = token.Trim('«', '»', '"', '“', '”', '\'', '(', ')', '[', ']');
        if (!t.Contains("://", StringComparison.Ordinal))
        {
            if (!BareDomain().IsMatch(t)) return null;
            var host = t.Split('/')[0];
            var ext = Path.GetExtension(host);
            if (FileExt.Contains(ext) || (HandsRules.TidyFolder(host) is not "تانية" && !ext.Equals(".com", StringComparison.OrdinalIgnoreCase))) return null;
            t = "https://" + t;
        }
        if (HandsRules.HttpsUrl(t) is not { } url || !UrlGuard.PublicHost(url)) return null;
        var u = new Uri(url);
        if (u.HostNameType == UriHostNameType.Dns && !u.IdnHost.TrimEnd('.').Split('.')[^1].All(char.IsAsciiLetter)) return null;   // «0x7f.1» is an address to a browser
        return url;
    }

    /// <summary>A word that is (or tries to be) an address: a scheme, a path, a port, a dot.</summary>
    private static bool Linkish(string w) => w.IndexOfAny([':', '/', '\\', '@', '.']) >= 0;

    private static bool Decor(char c) => char.GetUnicodeCategory(c) is UnicodeCategory.Surrogate or UnicodeCategory.OtherSymbol
        or UnicodeCategory.ModifierSymbol or UnicodeCategory.NonSpacingMark or UnicodeCategory.EnclosingMark;

    private static string Fold(string w) => ArabicFold.Fold(w);

    private static bool PleaseAt(string[] f, int at) => Asked.Please.Any(p => at + 1 < f.Length && f[at] == p[0] && f[at + 1] == p[1]);

    /// <summary>[from, to) without the courtesies at its two ends («يا سحر … لو سمحتي هلق»).</summary>
    private static (int From, int To) Trim(string[] w, int from, int to)
    {
        var f = w.Select(Fold).ToArray();
        while (from < to)
        {
            if (PleaseAt(f, from) && from + 2 <= to) from += 2;
            else if (Asked.Before.Contains(f[from]) || Asked.After.Contains(f[from])) from++;
            else break;
        }
        while (from < to)
        {
            if (to - 2 >= from && Asked.Please.Any(p => f[to - 2] == p[0] && f[to - 1] == p[1])) to -= 2;
            else if (Asked.After.Contains(f[to - 1]) || Asked.Before.Contains(f[to - 1])) to--;
            else break;
        }
        return (from, to);
    }
}
