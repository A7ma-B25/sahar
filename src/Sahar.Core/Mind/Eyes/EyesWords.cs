namespace Sahar.Core.Mind.Eyes;

/// <summary>
/// 0.24 «شو عالشاشة؟»: her lines around the deeper look (Syrian Arabic, written to him; <c>Address.ToYou</c> turns the
/// few verbs for her). A refused window says why in kind words, never what is on it. Pure.
/// </summary>
public static class EyesWords
{
    public const string Looking = "خليني شوف… 👀";
    public const string NoWindow = "ما في شباك قدّامي هلق.";
    public const string Busy = "لحظة، عم طلّع…";
    public const string NoEyes = "لازم تشغّل «عيوني» من الإعدادات أول (بنزّل ملف الرؤية مرة وحدة).";
    public const string Model = "عقلي هلق ما عندو عيون: بس Gemma 4 E4B بيشوف.";
    public const string NoOnline = "ما عندي عيون أونلاين هلق (بدها موديل رؤية ومفتاح OpenRouter بالإعدادات).";
    public const string Declined = "ما وافقت، تمام. ما بعتت شي.";
    public const string FromLink = "«شو عالشاشة؟» بس لصاحبي، ومن عنده.";

    public static string AskOnline(bool her) =>
        "رح ابعت صورة هالشباك لـ OpenRouter ليشوفها (مجاني، وممكن يحتفظوا فيها). " + (her ? "موافقة؟" : "موافق؟");

    public const string YesAllDay = "إي، اليوم كله", No = "لا";

    public static string Refused(string reason) => reason switch
    {
        "bank" => "هالشباك فيه دفع أو بنك، ما بطلّع عليه 🙈",
        "password-manager" or "password-field" or "login" => "في كلمة سر أو تسجيل دخول عالشباك، ما بطلّع عليه 🙈",
        "private" => "هاد تصفّح خاص، ما بطلّع عليه 🙈",
        "blocked" => "هالبرنامج بالممنوعين عن عيوني، ما بطلّع عليه 🙈",
        "locked" => "الجهاز مقفول.",
        "unsure" => "مو متأكدة إذا فيه شي خاص، فما طلّعت 🙈",
        _ => NoWindow,
    };

    /// <summary>24/12: her lines for a look that did not happen: never kept as her words (she went on believing she cannot see).</summary>
    public static bool NotSeen(string line) => line is NoWindow or NoEyes or Model or Timeout or Broken or Busy;

    private const string Timeout = "طوّلت وما قدرت شوف هلق.", Broken = "ما قدرت شوف الشاشة هلق.";

    public static string Failed(string? code) => code switch
    {
        "no-eyes" => NoEyes,
        "model" => Model,
        "online-missing" => NoOnline,
        "offline" => "النت مقطوع، ما قدرت شوف أونلاين.",
        "timeout" => Timeout,
        "moved" or "gone" or "hidden" or "empty" => NoWindow,
        "busy" => Busy,
        _ => Broken,
    };
}
