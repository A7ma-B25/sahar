using System.Text.Json;
using Sahar.Core.Mind.Hands;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Text;

namespace Sahar.Core.Mind.Autonomy;

/// <summary>
/// 0.27 (owner, 2026-12-03: «طالما انا عم اسئلها ليش بدها اذن»): is his own line a plain request for what the call does? Then his
/// words are the permission. Every word must be part of it: a courtesy, a verb said to her, and the very thing the call
/// names («سحر سكريلي كروم هلق»). One word more (a «no», a time, a condition, someone else's words, another thing) is not
/// plain, so she asks. Two requests in a line («افتحي ديسكورد وسكري كروم») are read one by one. Pure.
/// </summary>
internal static class Asked
{
    // ponytail: word lists; a request in words not listed here only costs him one question.
    internal static HashSet<string> Set(string words) => new(words.Split(' ').Select(w => ArabicFold.Fold(w)), StringComparer.Ordinal);

    internal static readonly HashSet<string> Before = Set($"{HerName.Plain} يا يا{HerName.Plain} طيب تمام اوكي اوك خلص يلا هلا هلق اي ايه حبيبتي بليز please ok okay hey {HerName.Typed}");
    internal static readonly HashSet<string> After = Set($"{HerName.Plain} يا هلا هلق الان حالا فورا بسرعة يلا شكرا حبيبتي بليز please now thanks {HerName.Typed}");
    private static readonly HashSet<string> Can = Set("فيكي فيك ممكن بدي بتقدري can could would");
    internal static readonly string[][] Please = [["لو", "سمحت"], ["لو", "سمحتي"], ["اذا", "سمحتي"], ["من", "فضلك"], ["الله", "يخليكي"]];

    /// <summary>Said to her (an order), and the form that follows «فيكي / ممكن / بدي» only.</summary>
    private sealed record Verb(string Order, string AfterCan)
    {
        public HashSet<string> Orders { get; } = Set(Order);
        public HashSet<string> Subs { get; } = Set(AfterCan);
        public bool Is(string word, bool can) => Orders.Contains(word) || (can && Subs.Contains(word));
    }

    private static readonly Verb Close = new("سكري سكريلي اغلقي اغلقيلي طفيلي close quit", "تسكري تسكريلي تغلقي تغلقيلي تطفي تطفيلي");
    private static readonly Verb Type = new("اكتبي اكتبيلي type write", "تكتبي تكتبيلي");
    private static readonly Verb Tidy = new("رتبي رتبيلي نظمي نظميلي tidy organize sort", "ترتبي ترتبيلي تنظمي تنظميلي");
    private static readonly Verb Lock = new("اقفلي اقفليلي قفلي قفليلي lock", "تقفلي تقفليلي");
    private static readonly Verb Sleep = new("نيمي نيميلي نومي نوميلي", "تنيمي تنيميلي");
    private static readonly Verb Put = new("حطي حطيلي خلي put", "تحطي تحطيلي تخلي");
    private static readonly Verb Empty = new("فضي فضيلي فرغي فرغيلي clear empty", "تفضي تفضيلي تفرغي");
    private static readonly Verb TurnOn = new("شغلي شغليلي فعلي فعليلي enable", "تشغلي تشغليلي تفعلي");
    private static readonly Verb CallMe = new("ناديني سميني", "تناديني تسميني");
    private static readonly Verb Open = new("افتحي افتحيلي وقفي ابحثي دوري open", "تفتحي تفتحيلي توقفي");
    private static readonly Verb[] All = [Close, Tidy, Lock, Sleep, Put, Empty, TurnOn, Open];

    private static readonly HashSet<string> Pc = Set("جهاز جهازي لابتوب لابتوبي كمبيوتر كمبيوتري حاسوب شاشة pc laptop computer screen");
    private static readonly HashSet<string> Downloads = Set("تنزيلات تنزيلاتي داونلود داونلودز downloads");
    private static readonly HashSet<string> Shelf = Set("رف رفك رفي shelf");
    private static readonly HashSet<string> Weather = Set("طقس weather");
    private static readonly HashSet<string> Small = Set("برنامج تطبيق شباك مجلد ملفات فولدر the my your app");
    private static readonly HashSet<string> Unplain = Set("لا ما مو اذا لو بس لما بعد بعدين قبل بكرا بكره الساعة if not when after before until tomorrow");

    public static bool By(string? line, ToolCall call)
    {
        var l = (line ?? "").Trim();
        if (l.Length == 0 || l.Any(char.IsControl)) return false;   // pasted lines are not a plain request
        var whole = Words(l);
        if (call.Tool == "text.type") return Plain(whole, l) is { } t && Type.Is(t.Verb, t.Can) && Types(t.Words, call);
        if (whole.Any(w => Type.Is(w, true))) return false;          // words to be written are not a request
        bool asked = false;
        foreach (var clause in Clauses(l))
        {
            if (Plain(Trimmed(clause), l) is not { } p) return false;
            if (p.Verb.Length == 0) continue;                        // «تمام، …»
            if (Does(p.Verb, p.Can, p.Words, call)) asked = true;
            else if (p.Words.Length > 3 || p.Words.Any(Unplain.Contains) || !All.Any(v => v.Is(p.Verb, p.Can))) return false;
        }
        return asked;
    }

    private static bool Does(string verb, bool can, string[] rest, ToolCall call) => call.Tool switch
    {
        "app.close" => Close.Is(verb, can) && HandsRules.IsApp(string.Join(' ', Named(rest)), Str(call, "app")),
        "downloads.tidy" => Tidy.Is(verb, can) && One(rest, Downloads),
        "system.lock" => Lock.Is(verb, can) && One(rest, Pc),
        "system.sleep" => (Sleep.Is(verb, can) && One(rest, Pc))
            || (Put.Is(verb, can) && rest is [.. var pc, "بوضع", "النوم" or "السبات"] && One(pc, Pc))
            || (Put.Is(verb, can) && rest is [.. var pc2, "to", "sleep"] && One(pc2, Pc)),
        "shelf.clear" => Empty.Is(verb, can) && One(rest, Shelf),
        "settings.set" => Str(call, "key") switch
        {
            "userName" => (CallMe.Is(verb, can) ? rest : verb == "call" && rest is ["me", ..] ? rest[1..] : []) is { Length: > 0 } name && name.SequenceEqual(Words(Str(call, "value"))),
            "weatherEnabled" => (TurnOn.Is(verb, can) && One(rest, Weather)) || (verb == "turn" && rest is ["on", ..] && One(rest[1..], Weather)),
            _ => false,
        },
        _ => false,
    };

    /// <summary>The words he gave, in the app he named, and nothing else: a text she made up, or one that presses a key
    /// (a new line sends a message or runs a command), he sees first.</summary>
    private static bool Types(string[] rest, ToolCall call)
    {
        var text = Str(call, "text");
        if (string.IsNullOrEmpty(text) || text.Any(char.IsControl)) return false;
        var words = Words(text);
        for (int n = 1; n <= 4 && n < rest.Length; n++)
            if ((In(rest[^n..]) && rest[..^n].SequenceEqual(words)) || (In(rest[..n]) && rest[n..].SequenceEqual(words))) return true;
        return false;

        bool In(string[] where)
        {
            var app = Str(call, "app");
            if (where is ["ب" or "في" or "على" or "علي" or "جوا" or "in" or "into", _, ..]) return HandsRules.IsApp(string.Join(' ', where[1..]), app);
            if (!where[0].StartsWith('ب')) return false;
            var said = string.Join(' ', where)[1..];
            return HandsRules.IsApp(said, app);
        }
    }

    /// <summary>A clause without its courtesies: its verb («» when nothing is left) and the rest; null when it is a question
    /// that is not a polite request.</summary>
    private static (string Verb, bool Can, string[] Words)? Plain(string[] w, string line)
    {
        int at = 0;
        bool can = false;
        while (at < w.Length)
        {
            if (Please.Any(p => w.Length > at + 1 && w[at] == p[0] && w[at + 1] == p[1])) at += 2;
            else if (Can.Contains(w[at])) { can = true; at++; if (at < w.Length && w[at] == "you") at++; }
            else if (Before.Contains(w[at])) at++;
            else break;
        }
        if (!can && line.IndexOfAny(['؟', '?']) >= 0) return null;
        return at == w.Length ? ("", can, []) : (w[at], can, w[(at + 1)..]);
    }

    private static string[] Trimmed(string[] w)
    {
        while (w.Length > 1)
        {
            if (After.Contains(w[^1])) w = w[..^1];
            else if (Please.Any(p => w.Length > 2 && w[^2] == p[0] && w[^1] == p[1])) w = w[..^2];
            else break;
        }
        return w;
    }

    /// <summary>His requests one by one: at a comma, and at «و» joined to a verb said to her.</summary>
    private static IEnumerable<string[]> Clauses(string line)
    {
        foreach (var part in line.Split('،', ','))
        {
            var now = new List<string>();
            foreach (var w in Words(part))
            {
                if (w.Length > 1 && w[0] == 'و' && All.Any(v => v.Is(w[1..], false)))
                {
                    if (now.Count > 0) yield return [.. now];
                    now = [w[1..]];
                }
                else now.Add(w);
            }
            if (now.Count > 0) yield return [.. now];
        }
    }

    private static string[] Named(string[] rest) => rest.Length > 1 && Small.Contains(rest[0]) ? rest[1..] : rest;

    private static bool One(string[] rest, HashSet<string> things) =>
        Named(rest) is [var w] && (things.Contains(w) || (w.StartsWith("ال", StringComparison.Ordinal) && things.Contains(w[2..])));

    private static string[] Words(string? text) =>
        new string(ArabicFold.Fold(text).Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    private static string? Str(ToolCall call, string name) =>
        call.Args.ValueKind == JsonValueKind.Object && call.Args.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
}
