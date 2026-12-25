using System.Globalization;
using System.Text.Json;
using Sahar.Core.Text;

namespace Sahar.Core.Mind.Tools;

/// <summary>
/// Her truthful lines about what really happened (spec §3.5 "confirmations from Core templates", as ChatReply does):
/// the engine fills <see cref="ToolOutcome.Summary"/> from these, the action log shows them, and the turn loop uses
/// them whenever the model's words would claim something that did not happen. Arabic-Indic digits; words to him
/// agree at render (Address.ToYou).
/// </summary>
public static class ToolTemplates
{
    public const string BadOutput = "ما فهمت عليك منيح… فيك تقولها بطريقة تانية؟";
    public const string Timeout = "عم فكّر كتير… جرّب كمان مرة؟";
    public const string Thinking = "عم فكّر…";
    public const string Failed = "ما زبطت معي هلق.";
    /// <summary>0.23 bug 18: his «لا», or no answer in time — never «ما زبط» (nothing failed: he did not agree).</summary>
    public const string AskedNo = "ما وافقت، تمام.";
    /// <summary>2ب: a waiting ask nobody answered in two minutes went to the approval book (the brain's turn ends with this).</summary>
    public const string ToBox = "حطّيتها بالصندوق، وبعملها بس توافق.";
    /// <summary>2ب: a waiting ask whose turn ended went to the book (<paramref name="what"/>: what the tool touches, in her words).</summary>
    public static string ToBoxNamed(string what) => $"حطّيت سؤال {what} بالصندوق، وبعملها بس توافق.";
    /// <summary>2ب: what a waiting tool's ask is about, for <see cref="ToBoxNamed"/> («سؤال الملاحظة»).</summary>
    public static string Thing(string tool) => tool switch
    {
        "note.save" => "الملاحظة",
        "reminder.set" => "التذكير",
        "watch.add" or "watch.stop" => "المراقبة",
        "shelf.tidy" or "shelf.clear" => "الرف",
        _ => "هالشغلة",
    };
    /// <summary>2ب: his late yes ran; <paramref name="summary"/> is what the tool said it did.</summary>
    public static string LateDone(string summary, DateTimeOffset askedAt) =>
        $"{summary.TrimEnd('.', ' ')}، هاد يلي سألتك عنو الساعة {askedAt.ToString("HH:mm", CultureInfo.InvariantCulture)}.";
    /// <summary>2ب: his late yes came after the request lost its meaning (time passed, the page is gone).</summary>
    public const string Stale = "ما عاد إلها معنى هلق، فما عملتها.";
    /// <summary>1ج: his late yes, but what is allowed changed since she asked (a setting, a call, a timer of his).</summary>
    public const string LateRefused = "تغيّر الوضع من وقت ما سألتك، فما عملتها. إذا لسا بدك ياها اطلبها مني كمان مرة.";
    /// <summary>2ب: his yes landed just after the question's two minutes ended: nothing ran, and it is not «ما وافقت».</summary>
    public const string TooLate = "خلص وقت السؤال قبل ما توصل موافقتك، فما عملتها. اطلبها مني كمان مرة.";
    public const string NothingDone = "ما عملت شي لسا.";
    /// <summary>0.42.1: she wanted to stop his timer, he had not asked for it, and she has nothing else to say.</summary>
    public const string TimerRuns = "المؤقت لسا ماشي.";
    public const string Unavailable = "هاد مو موجود عندي هلق.";
    public const string NoAnswer = AskedNo;

    private static readonly Dictionary<string, string> Games = new(StringComparer.Ordinal)
    {
        ["chase"] = "الحقني", ["hide"] = "غمّضلي", ["ball"] = "الطابة", ["stars"] = "لقط النجوم",
    };

    /// <summary>What a settings key is called in her words (the settings app's own names).</summary>
    private static readonly Dictionary<string, string> Keys = new(StringComparer.Ordinal)
    {
        ["activity"] = "نشاطي", ["size"] = "حجمي", ["innerStars"] = "النجوم اللي جواتي", ["autoMood"] = "مزاجي لحالي",
        ["playsAlone"] = "لعبي لحالي", ["appearance"] = "الفاتح والغامق", ["menuHeader"] = "راس القائمة", ["menuPlace"] = "مكان القائمة",
        ["awarenessEnabled"] = "تعليقي على شغلك", ["weatherEnabled"] = "الطقس", ["language"] = "لغتي", ["menuShortcut"] = "اختصار القائمة",
        ["menuOpen"] = "كيف بتفتح القائمة", ["menuItems"] = "شو بالقائمة", ["prayerMethod"] = "طريقة حساب الصلاة",
        ["prayerHanafiAsr"] = "العصر الحنفي", ["prayerReminderOn"] = "تذكير الصلاة", ["prayerReminderMinutes"] = "وقت تذكير الصلاة",
        ["quranReciter"] = "القارئ", ["userName"] = "اسمك", ["userGender"] = "كيف بحكي معك",
    };

    // ---- 0.19: MCP and media tools (her lines; never the tool's own words) ----
    public const string VoiceTooLong = "الملف الصوتي بياخد 200 حرف بس، بدّك قصّرلك الكلام؟";
    public const string VoiceOut = "خلصت طلبات الصوت لليوم، بكرا منرجع.";
    public const string ToolChanged = "هالأداة تغيّرت، بدها موافقتك من جديد بصفحة «الأدوات».";
    public const string ToolTimeout = "الأداة ما ردّت بالوقت.";
    public const string ToolFailed = "الأداة ما زبطت هلق.";
    public const string NoInternet = "ما قدرت أوصل للخدمة هلق.";
    /// <summary>0.20: Groq answers 400 until he accepts the voice model's terms once (the link is on «الأدوات»).</summary>
    public const string VoiceTerms = "لازم تقبل شروط نموذج الصوت مرة وحدة بموقع Groq، الرابط بصفحة «الأدوات».";
    public static string ImageWait(int seconds) => $"Pollinations بدها نستنى {Num(seconds)} ثانية قبل الصورة الجاية.";

    /// <summary>25/12 «إذن لكل بحث»: asked each time under «محلي فقط» when nothing on the laptop can do the search.</summary>
    public const string AskOnline = "«محلي فقط» شغّال، وهالبحث ما بقدر اعملو من جهازك. ابعت سؤالك لباحث أونلاين هالمرة؟ بيطلع هالسؤال بس، والباقي بيضل محلي.";
    public const string AskOnlineDept = "«محلي فقط» شغّال، وقسم البحث بدو باحث أونلاين. ابعت سؤالك هالمرة؟ القسم بيقسّمو لأسئلة صغيرة، وهني بس يلي بيطلعو.";
    private const string AskOnlineDeeper = "«محلي فقط» شغّال، والبحث الأعمق بدو باحث أونلاين. ابعتلو هالمرة سؤالك الأول وهالخيار؟ بيطلعو هدول بس، والباقي بيضل محلي.";
    /// <summary>25/12: «ابحثي أعمق بهاد» is a search of its own: asked again, with the option it is about.</summary>
    public static string AskDeeper(string option) => AskOnlineDeeper + "\n«" + OneLine(option) + "»";
    private static string OneLine(string text) => ToolOutput.Sanitize(text).Replace('\n', ' ').Replace('\t', ' ').Trim();

    /// <summary>The ask card's question for a Mind-side tool (spec §8: the image ask says where the prompt goes).</summary>
    public static string Ask(ToolSpec spec)
    {
        if (spec.Name == MediaTools.Image.Name) return "برسملك ياها؟ رح ابعت وصف الصورة لخدمة Pollinations.";
        if (spec.Name == MediaTools.Voice.Name) return "بعملّك الملف الصوتي؟ رح ابعت الكلام لخدمة Groq.";
        if (spec.AsksOnline) return spec.Name == DeptTools.Name ? AskOnlineDept : AskOnline;
        if (spec.Name == ResearchTool.Name) return $"ببعت هالبحث لهيرمز؟ (حوالي {Num(Sahar.Core.Jobs.JobBudget.Reserve)} طلب من حصة اليوم، والنتيجة بتوصل لمحادثتك)";
        var (server, tool) = McpParts(spec.Name);
        return $"بشغّل {Iso(tool)} من {Iso(server)}؟" + (spec.Sensitive ? " (هالأداة حساسة، بسألك كل مرة)" : "");
    }

    /// <summary>0.19 review: the ask also shows what goes to the tool — each argument as «key: value», cleaned, one line,
    /// at most <see cref="AskValueMax"/> characters, at most <see cref="AskLines"/> of them.</summary>
    public static string Ask(ToolSpec spec, ToolCall call)
    {
        var q = Ask(spec);
        if (spec.Name == ResearchTool.Name || spec.AsksOnline)
            return call.Args.ValueKind == JsonValueKind.Object && call.Args.TryGetProperty(spec.Name == DeptTools.Name ? "ask" : "question", out var r) && r.ValueKind == JsonValueKind.String
                ? q + "\n«" + (spec.AsksOnline ? OneLine(r.GetString()!) : Clip(OneLine(r.GetString()!), AskValueMax)) + "»" : q;   // online: all of it, he cannot allow what he was not shown
        if (!spec.MindSide || call.Args.ValueKind != JsonValueKind.Object) return q;
        var lines = new List<string>();
        foreach (var p in call.Args.EnumerateObject())
        {
            if (p.Value.ValueKind == JsonValueKind.Null) continue;
            if (lines.Count == AskLines) break;
            var v = p.Value.ValueKind == JsonValueKind.String ? p.Value.GetString()! : p.Value.GetRawText();
            v = ToolOutput.Sanitize(v).Replace('\n', ' ').Replace('\t', ' ').Trim();
            if (v.Length > AskValueMax) v = v[..(char.IsHighSurrogate(v[AskValueMax - 2]) ? AskValueMax - 2 : AskValueMax - 1)] + "…";
            lines.Add(ArgLine(ToolOutput.Sanitize(p.Name), v));
        }
        return lines.Count == 0 ? q : q + "\n" + string.Join("\n", lines);
    }

    public const int AskValueMax = 120, AskLines = 4;

    /// <summary>0.27: under a picture's or a clip's question on his own line: his yes is remembered (he changes it in «الأدوات»).</summary>
    public const string AskOnce = "إذا قلت إي ما بسألك كمان مرة (بتغيّرها من «الأدوات»).";

    /// <summary>0.20: one «key: value» line that reads left to right in her RTL card whatever the value's language: the
    /// line is LRI…PDI and the value FSI…PDI inside it (his test showed «اهلين يا صديقي :text»).</summary>
    public static string ArgLine(string key, string value) => "\u2066" + key + ": " + Iso(value) + "\u2069";

    /// <summary>0.20: her line while she waits out Pollinations' gap herself.</summary>
    public const string ImagePreparing = "لحظة، عم حضّر الرسمة…";
    /// <summary>0.25 bug 24: Pollinations stayed busy (a 5xx twice, a short wait between).</summary>
    public const string ImageBusy = "خدمة الرسم مشغولة هلق، جرّب بعد شوي.";

    // ---- 0.27 Jarvis: research (spec §1, §7, §7.1, §10 «ما بتقول خلصت إلا إذا خلصت», §12, §13). Fixed words by state, never the model's. ----

    /// <summary>Her line right after <c>research.start</c> queued it (spec §1.2): the minutes and the 12 requests reserved.</summary>
    public static string ResearchStarted(int minutes) =>
        $"بعتتها لهيرمز 🔎، بتاخد لحد {Num(minutes)} دقايق وحوالي {Num(Sahar.Core.Jobs.JobBudget.Reserve)} طلب من حصة اليوم. بخبرك لما تخلص";

    /// <summary>24/12: the same under «محلي فقط»: her big local brain, no online quota.</summary>
    public static string ResearchStartedLocal { get; } =
        $"بلّشت ابحث 🔎 بعقلي الكبير لأنو «محلي فقط» شغّال، رح ياخد لحد {Num(Sahar.Core.Jobs.JobRunner.LocalMinutes)} دقيقة. بخبرك لما تخلص";

    /// <summary>Spec §7.1 «بتقلّه دايماً، ما بتبدّل بالسر»: the first time a job's brain turns local.</summary>
    public const string ResearchLocal = "خلصت حصة اليوم، عم كمّل البحث بعقلي الكبير. رح يطوّل أكتر 🐢";
    /// <summary>0.32: the same with only her big brain's key: no online quota was spent, so none is named.</summary>
    public const string ResearchLocalPlain = "عم ابحث بعقلي الكبير. رح يطوّل أكتر 🐢";
    /// <summary>The card's head when at least one option has a verified source.</summary>
    public const string ResearchConfirmed = "خلصت وتأكدت";
    /// <summary>The card's head when no source could be verified.</summary>
    public const string ResearchUnverified = "خلصت بس ما قدرت اتأكد";
    /// <summary>Spec §12: said aloud (through the initiative gate) when a report is ready.</summary>
    public const string ResearchDone = "خلصت البحث";
    /// <summary>2د spec §4.3 step 6: a team report with no checked material at all (the summary, and what she says).</summary>
    public const string NothingFound = "ما لقيت شي متأكدة منو عن هالسؤال.";
    /// <summary>2د spec §4.3 step 6: one line in «الناقص» per small question that failed or has nothing checked.</summary>
    public const string MissingLine = "ما لقينا شي متأكدين منو لواحد من الأسئلة.";
    /// <summary>2د spec §4.3 step 2: «dept.ask» started a run (<paramref name="span"/>: <see cref="Span"/>).</summary>
    public static string DeptStarted(string span) => $"بعتت طلبك لقسم البحث، يمكن ياخد لحد {span}، وبخبرك لما يخلص.";
    /// <summary>The department cannot start: «محلي فقط» is on and nothing here can do the search for it (24/12: why, in words).</summary>
    public const string DeptLocalOnly = "«محلي فقط» شغّال، وقسم البحث ما بيقدر يشتغل محلي هلق: ناقصني عقلي الكبير مع مفتاحه.";
    public const string DeptLocalBusy = "«محلي فقط» شغّال، وعقلي الكبير ما إلو مكان بالرام هلق، فقسم البحث ما بيقدر يبلّش. جرّب بعد شوي.";
    /// <summary>The exam is not a search of his: «محلي فقط» stops it.</summary>
    public const string ExamLocalOnly = "«محلي فقط» شغّال، فما بعمل امتحان لقسم البحث هلق.";
    /// <summary>Why the department (or its exam) cannot work now, in her words; null = another code.</summary>
    public static string? DeptWhy(string? code) => code switch
    {
        Sahar.Core.Jobs.JobRunner.LocalOnlyCode => DeptLocalOnly,
        Sahar.Core.Jobs.BrainChooser.LocalBusy => DeptLocalBusy,
        Sahar.Core.Teams.TeamRunner.ExamLocalOnly => ExamLocalOnly,
        "hermes-off" or "not-set-up" => DeptHermesOff,
        _ => null,
    };
    /// <summary>2د: the department cannot start: Hermes is off or not set up.</summary>
    public const string DeptHermesOff = "قسم البحث مو شغّال هلق لأنو هيرمز مو جاهز.";
    /// <summary>2د spec §4.4: «dept.exam» started the ten questions.</summary>
    public const string ExamStarted = "تمام، رح امتحن قسم البحث هلق، وبياخد وقت.";
    /// <summary>2د: an exam is already running.</summary>
    public const string ExamBusy = "في امتحان شغّال هلق، استنى يخلص.";

    /// <summary>2د Task 9: the head of the department's card (its summary lines follow).</summary>
    public const string TeamReady = "خلص تقرير قسم البحث، هاد الملخص:";
    /// <summary>2د: the run ended with nothing back from the department.</summary>
    public const string TeamFailed = "ما زبط البحث، ولا شي رجع من القسم، فما كتبت تقرير.";
    /// <summary>2د final fix wave F5: the research came back but its report file could not be written — the head of the card that
    /// still carries the summary (no «افتح التقرير»).</summary>
    public const string TeamFileFailed = "خلص البحث بس ما قدرت احفظ ملف التقرير، هاد الملخص:";
    /// <summary>1ج: the department's own book could not be written (a locked or full disk).</summary>
    public const string TeamBookFailed = "ما زبط البحث لأنو ما قدرت اكتب بدفتر القسم، يمكن القرص ممتلي. جرّب كمان مرة.";
    /// <summary>2د final fix wave F5: a run's failure code in her words — the reason it really ended.</summary>
    public static string TeamFailedLine(string? code) => code switch
    {
        "file" => TeamFileFailed,
        "book" => TeamBookFailed,
        _ => DeptWhy(code) ?? TeamFailed,
    };
    /// <summary>2د: his stop reached the department.</summary>
    public const string TeamStopped = "تمام، وقّفت شغل قسم البحث.";
    /// <summary>2د: the ten questions are over.</summary>
    public static string ExamDone(int score) => $"خلص امتحان قسم البحث: {Num(score)} من 10.";
    /// <summary>2هـ-1 Task 6: his button started the security department's ten questions (her own local brain, a few minutes).</summary>
    public const string SecurityExamStarted = "تمام، رح امتحن قسم الأمن هلق، بياخد كم دقيقة.";
    /// <summary>2هـ-1 Task 6: another exam (research or security) is already running.</summary>
    public const string SecurityExamBusy = "في امتحان شغّال هلق، استنى يخلص.";
    /// <summary>2هـ-1 Task 6: the security exam runs on her local brain only, and none is ready.</summary>
    public const string SecurityExamNoBrain = "هلق ما في عقل محلي جاهز للامتحان.";
    /// <summary>2هـ-1 Task 6: the security exam is over.</summary>
    public static string SecurityExamDone(int score) => $"خلص امتحان قسم الأمن: {Num(score)} من 10.";
    /// <summary>2د spec §4.6: the leaders' meeting is over; <paramref name="written"/> of its <paramref name="made"/> suggestions reached the box.</summary>
    public static string MeetingLine(int written, int made) => written == made
        ? $"خلص اجتماع القادة، في {Num(written)} اقتراحات بالصندوق"
        : "خلص اجتماع القادة، بس ما قدرت حط الاقتراحات بالصندوق، هيّاهن بتقرير الاجتماع.";
    /// <summary>2د: his «في غلط» on a report was written down.</summary>
    public const string WrongNoted = "تمام، سجّلت إنو في غلط.";

    /// <summary>How long, in words: «40 دقيقة» under an hour, else whole hours rounded up («ساعة»، «ساعتين»، «3 ساعات»).</summary>
    public static string Span(int minutes)
    {
        if (minutes < 60) return $"{Num(minutes)} دقيقة";
        var hours = (minutes + 59) / 60;
        return hours switch { 1 => "ساعة", 2 => "ساعتين", _ => $"{Num(hours)} ساعات" };
    }
    /// <summary>Spec §7: the online quota ran out inside the job and the local brain could not take it.</summary>
    public const string ResearchPaused = "خلصت حصة اليوم المجانية، بكمّل بكرا إذا بدك";
    /// <summary>Spec §7.1: the big brain could not load for a local job — «منرجع لـ بكرا، وبتقلّه ليش».</summary>
    public const string ResearchLocalFailed = "ما قدرت شغّل عقلي الكبير للبحث، بكمّل بكرا إذا بدك";
    /// <summary>Spec §5.1 / §10: «هيرمز» is off in the settings (only he turns it on): nothing was sent.</summary>
    public const string ResearchOff = "هيرمز موقّف من الإعدادات، فما بعتت البحث.";
    /// <summary>Spec §5.1 / §13: Hermes does not answer; the job waits in the queue.</summary>
    public const string ResearchDown = "هيرمز مو شغّال هلق، حطّيت البحث بالدور وببلش أول ما يرجع.";
    /// <summary>0.28 Task 0b: why a research waits, each said once, with where he fixes it.</summary>
    public const string ResearchNoHermes = "ما لقيت برنامج هيرمز على جهازك، فالبحث ناطر. لما تنزّله ببلّش لحالي؛ ومفاتيحه بصفحة «هيرمز» بالإعدادات.";
    public const string ResearchNotStarted = "جرّبت شغّل هيرمز وما اشتغل، فالبحث ناطر. شوف حالته بصفحة «هيرمز» بالإعدادات، وأنا بجرّب كمان مرة بعد شوي.";
    public const string ResearchSlowNet = "النت بطيء كتير هلق، وما بدي ضيّع حصتك عالفاضي. البحث ناطر، وببلّش فيه أول ما يتحسّن.";
    /// <summary>0.32: «محلي فقط» is on and her big brain cannot do it here, or there is no brain to research with.</summary>
    public const string ResearchLocalOnly = "«محلي فقط» شغّال، وناقصني عقلي الكبير مع مفتاحه لأبحث محلي، فالبحث ناطر هلق. بكمّل أول ما تطفّيه.";
    public const string ResearchNoBrain = "ما عندي شي ابحث فيه هلق: بدها مفتاح هيرمز أونلاين، أو عقلي الكبير مع مفتاحه.";
    public const string ResearchLocalBusy = "عقلي الكبير مو فاضي هلق، بكمّل لما يفضى مكان بالرام.";
    /// <summary>0.32: the reminder was not written; the reminders' file does not open and was kept aside.</summary>
    public const string ReminderNotSaved = "ما قدرت احفظ التذكير هلق، جرّب بعد شوي.";
    public const string RemindersDamaged = "ملف تذكيراتي انخرب. حطّيته عجنب وبلّشت واحد جديد. إذا كان عندك تذكير مهم ارجع قلّي ياه.";
    /// <summary>The pages that did not answer were asked again and some answered now (<paramref name="confirmed"/>: options newly verified).</summary>
    public static string ResearchRechecked(int confirmed) => confirmed > 0
        ? $"رجعت فحصت الصفحات يلي ما كانت عم تفتح، وتأكدت من {Num(confirmed)} كمان. حدّثت البطاقة ✔"
        : "رجعت فحصت الصفحات يلي ما كانت عم تفتح، وحدّثت البطاقة.";
    public const string ResearchStopped = "وقّفت البحث.";
    /// <summary>«احفظ التقرير»: the folder only, never the file's name.</summary>
    public const string ResearchSaved = "حفظت التقرير بمجلد «بحث» بالمستندات 📄";

    /// <summary>Spec §7: too little of today's online quota left at the start, and her local brain cannot take it: she asks.</summary>
    public const string ResearchQuotaShort = "ما ضل حصة كافية اليوم. بدك ياها بكرا الصبح (بعد 03:00)؟";
    /// <summary>Spec §7's two answers. «إي بكرا» keeps the job paused (it starts again when the day turns); «لأ» stops it.</summary>
    public const string ResearchTomorrow = "إي بكرا", ResearchNotTomorrow = "لأ";
    public const string ResearchTomorrowOk = "تمام، ببلّش فيها بكرا الصبح.";
    /// <summary>research.start when the quota is already short: no «بخبرك لما تخلص» (she asks about tomorrow next).</summary>
    public const string ResearchQueued = "حطّيت سؤالك بالدور 🔎";

    /// <summary>The «بكرا؟» question for a paused job's code (spec §7, §7.1); null for any other code.</summary>
    public static string? ResearchQuotaAsk(string? code) => code switch
    {
        "quota-short" => ResearchQuotaShort,
        "quota" => ResearchPaused,
        "local-failed" => ResearchLocalFailed,
        _ => null,
    };

    /// <summary>«فشلت لأنو…» with the reason in her words (job error codes only; Hermes' own words never).</summary>
    public static string ResearchFailed(string? code) => "فشلت لأنو " + (code switch
    {
        "loop" or "velocity" => "علقت بحلقة",
        "quota" or "quota-short" => "خلصت حصة اليوم",
        "down" or "not-started" => "هيرمز مو شغّال",
        "no-hermes" => "ما لقيت هيرمز على جهازك",
        "slow-net" => "النت بطيء كتير",
        "key-bad" => "مفتاح هيرمز مو مزبوط",
        "missing-profile" => "ملف البحث مو موجود عند هيرمز",
        "tools-extra" or "tools-empty" => "أدوات ملف البحث مو مزبوطة",
        "no-runs" => "هيرمز ما بيدعم المهام",
        "approval" => "هيرمز طلب إذن لشي برّا البحث",
        "bad-report" or "bad-output" => "التقرير مو مرتّب",
        "killed" => "انطفى هيرمز من الإعدادات",
        "local-failed" => "ما قدرت شغّل عقلي الكبير",
        "local-only" => "«محلي فقط» شغّال",
        "no-brain" => "ما عندي عقل ابحث فيه",
        "local-busy" => "ما في مكان لعقلي الكبير بالرام",
        _ => "هيرمز ما زبط معه بعد كم محاولة",
    }) + ".";

    /// <summary>«اختار هاد» in «شو عملت اليوم»: ids only (the job and the option), never a title or his question.</summary>
    public static string ResearchDecided(string jobId, string option) => $"سجّلت قرارك بالبحث {Iso(jobId)}: الخيار {Iso(option)}";

    /// <summary>0.20: an MCP tool that answered with an error (its words are on the card above her line).</summary>
    public static string ToolErrored(string tool) => $"{Iso(McpParts(tool).Tool)} رجّعت غلط، شوف الكرت فوق";

    /// <summary>0.20: her lines one after another — «، » between plain ones, a space after one that already ends
    /// (. ! ? … ؟ or an emoji), never ".،".</summary>
    public static string Join(IEnumerable<string> parts)
    {
        var b = new System.Text.StringBuilder();
        foreach (var raw in parts)
        {
            var p = raw.Trim();
            if (p.Length == 0) continue;
            if (b.Length > 0)
            {
                while (b.Length > 0 && b[^1] == '،') b.Length--;
                b.Append(Ends(b) ? " " : "، ");
            }
            b.Append(p);
        }
        return b.ToString();
    }

    private static bool Ends(System.Text.StringBuilder b)
    {
        var s = b.ToString().TrimEnd('\u2069', '\uFE0F');
        if (s.Length == 0) return true;
        char c = s[^1];
        return c is '.' or '!' or '?' or '…' or '؟' || char.IsSurrogate(c) || char.GetUnicodeCategory(c) == UnicodeCategory.OtherSymbol;
    }

    /// <summary>Her line after a Mind-side tool ran well (the card beside it shows the tool's own output).</summary>
    public static string MindDone(ToolSpec spec) =>
        spec.Name == MediaTools.Image.Name ? "رسمتلك ياها 🎨" : spec.Name == MediaTools.Voice.Name ? "عملتلك الملف الصوتي 🎙️" : $"هاد اللي رجّعته {Iso(McpParts(spec.Name).Tool)}.";

    /// <summary>A Latin name inside her Arabic line, isolated (FSI…PDI) so punctuation stays where it belongs (no «» around
    /// it: mirrored guillemets beside a Latin run came out reversed in the chat).</summary>
    public static string Iso(string name) => "\u2068" + name + "\u2069";

    /// <summary><c>mcp.&lt;slug&gt;.&lt;tool&gt;</c> → (slug, tool).</summary>
    public static (string Server, string Tool) McpParts(string name)
    {
        var parts = name.Split('.', 3);
        return parts.Length == 3 ? (parts[1], parts[2]) : ("", name);
    }

    public static string Num(int n) => Digits.Shown(n.ToString(CultureInfo.InvariantCulture));

    /// <summary>The line for a call that ran (data = a read tool's result, as the engine reports it).</summary>
    public static string Done(ToolCall call, string? data = null)
    {
        var a = call.Args;
        string? S(string k) => a.ValueKind == JsonValueKind.Object && a.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        int? I(string k) => a.ValueKind == JsonValueKind.Object && a.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : null;
        return call.Tool switch
        {
            "timer.start" => $"شغّلت مؤقت {Sahar.Core.Tools.TimerInput.Words(ToolRegistry.TimerLength(a) ?? TimeSpan.Zero)}",
            "timer.cancel" => "وقّفت المؤقت",
            "reminder.set" when I("inMinutes") is { } m => $"رح ذكّرك بعد {Num(m)} دقيقة",
            "reminder.set" => $"رح ذكّرك الساعة {Digits.Shown(S("at") ?? "")}",
            "note.save" => "حفظت ملاحظة",
            "watch.add" => $"رح راقبلك «{Iso(Clip(S("label") ?? "الصفحة", 60))}» وخبّرك إذا نزل شي جديد",
            "watch.stop" => "وقّفت مراقبة الصفحة",
            "note.open" => "فتحتلك الملاحظات",
            "hush.on" when I("minutes") is { } m => $"رح اسكت {Num(m)} دقيقة",
            "hush.on" => "سكتّ لحد ما تقلّي",
            "hush.off" => "رجعت احكي",
            "sleep.hide" => $"رح غيب {Num(I("minutes") ?? 60)} دقيقة",
            "game.start" => $"بلّشنا {Games.GetValueOrDefault(S("game") ?? "", "لعبة")}",
            "games.open" => "فتحت الألعاب",
            "move.play" => Move(S("move")),
            "prayer.open" => "فتحت أوقات الصلاة",
            "music.control" => S("op") switch
            {
                "pause" => "وقّفت الموسيقى",
                "next" => "حطّيت الغنية الجاية",
                "prev" => "رجعت للغنية اللي قبل",
                _ => "كبست تشغيل/إيقاف",
            },
            "quran.open" => "فتحت القرآن",
            "quran.stop" => "وقّفت القرآن",
            "settings.set" => Setting(S("key"), a),
            "memory.remember" => "سجّلتها لتأكّدها إنت بـ«عنك»",
            "goal.add" => "حطّيت الهدف لتأكّده إنت بـ«عنك»",
            "memory.forget" => "تمام، شطبتها وحطيتها بالأرشيف",
            "memory.about" => "قلتلك شو بعرف",
            "shelf.open" => "فتحت رفّي",
            "shelf.tidy" => "رتّبت رفّي",
            "shelf.clear" => "فضّيت رفّي",
            "prayer.next" or "music.now" or "weather.now" or "claude.status" or "watch.list" or "security.week" => data is null ? "شفت" : Digits.Shown(data),
            // 0.23 hands (the engine's own summary names what really opened; these are the fallbacks and the log's words)
            "app.open" => $"فتحتلك {Iso(S("name") ?? "البرنامج")}",
            "web.search" => "فتحتلك البحث 🔎",
            "web.open" => "فتحتلك الرابط",
            "file.open" => "فتحتلك الملف",
            "system.volume" => S("op") switch
            {
                "up" => "علّيت الصوت", "down" => "وطّيت الصوت", "mute" => "كتمت الصوت", "unmute" => "رجّعت الصوت",
                _ => $"حطّيت الصوت على {Num(I("level") ?? 0)}%",
            },
            "system.brightness" => S("op") switch
            {
                "up" => "علّيت السطوع", "down" => "وطّيت السطوع", _ => $"حطّيت السطوع على {Num(I("level") ?? 0)}%",
            },
            "window.switch" => $"جبتلك {Iso(S("app") ?? "")} لقدّام",
            "window.minimize" => $"صغّرت {Iso(S("app") ?? "")}",
            "window.maximize" => $"كبّرت {Iso(S("app") ?? "")}",
            "clipboard.write" => "نسختلك ياه عالحافظة 📋",
            "note.file" => "كتبتلك الملف بمجلدي",
            "app.close" => $"سكّرت {Iso(S("app") ?? "")}",
            "text.type" => $"كتبت النص بـ {Iso(S("app") ?? "")}",
            "downloads.tidy" => "رتّبت التنزيلات",
            "system.lock" => "قفلت الجهاز 🔒",
            "system.sleep" => "رح نيّم الجهاز 💤",
            "app.list" or "file.find" or "clipboard.read" or "system.battery" or "system.network" => data is null ? "شفت" : Digits.Shown(data),
            "image.make" => "رسمتلك صورة",
            "voice.make" => "عملتلك ملف صوتي",
            ResearchTool.Name => "بعتت سؤال بحث لهيرمز 🔎",
            DeptTools.Name => "بعتت طلب لقسم البحث، رح يوصلك تقرير 📑",
            _ when call.Tool.StartsWith("mcp.", StringComparison.Ordinal) => $"شغّلت {Iso(McpParts(call.Tool).Tool)}",
            _ => "عملتها",
        };
    }

    /// <summary>0.15.0: one short line per move (her bubble confirms it after the card closed).</summary>
    private static string Move(string? move) => move switch
    {
        "dance" => "رقصتلك", "stretch" => "تمطّيت", "hop" => "نطّيت",
        "butterfly" => "عم الحق الفراشة 🦋", "moon" => "عم العب بالقمر 🌙", "moon-toss" => "عم ارمي القمر والقطو 🌙",
        "walk" => "عم اتمشّى عالشريط", "fly" => "عم طير شوي ✨", "wave" => "عم طير متل الموجة 🌊", "wander" => "عم لفّ شوي",
        "celebrate" => "عم احتفل 🎉", "curious" => "عم اتفرّج", "peek" => "عم طلّ من تحت", "perch" => "قعدت فوق نافذة",
        "hop-icons" => "عم نطّ عالأيقونات", "hop-windows" => "عم نطّ عالنوافذ", "orbit" => "عم دور حوالين الماوس",
        "follow" => "عم الحق الماوس", "hide-window" => "تخبّيت ورا نافذة", "breathe" => "عم اتنفّس بهدوء",
        "yawn" => "تثاوبت 🥱", "scratch" => "عم حكّ راسي", "watch" => "عم اتطلّع فيك",
        _ => "نطّيت",
    };

    /// <summary>Her Ask question («إي» / «لا»), e.g. «شغّل الطقس؟». 2ب: a waiting tool's question says what it will do with
    /// its content, clipped to <see cref="BoxValueMax"/> (it is the line in «الصندوق», where two notes must read apart);
    /// <paramref name="page"/> is the label of the page a <c>watch.stop</c> number points at.</summary>
    public static string Question(ToolCall call, string? page = null)
    {
        var a = call.Args;
        if (call.Tool == "settings.set" && a.ValueKind == JsonValueKind.Object && a.TryGetProperty("key", out var k) && k.ValueKind == JsonValueKind.String)
        {
            var key = k.GetString()!;
            bool? on = a.TryGetProperty("value", out var v) && v.ValueKind is JsonValueKind.True or JsonValueKind.False ? v.GetBoolean() : null;
            var name = Keys.GetValueOrDefault(key, key);
            return on switch { true => $"شغّل {name}؟", false => $"طفي {name}؟", _ => $"غيّر {name}؟" };
        }
        var line = Done(call);
        string? S(string k) => a.ValueKind == JsonValueKind.Object && a.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        return call.Tool switch
        {
            // 0.23 hands that always ask (spec §10.6): what exactly will happen, in his words.
            "app.close" => $"بسكّر {Iso(S("app") ?? "")}؟ (إذا في شي مو محفوظ، البرنامج رح يسألك)",
            "text.type" => $"بكتب هالنص بـ {Iso(S("app") ?? "")}؟\n«{Clip(ToolOutput.Sanitize(S("text") ?? "").Replace('\n', ' '), 120)}»",
            "downloads.tidy" => "برتّب التنزيلات بمجلدات حسب النوع؟ (نقل بس، ما بمسح شي)",
            "system.lock" => "بقفل الجهاز؟",
            "system.sleep" => "بحطّ الجهاز بوضع النوم؟",
            "web.open" => $"هالرابط مو إنت يلي بعتّه، بفتحه؟\n{Iso(Clip(S("url") ?? "", 120))}",
            "watch.add" => $"هالرابط مو إنت يلي بعتّه، براقب «{Iso(Short(S("label") ?? "الصفحة"))}»؟\n{Iso(Clip(S("url") ?? "", BoxValueMax))}",
            "watch.stop" => page is null ? "بوقّف مراقبة الصفحة؟" : $"بوقّف مراقبة «{Iso(Short(page))}»؟",
            "note.save" => $"بحفظ هالملاحظة: «{Iso(Short(S("text") ?? ""))}»؟",
            "reminder.set" => $"{line.Replace("رح ذكّرك", "بذكّرك")}: «{Iso(Short(S("text") ?? ""))}»؟",
            "memory.forget" => $"بنسى «{Iso(Short(S("text") ?? ""))}» هلق؟ (بتنشطب وبتروح عالأرشيف)",
            "memory.about" => $"بقلّك شو بعرف عن «{Iso(Short(S("topic") ?? ""))}»؟",
            "shelf.tidy" => "برتّب رفّي؟",
            "watch.list" => "بشوف شو الصفحات يلي عم راقبهن؟",
            "shelf.clear" => "فضّي رفّي؟",
            "hush.on" => "بسكت شوي؟",
            "sleep.hide" => "بغيب شوي؟",
            "quran.open" => "بفتحلك القرآن؟",
            "note.open" => "بفتحلك الملاحظات؟",
            "prayer.next" => "بشوف إيمتى الصلاة الجاية؟",
            "security.week" => "بشوف شو صار بالأمن هالأسبوع؟",
            "music.now" => "بشوف شو عم يشتغل هلق؟",
            "weather.now" => "بشوف الطقس؟",
            "claude.status" => "بشوف حالة Claude Code؟",
            "app.list" => "بشوف شو البرامج المفتوحة؟",
            "file.find" => $"بدوّر على ملف {Iso(Clip(S("name") ?? "", 60))}؟",
            "clipboard.read" => "بقرا يلي منسوخ بالحافظة؟",
            "system.battery" => "بشوف البطارية؟",
            "system.network" => "بشوف إذا النت شغّال؟",
            "web.search" => $"ببحث بالمتصفح؟\n«{Clip(ToolOutput.Sanitize(S("query") ?? "").Replace('\n', ' '), 120)}»",
            "app.open" => $"بفتحلك {Iso(S("name") ?? "")}؟",
            DeptTools.ExamName => "بدك امتحن قسم البحث هلق؟ رح ياخد ساعات وبيصرف من حصة هيرمز.",
            _ => $"بعمل هيك؟ ({line})",
        };
    }

    public const int BoxValueMax = 60;

    /// <summary>His content inside her question: one clean line, at most <see cref="BoxValueMax"/> characters.</summary>
    private static string Short(string s) => Clip(ToolOutput.Sanitize(s).Replace('\n', ' ').Replace('\t', ' ').Trim(), BoxValueMax);

    private static string Clip(string s, int max) => s.Length <= max ? s : s[..(char.IsHighSurrogate(s[max - 2]) ? max - 2 : max - 1)] + "…";

    private static string Setting(string? key, JsonElement a)
    {
        var v = a.ValueKind == JsonValueKind.Object && a.TryGetProperty("value", out var x) ? x : default;
        if (key == "size" && v.ValueKind == JsonValueKind.String)
            return v.GetString()?.ToLowerInvariant() switch { "large" => "كبّرت حجمي", "small" => "صغّرت حجمي", _ => "رجّعت حجمي الوسط" };
        var name = key is null ? "إعداد" : Keys.GetValueOrDefault(key, key);
        return v.ValueKind switch
        {
            JsonValueKind.True => $"شغّلت {name}",
            JsonValueKind.False => $"طفيت {name}",
            _ => $"غيّرت {name}",
        };
    }
}
