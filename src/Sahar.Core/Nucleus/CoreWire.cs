using System.Text;
using System.Text.Json;
using Sahar.Core.Mind.Approvals;
using Sahar.Core.Mind.Protocol;

namespace Sahar.Core.Nucleus;

/// <summary>What the engine does with a plan that comes to it: a new card, nothing (he has it before him), or the answer he gave already.</summary>
public enum CardStep { Ask, Shown, Yes, No }

/// <summary>
/// The seven between her brain's process and her engine. <c>core</c>: <c>ask</c> (Data = the plan, Text = its print) | <c>now</c> (Phase = who works, or none) |
/// <c>ready</c> (Text = the summary lines, Data = the file's name or none, Error = "caught/left") | <c>failed</c> (Error) | <c>stopped</c>.
/// <c>core-op</c>: <c>go</c> (Data = the print he said yes to) | <c>no</c>. The private pipe only, never a log.
/// </summary>
public static class CoreWire
{
    /// <summary>The name his approval carries. It is no tool: not in the catalog, never announced, her brain can never call it.</summary>
    public const string Go = "core.go";

    public static MindMsg Msg(CoreEvent e) => new()
    {
        T = "core", Op = e.Op, Id = e.RunId, Error = e.Op == "ready" ? FormattableString.Invariant($"{e.Caught}/{e.Left}") : e.Code,
        Text = e.Op == "ask" ? e.Print : e.Summary is { } s ? string.Join('\n', s) : null,
        Data = e.Op == "ask" ? Json(e.Plan!) : e.File,
    };

    /// <summary>The plan of an <c>ask</c> and its print; null when it is not one.</summary>
    public static (CorePlan Plan, string Print)? Ask(MindMsg m)
    {
        if (string.IsNullOrEmpty(m.Data) || string.IsNullOrEmpty(m.Text)) return null;
        var (plan, code) = CorePlan.Parse(m.Data, "");   // the same check as her brain's own words: nothing hidden reaches the card
        return code == "ok" ? (plan, m.Text) : null;
    }

    /// <summary>Her Mind started again and sends the plan once more, perhaps because his answer woke it: his last word on exactly this plan stands,
    /// and he is never asked twice. A yes that could not be sent was told to him as not done: he is asked again.</summary>
    public static CardStep Before(IReadOnlyList<Approval> newestFirst, JsonElement args)
    {
        var print = ApprovalPrint.Canonical(args);
        return newestFirst.FirstOrDefault(a => a.Tool == Go && a.Args == print)?.State switch
        {
            null or ApprovalState.Failed => CardStep.Ask,
            ApprovalState.Pending => CardStep.Shown,
            ApprovalState.Approved or ApprovalState.Done => CardStep.Yes,
            _ => CardStep.No,
        };
    }

    public static (int Caught, int Left) Challenger(string? s) =>
        s?.Split('/') is [var a, var b] && int.TryParse(a, out var caught) && int.TryParse(b, out var left) ? (caught, left) : (0, 0);

    public static JsonElement Args(string run, string print)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms)) { w.WriteStartObject(); w.WriteString("run", run); w.WriteString("print", print); w.WriteEndObject(); }
        return JsonDocument.Parse(ms.ToArray()).RootElement.Clone();
    }

    private static string Json(CorePlan p)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            w.WriteString("title", p.Title);
            w.WriteStartArray("asks");
            foreach (var a in p.Asks) w.WriteStringValue(a);
            w.WriteEndArray();
            w.WriteString("make", p.Make);
            w.WriteBoolean("table", p.Table);
            w.WriteNumber("count", p.Count);
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }
}

/// <summary>What the seven say, filled from what really happened. Nobody is named here: the being chooses its own name when it is done.</summary>
public static class CoreWords
{
    public const string Took = "فهمت عليك. عطيني لحظة رتّبها مع الفريق، وبفرجيك شو رح نعمل قبل ما نبلّش.";
    public const string Busy = "لسا عم نشتغل على الشغلة يلي قبلها. بس تخلص، قلّي ياها.";
    public const string Asking = "في خطة قبلها عم تستنى جوابك. قلّي إي أو لأ عليها أول، وإذا سكّرتها فهي بـ«الصندوق».";
    public const string NoQuota = "حصة البحث الأونلاين خلصت لليوم. قلّي ياها بكرا ومنبلّش فيها دغري.";
    public const string Went = "تمام، بلّشنا. كمّل شغلك، وبرجعلك لما نخلص.";
    public const string Refused = "ماشي، ما منعملها.";
    public const string Stopped = "وقّفنا الشغلة.";
    public const string ToBox = "تركتلك الخطة بـ«الصندوق»، بتستناك لبكرا.";

    /// <summary>The one card: every question that leaves his PC, word for word, and the file.</summary>
    public static string Card(CorePlan p)
    {
        var b = new StringBuilder("رتّبنا الشغلة: ").Append(p.Title).Append("\nمنسأل أونلاين:");
        foreach (var a in p.Asks) b.Append("\n• ").Append(a);
        return b.Append(p.Table ? "\nومنكتبلك ملف فيه جدول مقارنة بمجلد المستندات." : "\nومنكتبلك ملف بمجلد المستندات.").Append("\nمنبلّش؟").ToString();
    }

    /// <summary>The live line: who works now.</summary>
    public static string? Now(string? doing) => doing switch
    {
        "recall" => "الذاكرة عم تتذكّر شو بيناسبك",
        "plan" => "المخطّط عم يرتّب الخطوات",
        "search" => "الباحث عم يدوّر ويقرا",
        "make" => "الصانع عم يكتب",
        "check" => "المعارض عم يفتّش على غلط",
        "mend" => "الصانع عم يصلّح يلي لقاه المعارض",
        _ => null,
    };

    public static string Ready(int caught, int left, bool file = true) =>
        (file ? "خلصنا." : "خلصنا، بس ما قدرت اكتب الملف. شوف إذا في مطرح على القرص، والخلاصة هون.") + (caught == 0 ? "" : left == 0 ? " المعارض مسك شي وصلّحناه." : file ? " المعارض مسك شي، وفي شي ناقص كتبتلك ياه بالملف." : " وفي شي ناقص ما لقيناه.");

    public static string Failed(string? code) => code switch
    {
        "nothing" => "دوّرنا وما لقينا شي مفحوص نبني عليه، فما كتبنا ملف. ما بدي اخترعلك.",
        "queue" => "ما قدرنا نبلّش البحث. جرّب بعد شوي.",
        "book" => "ما قدرت احفظ الشغلة، فوقّفناها. جرّب بعد شوي.",
        _ => "ما زبطت معنا هالمرة.",
    };

    public static string? Why(string code) => code switch { "ok" => Took, "busy" => Busy, "asking" => Asking, "book" => "ما قدرت احفظ الشغلة، فما بلّشت فيها.", _ => null };

    /// <summary>Every line, for the check that none names anybody.</summary>
    public static IReadOnlyList<string> Every(CorePlan p) =>
        [Took, Busy, Asking, NoQuota, Went, Refused, Stopped, ToBox, Card(p), Ready(0, 0), Ready(1, 0), Ready(1, 1), Ready(0, 0, false), Ready(1, 1, false), .. new[] { "nothing", "queue", "book", "x" }.Select(Failed),
         .. new[] { "recall", "plan", "search", "make", "check", "mend" }.Select(d => Now(d)!)];
}
