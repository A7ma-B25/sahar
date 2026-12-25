using System.Globalization;
using Sahar.Core.Text;

namespace Sahar.Core.Tools;

/// <summary>Minutes typed for a timer: Latin, Arabic-Indic or Persian digits (accepted as typed; output is always Latin), 1–600, an optional "د"/"m"/"min".</summary>
public static partial class TimerInput
{
    public const int MaxMinutes = 600;

    public static int? ParseMinutes(string text)
    {
        var s = text.Trim();
        foreach (var suffix in new[] { "دقيقة", "دقايق", "min", "د", "m" })
            if (s.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) { s = s[..^suffix.Length].TrimEnd(); break; }
        if (s.Length is 0 or > 4) return null;
        int value = 0;
        foreach (char ch in s)
        {
            int d = ch switch
            {
                >= '0' and <= '9' => ch - '0',
                >= '\u0660' and <= '\u0669' => ch - '\u0660', // accepts-indic
                >= '\u06F0' and <= '\u06F9' => ch - '\u06F0', // accepts-indic
                _ => -1,
            };
            if (d < 0) return null;
            value = value * 10 + d;
        }
        return value is >= 1 and <= MaxMinutes ? value : null;
    }

    public static readonly TimeSpan MaxDuration = TimeSpan.FromMinutes(MaxMinutes);

    private static readonly Dictionary<string, (int Seconds, int Count)> Units = new()
    {
        ["ثانيه"] = (1, 1), ["ثواني"] = (1, 1), ["ثوان"] = (1, 1), ["ثانيتين"] = (1, 2), ["ث"] = (1, 1),
        ["s"] = (1, 1), ["sec"] = (1, 1), ["secs"] = (1, 1), ["second"] = (1, 1), ["seconds"] = (1, 1),
        ["دقيقه"] = (60, 1), ["دقايق"] = (60, 1), ["دقيقتين"] = (60, 2), ["د"] = (60, 1),
        ["m"] = (60, 1), ["min"] = (60, 1), ["mins"] = (60, 1), ["minute"] = (60, 1), ["minutes"] = (60, 1),
        ["ساعه"] = (3600, 1), ["ساعات"] = (3600, 1), ["ساعتين"] = (3600, 2), ["h"] = (3600, 1),
        ["hr"] = (3600, 1), ["hour"] = (3600, 1), ["hours"] = (3600, 1),
    };

    /// <summary>1ج: numbers as he says them, folded (ة = ه).</summary>
    private static readonly Dictionary<string, int> Said = new()
    {
        ["واحد"] = 1, ["وحده"] = 1, ["واحده"] = 1, ["تنين"] = 2, ["اتنين"] = 2, ["ثنين"] = 2, ["اثنين"] = 2, ["تلاته"] = 3, ["ثلاثه"] = 3, ["تلات"] = 3, ["ثلاث"] = 3,
        ["اربعه"] = 4, ["اربع"] = 4, ["خمسه"] = 5, ["خمس"] = 5, ["سته"] = 6, ["ست"] = 6, ["سبعه"] = 7, ["سبع"] = 7, ["تمانيه"] = 8, ["تمنيه"] = 8, ["ثمانيه"] = 8,
        ["تمان"] = 8, ["تمن"] = 8, ["ثمان"] = 8, ["تسعه"] = 9, ["تسع"] = 9, ["عشره"] = 10, ["عشر"] = 10, ["احدعش"] = 11, ["حدعش"] = 11, ["اطنعش"] = 12, ["تنعش"] = 12,
        ["تلتعش"] = 13, ["تلتطعش"] = 13, ["اربعتعش"] = 14, ["اربعطعش"] = 14, ["خمستعش"] = 15, ["خمسطعش"] = 15, ["ستعش"] = 16, ["سطعش"] = 16, ["سبعتعش"] = 17,
        ["سبعطعش"] = 17, ["تمنتعش"] = 18, ["تمنطعش"] = 18, ["تسعتعش"] = 19, ["تسعطعش"] = 19, ["عشرين"] = 20, ["تلاتين"] = 30, ["ثلاثين"] = 30, ["اربعين"] = 40,
        ["خمسين"] = 50, ["ستين"] = 60, ["سبعين"] = 70, ["تمانين"] = 80, ["ثمانين"] = 80, ["تسعين"] = 90, ["ميه"] = 100,
    };
    /// <summary>The number of these that make one unit.</summary>
    private static readonly Dictionary<string, int> Parts = new() { ["نص"] = 2, ["نصف"] = 2, ["تلت"] = 3, ["ثلث"] = 3, ["ربع"] = 4 };

    /// <summary>0.15.0: a timer's length in any unit — «5 ثواني», «25» (minutes), «ساعة», «ساعتين», «ربع ساعة»,
    /// «10 sec», «5د»; 1ج: as he says it too — «خمس دقايق», «ساعة ونص», «ساعة إلا ربع», «خمسة وعشرين دقيقة».
    /// 1 s to 600 min; null otherwise (owner: «شغلي المؤقت 5 ثواني» started five minutes).</summary>
    public static TimeSpan? ParseDuration(string text)
    {
        var w = Tokens(text);
        long total = 0;
        int unit = 0, sign = 1;   // the last unit said, for what follows it («ساعة ونص»); «إلا» takes away
        for (int i = 0; i < w.Count; i++)
        {
            bool last = i + 1 == w.Count;
            if (w[i] == "و" && !last && i > 0) continue;
            if (w[i] == "الا" && !last && unit > 0 && sign > 0) { sign = -1; continue; }
            long add;
            // «تلت دقايق» is three of them, «تلت ساعة» a third
            if (Parts.TryGetValue(w[i], out int part) && !(part == 3 && !last && w[i + 1] is "دقايق" or "ساعات" or "ثواني"))
            {
                if (!last && Units.TryGetValue(w[i + 1], out var of) && of.Count == 1) { add = of.Seconds / part; unit = of.Seconds; i++; }
                else if (unit > 0) add = unit / part;
                else return null;
            }
            else if (Units.TryGetValue(w[i], out var u)) { add = u.Seconds * (long)u.Count; unit = u.Seconds; }
            // «ساعة وحدة» is one hour: the word only describes it («ساعة ووحدة» adds a minute)
            else if (w[i] is "وحده" or "واحده" && i > 0 && Units.TryGetValue(w[i - 1], out var one) && one.Count == 1) continue;
            else if ((part == 3 ? 3 : Number(w[i])) is { } n)
            {
                if (n is > 0 and < 10 && i + 2 < w.Count && w[i + 1] == "و" && Number(w[i + 2]) is >= 20 and < 100 and var tens && tens % 10 == 0) { n += tens; i += 2; }
                if (i + 1 < w.Count && Units.TryGetValue(w[i + 1], out var of) && of.Count == 1) { add = n * (long)of.Seconds; unit = of.Seconds; i++; }
                else if (i + 1 == w.Count && (total == 0 || unit == 3600)) add = n * 60L;   // «25», «ساعة وعشرة»: minutes
                else return null;
            }
            else return null;
            total += sign * add;
            sign = 1;
        }
        var span = TimeSpan.FromSeconds(total);
        return span >= TimeSpan.FromSeconds(1) && span <= MaxDuration ? span : null;
    }

    /// <summary>25/12: the one length he surely named in <paramref name="line"/> («مؤقت تلت ساعة للأكل»), worked out exactly.
    /// <paramref name="fromNow"/>: only one counted from now («ذكريني بعد تلت ساعة»), never how long a thing takes («اعمل رياضة نص ساعة»).
    /// Null when in doubt: none, a second time or number beside it, a decimal or a range («1.5 ساعة», «4-5 دقايق»), one that has passed or
    /// counts from something else («من ساعتين», «قبل المغرب بربع ساعة»), and a unit alone («ساعة» is a watch too).</summary>
    public static TimeSpan? LengthIn(string line, bool fromNow)
    {
        if (NumberPair().IsMatch(line)) return null;
        var w = Tokens(string.Concat(line.Select(c => char.IsPunctuation(c) ? " . " : c.ToString())));
        if (w.Contains("قبل")) return null;
        for (int len = w.Count; len > 0; len--)
            for (int at = 0; at + len <= w.Count; at++)
            {
                var said = w.GetRange(at, len);
                bool pair = Units.TryGetValue(said[0], out var one) && one.Count == 2;   // «ساعتين»
                if (len == 1 && !pair || !said.Exists(Units.ContainsKey)) continue;
                if (len > 1 && Number(said[^1]) is not null && said[^2] != "و") continue;   // «ساعة خمس مرات»
                if (ParseDuration(string.Join(' ', said)) is not { } t) continue;
                // The longest one decides: when it is not sure, no shorter piece of it is.
                var before = at > 0 ? w[at - 1] : "";
                var rest = string.Join(' ', w.Where((_, i) => i < at || i >= at + len));
                bool sure = fromNow ? before is "بعد" or "كمان" or "in" or "after"
                    : Ordered(w, at, len) && !Tokens(rest).Exists(x => Number(x) is not null);
                return sure && !SaysTime(string.Concat(rest.Where(c => !char.IsAsciiDigit(c)))) ? t : null;
            }
        return null;
    }

    /// <summary>The words that ask for a length of time right before it, folded.</summary>
    private static readonly HashSet<string> Asks =
    [
        "موقت", "الموقت", "تايمر", "التايمر", "عداد", "العداد", "timer", "عدي", "عديلي", "احسبي", "احسبيلي", "ركز", "ركزني", "حطي", "حطيلي", "شغلي", "شغليلي",
        "اسكتي", "سكتي", "هدوء", "اختفي", "نامي", "ارتاحي", "لمده", "خلي", "خليه",
    ];
    private static readonly HashSet<string> Past = ["من", "صرلي", "صارلي", "صار", "الي", "كل", "اخر", "و", "الا"];

    /// <summary>The length at <paramref name="at"/> is what he asks for, not one he only speaks of («خلصت ساعتين دراسة، حطي مؤقت»): it is the whole line, or
    /// stands before «مؤقت», or at most three words after a word that asks for it, in the same phrase.</summary>
    private static bool Ordered(List<string> w, int at, int len)
    {
        if (at == 0) return len == w.Count || w[len] is "موقت" or "تايمر" or "عداد";
        for (int i = at - 1; i >= Math.Max(0, at - 3); i--)
        {
            if (Asks.Contains(w[i])) return true;
            if (w[i] == "." || Past.Contains(w[i]) || Number(w[i]) is not null) return false;
        }
        return false;
    }

    /// <summary>«1.5», «4-5», «1/2», «5:30»: one number in two parts.</summary>
    [System.Text.RegularExpressions.GeneratedRegex(@"\d\s*[.,٫:/\-–]\s*\d")]
    private static partial System.Text.RegularExpressions.Regex NumberPair();

    /// <summary>1ج: a time is named in <paramref name="text"/>, understood or not. A number in words alone is not one («يا ست الكل»).</summary>
    public static bool SaysTime(string text) => Tokens(text).Any(t => Units.ContainsKey(t) || Parts.ContainsKey(t) || t.EndsWith("ساعه", StringComparison.Ordinal) || char.IsAsciiDigit(t[0]));

    /// <summary>The words, folded; a number stands apart from its unit («5د») and «و» from its word («ونص»).</summary>
    private static List<string> Tokens(string? text)
    {
        var tokens = new List<string>();
        foreach (var raw in ArabicFold.Fold(text).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var t = raw;
            if (t.Length > 1 && t[0] == 'و' && !Said.ContainsKey(t)) { tokens.Add("و"); t = t[1..]; }
            while (t.Length > 0)
            {
                int cut = 1;
                while (cut < t.Length && char.IsAsciiDigit(t[cut]) == char.IsAsciiDigit(t[0])) cut++;
                tokens.Add(t[..cut]);
                t = t[cut..];
            }
        }
        return tokens;
    }

    private static int? Number(string s) =>
        Said.TryGetValue(s, out int said) ? said : s.Length is > 0 and <= 5 && s.All(char.IsAsciiDigit) ? int.Parse(s, CultureInfo.InvariantCulture) : null;

    /// <summary>A length in her words: «25 دقيقة», «5 ثواني», «1 دقيقة و30 ثانية».</summary>
    public static string Words(TimeSpan t)
    {
        int total = (int)Math.Round(t.TotalSeconds), m = total / 60, sec = total % 60;
        static string N(int n) => Digits.Shown(n.ToString(CultureInfo.InvariantCulture));
        string Sec(int n) => $"{N(n)} {(n is >= 3 and <= 10 ? "ثواني" : "ثانية")}";
        if (m == 0) return Sec(sec);
        return sec == 0 ? $"{N(m)} دقيقة" : $"{N(m)} دقيقة و{Sec(sec)}";
    }
}
