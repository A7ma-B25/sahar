using Sahar.Core.Mind.Autonomy;

namespace Sahar.Core.Mind.Log;

/// <summary>0.31: what she decided by herself and only said, wrote or sent (nothing to undo): a line in the same encrypted log,
/// with the rule that let her. Read on «استقلاليتي» only; never counted as a thing she did.</summary>
public static class OwnDecisions
{
    public const string Prefix = "own.";
    public const int Quote = 60;

    public static IReadOnlyList<string> Kinds { get; } = ["line", "morning", "decision", "page", "reach", "study", "diary", "note"];

    public static bool Is(ActionEntry e) => e.Tool.StartsWith(Prefix, StringComparison.Ordinal);

    public static void Add(IActionLog log, string kind, string? line = null) =>
        log.Append(Prefix + kind, Summary(kind, line), ActSource.Self, Why(kind), ActionOutcome.Done, null);

    private static string Summary(string kind, string? line) => kind switch
    {
        "line" => line is { Length: > 0 } ? $"حكيتلك: «{Short(line)}»" : "حكيتلك كلمة لحالي",
        "morning" => "قلتلك شو عندك اليوم",
        "decision" => "ذكّرتك بقرار ناطرك",
        "page" => "خبّرتك عن صفحة عم راقبها",
        "reach" => "بعتلك رسالة عموبايلك",
        "study" => "درست مصدر من يلي عطيتني ياهن",
        "note" => "كتبت كلمة بدفتري",
        _ => "كتبت صفحة بدفتري",
    };

    private static string Why(string kind) => kind switch
    {
        "line" => "الوقت كان مناسب، وبهالقد مسموحلي إحكي لحالي",
        "morning" => "مرة كل يوم الصبح",
        "decision" => "مرّ يوم على نتيجة البحث وما اخترت",
        "page" => "إنت طلبت راقبها",
        "reach" => "ما كنت عند اللابتوب",
        "study" => "إنت عطيتني ياه، واللابتوب كان فاضي",
        "note" => "صار شي حسّيت فيه، واللابتوب كان فاضي",
        _ => "بكتب لما يخلص اليوم واللابتوب فاضي",
    };

    private static string Short(string s)
    {
        s = string.Join(' ', s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (s.Length <= Quote) return s;
        return s[..(char.IsHighSurrogate(s[Quote - 1]) ? Quote - 1 : Quote)].TrimEnd() + "…";
    }
}
