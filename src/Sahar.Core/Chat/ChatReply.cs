using Sahar.Core.Prayer;
using Sahar.Core.Settings;
using Sahar.Core.Text;

namespace Sahar.Core.Chat;

/// <summary>What the reply needs to know: the next prayer (null = no city yet) and how many greetings came before.</summary>
public sealed record ChatContext((Sahar.Core.Prayer.Prayer Prayer, TimeSpan Left)? NextPrayer, int Turn, bool TimerRunning = false);

/// <summary>Her reply to a chat line (spec §5.1), in her voice, Arabic-Indic digits, agreeing with who she talks to.</summary>
public static class ChatReply
{
    public const string Learning = "سمعتك! لسا عم اتعلّم الحكي، وقريباً بجاوبك على كل شي.";

    /// <summary>1ب: any error without a line of its own: she never just goes silent.</summary>
    public const string WentWrong = "صار معي خطأ وما قدرت جاوبك. جرّب كمان مرة؟";

    /// <summary>The line of an error that has one of its own (a turn that never reached her model), else null.</summary>
    public static string? KnownError(string? code) => code switch
    {
        "model-missing" or "load-failed" or "oom" or "busy" => Learning,
        "big-failed" => Sahar.Core.Mind.Runtime.RuntimeText.BigFailed,
        "too-big" => Sahar.Core.Mind.Runtime.RuntimeText.TooBig,
        _ => null,
    };

    /// <summary>What he reads when a turn ends in an error; null: he stopped it himself, or its own line follows (a timeout).</summary>
    public static string? ForError(string? code) => code is "cancelled" or "timeout" ? null : KnownError(code) ?? WentWrong;

    private static readonly string[] Greetings = ["منيحة! وإنت كيفك؟", "أهلين! اشتقتلك.", "هلا! أنا هون."];

    public static string For(ChatCommand c, ChatContext ctx, Gender to) => Address.For(to, Line(c, ctx));

    /// <summary>0.15.0: a timer's length (seconds too); older commands carry minutes only.</summary>
    public static TimeSpan? TimerLength(ChatCommand c) => c.Duration ?? (c.Minutes is { } m ? TimeSpan.FromMinutes(m) : null);

    private static string Line(ChatCommand c, ChatContext ctx) => c.Kind switch
    {
        ChatKind.Empty => "",
        ChatKind.Timer when c.OutOfRange || TimerLength(c) is null => "بقدر شغّل مؤقت من ثانية لـ 600 دقيقة.",
        ChatKind.Timer => $"تمام! شغّلت مؤقت {Sahar.Core.Tools.TimerInput.Words(TimerLength(c)!.Value)}.",
        ChatKind.TimerStop when ctx.TimerRunning => "وقّفت المؤقت.",
        ChatKind.TimerStop => "ما في مؤقت شغّال.",
        ChatKind.Note when c.Text is null => "اكتبلي ياها هون.",
        ChatKind.Note => "حفظتها.",
        ChatKind.Hush => "ماشي، رح اسكت…",
        ChatKind.Sleep => "تصبح على خير",
        ChatKind.Play or ChatKind.Game => "يلا!",
        ChatKind.Move => "هيك؟",
        ChatKind.Prayer when ctx.NextPrayer is { } p => Digits.Shown($"{PrayerNames.Arabic(p.Prayer)} بعد {PrayerText.Duration(p.Left)}"),
        ChatKind.Prayer => "ما بعرف مدينتك لسا. خبّرني ياها.",
        ChatKind.ScreenLook => "خليني شوف… 👀",   // 0.24: her real answer comes once she looked
        ChatKind.Greeting => Greetings[((ctx.Turn % Greetings.Length) + Greetings.Length) % Greetings.Length],
        _ => Learning,
    };
}
