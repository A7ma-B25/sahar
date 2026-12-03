namespace Sahar.Core.Mind.Reach;

/// <summary>0.30: a line of hers to him out there (Telegram, through <c>hermes send</c> in the profile «sahar»): only when he turned
/// it on, is away or locked the screen, outside quiet hours, and at most six a day.</summary>
public sealed class ReachOut
{
    public const int MaxADay = 6, MaxText = 1500;

    /// <summary>The text goes by stdin: a command line is readable by other programs.</summary>
    public static IReadOnlyList<string> Arguments { get; } = ["-p", "sahar", "send", "--to", "telegram", "-q", "-f", "-"];

    public const string TestLine = "هاي رسالة تجربة مني 🌙 إذا وصلتك، فباب برا شغّال.";

    // ponytail: counted in memory, so a restart of hers starts the day's count again; kept in a box when six ever feels like too many.
    private DateOnly _day;
    private int _sent;

    public bool May(bool on, bool away, bool quiet, DateTimeOffset now) => on && away && !quiet && !(_day == Day(now) && _sent >= MaxADay);

    public void Sent(DateTimeOffset now) => (_day, _sent) = (Day(now), _day == Day(now) ? _sent + 1 : 1);

    private static DateOnly Day(DateTimeOffset now) => DateOnly.FromDateTime(now.DateTime);

    /// <summary>How many, never what: his question and its answers stay on the laptop.</summary>
    public static string ResearchLine(int confirmed) => confirmed switch
    {
        <= 0 => "خلصت البحث، بس ما طلع ولا خيار مؤكد. التفاصيل عاللابتوب.",
        1 => "خلصت البحث: خيار واحد مؤكد ناطرك عاللابتوب.",
        2 => "خلصت البحث: خيارين مؤكدين ناطرينك عاللابتوب.",
        _ => FormattableString.Invariant($"خلصت البحث: {confirmed} خيارات مؤكدة ناطرينك عاللابتوب."),
    };

    public static string Cut(string text) => text.Length <= MaxText ? text : text[..(MaxText - 1)] + "…";

    public static string Code(int exit) => exit == 0 ? "ok" : "failed";
}
