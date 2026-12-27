using System.Text;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Mind.Persona;

/// <summary>
/// 0.22 «شو بقدر هلق» (bugs 15/20; spec 2026-11-30 persona-capabilities): what she can really do in this turn — the
/// announced tools (engine, MCP, media) and the active brain (<see cref="Online"/> = the provider's name, null = her
/// local brain). <see cref="Block"/> writes it fresh for every turn (never by hand), with this version's fixed «ما بقدر
/// هلق» list (it shrinks as she gains abilities): a quoted data block of at most <see cref="MaxChars"/>; MCP servers by
/// name (slug) only, never a tool's description. Pure.
/// </summary>
public sealed record Abilities(IReadOnlyList<ToolSpec> Tools, string? Online)
{
    /// <summary>0.23: 350 → 520 (her hands joined the list); 0.24: 600 (her eyes); 0.27: 680 (research's own line);
    /// 0.32.1: 900 («افتحي ودوّري»'s line); 2هـ-1: 920 (أرقام الأمن); 2هـ-2: 980 (أنسى شغلة، شو بعرف عنك).</summary>
    public const int MaxChars = 1020;

    /// <summary>0.24 Mark I-b: her eyes can see (the projector is on this PC and her brain fits it): «شو عالشاشة؟».</summary>
    public bool EyesReady { get; init; }
    /// <summary>0.24: «عيوني» is on too: a glance at his front window every 1–2 minutes.</summary>
    public bool EyesOn { get; init; }
    public const string Open = "<<شو بقدر هلق — بيانات>>", Close = "<</شو بقدر هلق>>";

    /// <summary>0.23's limits (Mark I-a: she opens apps and files now; deleting stays a can't forever — she says where it is
    /// and he deletes it himself; no messages; no screen until I-b).</summary>
    private static string Cannot(bool her, bool eyes) => "ما بقدر هلق: أحذف شي (" + (her ? "بقلّها وينه وهي بتحذفه" : "بقلّو وينه وهو بيحذفه") + ")، أبعت رسائل"
        + (eyes ? "." : "، أشوف الشاشة هلق (بشوفها لما " + (her ? "تشغّلي" : "تشغّل") + " «عيوني» ويكون عقلي المحلي هو يلي بشوف).");

    /// <summary>0.24 her eyes, in his words (only what is true now).</summary>
    private static string? Eyes(Abilities a, bool her) => !a.EyesReady ? null
        : a.Online is { Length: > 0 } ? "- عندي عيون بعقلي المحلي: «شو على الشاشة؟»، «شو شايفة؟»، «شوفي الشاشة» بشوفها هونيك، مو بالأونلاين"   // 0.26.1 (#10): the online brain never denies them
        : a.EyesOn ? "- عيوني: بطلّع عالشباك يلي " + (her ? "قدّامها" : "قدّامو") + " كل شوي بعقلي المحلي (الصورة ما بتنحفظ ولا بتطلع)، و«شو على الشاشة؟»/«شو شايفة؟»/«شوفي الشاشة» لما " + (her ? "تطلب" : "يطلب")
        : "- «شو على الشاشة؟»/«شو شايفة؟»/«شوفي الشاشة» لما " + (her ? "تطلب" : "يطلب") + " (بعقلي المحلي)";

    /// <summary>0.23 her hands, in his words: what she just does, then what needs his yes each time.</summary>
    private static readonly (string Tool, string Words)[] Hands =
    [
        ("app.open", "أفتح برامج"), ("web.search", "أبحث بالويب"), ("web.open", "أفتح روابط"), ("file.find", "ألاقي ملفات وأفتحها"),
        ("system.volume", "الصوت"), ("system.brightness", "السطوع"), ("window.switch", "الشبابيك"), ("clipboard.read", "الحافظة"),
        ("note.file", "ملف بمجلدي"), ("system.battery", "البطارية والنت"),
    ];

    private static readonly (string Tool, string Words)[] AskHands =
    [
        ("app.close", "أسكّر برامج"), ("text.type", "أكتب ببرامج تانية"), ("downloads.tidy", "أرتّب التنزيلات"), ("system.lock", "أقفل الجهاز أو نيّمه"),
    ];

    // Her abilities in his words, by tool, in the order she says them.
    private static readonly (string Tool, string Male, string Female)[] Things =
    [
        ("timer.start", "مؤقت", "مؤقت"), ("reminder.set", "تذكير", "تذكير"), ("note.save", "ملاحظات", "ملاحظات"), ("watch.add", "مراقبة صفحات", "مراقبة صفحات"),
        ("prayer.next", "أوقات الصلاة", "أوقات الصلاة"), ("security.week", "أرقام الأمن", "أرقام الأمن"), ("quran.open", "القرآن", "القرآن"),
        ("music.control", "الموسيقى (تشغيل/وقف/التالي)", "الموسيقى (تشغيل/وقف/التالي)"), ("weather.now", "الطقس", "الطقس"),
        ("claude.status", "حالة Claude Code", "حالة Claude Code"), ("shelf.open", "رفّي", "رفّي"),
        ("memory.forget", "أنسى شغلة", "أنسى شغلة"), ("memory.about", "شو بعرف عنك", "شو بعرف عنك"),
    ];

    private static readonly (string Tool, string Male, string Female)[] Play =
    [
        ("game.start", "ألعاب معه", "ألعاب معها"), ("move.play", "حركاتي", "حركاتي"), ("hush.on", "إسكات حالي", "إسكات حالي"),
        ("sleep.hide", "اختفي شوي", "اختفي شوي"),
    ];

    private const string Find = "- بفتحلك أي برنامج أو موقع بتسمّيه («افتحي يوتيوب»)، وبدوّر بالنت وبجاوبك مع روابط («دوّري على …»، «… بكرومي»)، وبقرالك الصفحة المفتوحة بكروم («شو مكتوب بهالصفحة؟»).";

    public static string Block(Abilities a, bool her)
    {
        var names = a.Tools.Select(t => t.Name).ToHashSet(StringComparer.Ordinal);
        List<string> Pick((string Tool, string Male, string Female)[] list) =>
            list.Where(x => names.Contains(x.Tool)).Select(x => her ? x.Female : x.Male).ToList();
        var things = Pick(Things);
        var play = Pick(Play);
        var hands = Hands.Where(x => names.Contains(x.Tool)).Select(x => x.Words).ToList();
        var askHands = AskHands.Where(x => names.Contains(x.Tool)).Select(x => x.Words).ToList();
        var media = new List<string>();
        if (names.Contains(MediaTools.Image.Name)) media.Add("رسم صورة");
        if (names.Contains(MediaTools.Voice.Name)) media.Add("مقطع صوت");
        bool asks = a.Tools.Any(t => t.Source == ToolSource.Media && t.Grant != ToolGrant.Always);
        var servers = a.Tools.Where(t => t.Source == ToolSource.Mcp).Select(t => Slug(t.Name)).Where(s => s.Length > 0)
            .Distinct(StringComparer.Ordinal).ToList();
        string brain = "- عقلي هلق: " + (a.Online is { Length: > 0 } p ? "أونلاين (" + PromptParts.Quote(p) + ")" : "محلي");

        string Build(int keepServers)
        {
            var b = new StringBuilder(Open).Append('\n');
            if (things.Count + play.Count + hands.Count + askHands.Count + media.Count + servers.Count == 0 && !names.Contains(ResearchTool.Name)) b.Append("- (ما في أدوات هلق: بس حكي)\n");
            if (things.Count > 0) b.Append("- ").Append(string.Join("، ", things)).Append('\n');
            if (play.Count > 0) b.Append("- ").Append(string.Join("، ", play)).Append('\n');
            if (hands.Count > 0) b.Append("- ").Append(string.Join("، ", hands)).Append('\n');
            if (names.Contains("app.open")) b.Append(Find).Append('\n');   // 0.32.1 «افتحي ودوّري»: the engine's, with her hands
            if (names.Contains(ResearchTool.Name)) b.Append("- بحث موثّق بهيرمز لسؤال كبير (بياخد دقايق)، والنتيجة بطاقة بعدين\n");   // 0.27 live bug 4; 0.32.1 (spec §12, review I5): «ابحثيلي» is the quick search, «ادخلي أعمق» her own dig
            if (names.Contains(CoreTool.Name)) b.Append("- شي جاهز من النت (مقارنة، جدول، ملف، قايمة، خطة): فريقي، team.take. تقرير من قسم البحث إذا سمّاه: dept.ask\n");   // 26/12 «القلب»
            else if (names.Contains(DeptTools.Name)) b.Append("- تقرير مرتّب بمصادر من قسم البحث لسؤال كبير: dept.ask، والسؤال السريع بيضل research.start\n");
            if (askHands.Count > 0) b.Append("- ").Append(her ? "بس بطلبها: " : "بس بطلبه: ").Append(string.Join("، ", askHands)).Append('\n');
            if (media.Count > 0) b.Append("- ").Append(string.Join("، ", media)).Append(asks ? (her ? " (بعد موافقتها)" : " (بعد موافقته)") : "").Append('\n');
            if (servers.Count > 0 && keepServers > 0)
                b.Append("- أدوات مربوطة: ").Append(string.Join("، ", servers.Take(keepServers))).Append(keepServers < servers.Count ? "، …" : "").Append('\n');
            else if (servers.Count > 0) b.Append("- أدوات مربوطة: …\n");
            if (Eyes(a, her) is { } eyes) b.Append(eyes).Append('\n');
            b.Append(brain).Append('\n').Append(Cannot(her, a.EyesReady)).Append('\n').Append(Close);
            return b.ToString();
        }
        for (int keep = servers.Count; keep >= 0; keep--)
        {
            var text = Build(keep);
            if (text.Length <= MaxChars) return text;
        }
        // Never reached with 0.22's lists (≈ 300 characters with every tool): keep the markers, cut the middle.
        var all = Build(0);
        int body = MaxChars - Close.Length - 2;
        return all[..body] + "…\n" + Close;
    }

    /// <summary>The server's name in an MCP tool's qualified name <c>mcp.&lt;slug&gt;.&lt;tool&gt;</c>.</summary>
    private static string Slug(string qualified)
    {
        var parts = qualified.Split('.');
        return parts.Length >= 3 && parts[0] == "mcp" ? PromptParts.Quote(parts[1]) : "";
    }
}
