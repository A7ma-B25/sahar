namespace Sahar.Core.Mind.Eyes;

/// <summary>
/// 0.24 «شو عالشاشة؟»: her lines around the deeper look (Syrian Arabic, written to him; <c>Address.ToYou</c> turns the
/// few verbs for her). A refused window says why in kind words, never what is on it. Pure.
/// </summary>
public static class EyesWords
{
    public const string Looking = "خليني شوف… 👀";
    /// <summary>Owner 24/12: no program's name goes online, and her voice is made online. What she saw is written; this is what she says.</summary>
    public const string Written = "كتبتلك شو شفت.";

    /// <summary>The tools whose answer is written and never said aloud: what is on his screen, and the names of his open programs.</summary>
    public static bool StaysWritten(string tool) => tool is "screen.look" or "app.list";

    public const string NoWindow = "ما في شباك قدّامي هلق.";
    public const string Busy = "لحظة، عم طلّع…";
    public const string NoEyes = "لازم تشغّل «عيوني» من الإعدادات أول (بنزّل ملف الرؤية مرة وحدة).";
    public const string Model = "عقلي هلق ما عندو عيون: بس Gemma 4 E4B بيشوف.";
    /// <summary>Her eyes are on, but their file is not here in full yet.</summary>
    public const string Coming = "عيوني شغّالة، بس ملف الرؤية لسا ما وصل كلو. بس يخلص بشوف.";
    /// <summary>His brain has no eyes: Gemma loads for this look.</summary>
    public const string Opening = "عم افتح عيوني أول، بدها شوي… 👀";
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
        "eyes-coming" => Coming,
        "model" => Model,
        // his brain has to leave for a moment for her eyes, and it works now: why, and when
        "busy-turn" => "عم جاوبك على يلي قبل، وعيوني بدها توقّف عقلي شوي. بس خلّص جرّب كمان مرة.",
        "busy-research" => "قسم البحث عم يشتغل بعقلي هلق، وعيوني بدها توقّفو. بس يخلص جرّب كمان مرة.",
        "busy-exam" => "عقلي عم ينفحص هلق، وعيوني بدها توقّفو. بس يخلص الفحص جرّب كمان مرة.",
        "busy-learn" => "عم ادرس هلق، وعيوني بدها توقّف عقلي. جرّب بعد شوي.",
        "busy-diary" => "عم اكتب دفتري هلق، وعيوني بدها توقّف عقلي. جرّب بعد شوي.",
        "load-failed" or "oom" => "ما قدرت افتح عيوني هلق.",
        "online-missing" => NoOnline,
        "offline" => "النت مقطوع، ما قدرت شوف أونلاين.",
        "timeout" => Timeout,
        "moved" or "gone" or "hidden" or "empty" => NoWindow,
        "busy" => Busy,
        _ => Broken,
    };
}
