using Sahar.Core.Mind.Voice;

namespace Sahar.Core.Mind.Self;

/// <summary>Works | he switched it off, or it waits for him: no fault | broken, with what he can do | nobody could say.</summary>
public enum SelfState { Good, Off, Bad, Unknown }

/// <summary>One part of her. <see cref="Name"/>: the part alone («السمع»); <see cref="Text"/>: how it is now.</summary>
public sealed record SelfLine(string Id, string Name, SelfState State, string Text, string? Fix = null);

/// <summary>What the engine gathered this moment: codes and numbers only, never his words, a file's name or a key. Null: her Mind did not say.</summary>
public sealed record SelfFacts
{
    public bool MindOn { get; init; }
    public bool MindAnswers { get; init; }
    public bool HasModel { get; init; }
    /// <summary>His chat uses the online brain: a missing local one is then no fault, a missing key is.</summary>
    public bool ChatsOnline { get; init; }
    /// <summary>The code her last turn ended with, when it ended badly.</summary>
    public string? LastError { get; init; }
    public bool LocalOnly { get; init; }
    public string? Ear { get; init; }
    public bool EarReady { get; init; }
    public bool? GroqKey { get; init; }
    public int? OnlineKeys { get; init; }
    public bool OnlineOut { get; init; }
    public bool Net { get; init; }
    public bool EyesOn { get; init; }
    public bool? EyesReady { get; init; }
    public bool ResearchOn { get; init; }
    public bool? ResearchKey { get; init; }
    public string? ResearchCheck { get; init; }
    public bool MemoryOk { get; init; }
    public bool Learns { get; init; }
    public int? FreeGb { get; init; }
    public string Version { get; init; } = "";
    public string? Newer { get; init; }
    public bool PlanWaits { get; init; }
}

/// <summary>
/// «افحصي حالك»: every part of her, what is broken first with what he can do about it. Pure: it only reads facts, so it says the same with
/// her brain asleep or gone. 27/12: his microphone was muted in Windows for two days and nobody knew.
/// </summary>
public static class SelfCheck
{
    public const int LowDiskGb = 5;

    public static IReadOnlyList<SelfLine> Of(SelfFacts f)
    {
        bool silent = f.MindOn && !f.MindAnswers;   // one fault, said once: what only her Mind knows is then unknown
        List<SelfLine> all = [Ear(f, silent), Voice(f, silent), Brain(f), Online(f, silent), Net(f), Eyes(f, silent), Research(f, silent), Memory(f), Disk(f), Version(f)];
        if (f.PlanWaits) all.Add(new("plan", "خطة", SelfState.Off, "في خطة عم تستنى جوابك", "بتلاقيها بـ«الصندوق»."));
        return all;
    }

    private static SelfLine Ear(SelfFacts f, bool silent)
    {
        SelfLine L(SelfState s, string text, string? fix = null) => new("ear", "السمع", s, text, fix);
        if (!f.MindOn) return L(SelfState.Off, "السمع مطفي مع عقلي");
        if (silent || f.Ear is null) return L(SelfState.Unknown, "ما عرفت كيف السمع");
        return f.Ear switch
        {
            EarPhase.Muted => L(SelfState.Bad, "المايك مكتوم من ويندوز", "افتح صوتو من إعدادات الصوت بويندوز."),
            EarPhase.MicError => L(SelfState.Bad, "ما عم لاقي مايك", "وصّل مايك، أو اسمحلي فيه من إعدادات الخصوصية بويندوز."),
            _ when !f.EarReady => L(SelfState.Bad, "ملفات السمع ناقصة", "نزّلها من إعداداتي، صفحة «الاستماع»."),
            EarPhase.Off => L(SelfState.Off, "ما عم اسمع إلا لما تكبس الاختصار"),
            _ => L(SelfState.Good, "السمع شغّال"),
        };
    }

    private static SelfLine Voice(SelfFacts f, bool silent)
    {
        SelfLine L(SelfState s, string text, string? fix = null) => new("voice", "صوتي", s, text, fix);
        if (f.LocalOnly) return L(SelfState.Off, "بكتب بس، لأن صوتي بدو نت و«محلي فقط» شغّال");
        if (silent || f.GroqKey is null) return L(SelfState.Unknown, "ما عرفت كيف صوتي");
        return f.GroqKey == true ? L(SelfState.Good, "صوتي جاهز") : L(SelfState.Bad, "ما عندي صوت، ناقصو مفتاح", "حطّ مفتاح Groq من إعداداتي، صفحة «العقل أونلاين».");
    }

    private static SelfLine Brain(SelfFacts f)
    {
        SelfLine L(SelfState s, string text, string? fix = null) => new("brain", "عقلي", s, text, fix);
        if (!f.MindOn) return L(SelfState.Off, "عقلي مطفي");
        if (!f.MindAnswers) return L(SelfState.Bad, "عقلي ما عم يجاوب", "سكّرني وافتحني من جديد.");
        if (!f.HasModel) return f.ChatsOnline ? L(SelfState.Off, "ما في عقل محلي، عم جاوبك من الأونلاين") : L(SelfState.Bad, "ما عندي عقل محلي", "نزّل واحد من إعداداتي، صفحة «النماذج».");
        if (f.LastError == "timeout") return L(SelfState.Bad, "عقلي تأخّر آخر مرة وما لحّق يجاوب", "احكيلي شي. أول جواب بعد ما فيق بيطوّل، وبعدها بسرّع.");
        return L(SelfState.Good, "عقلي جاهز");
    }

    private static SelfLine Online(SelfFacts f, bool silent)
    {
        SelfLine L(SelfState s, string text, string? fix = null) => new("online", "العقل الأونلاين", s, text, fix);
        if (f.LocalOnly) return L(SelfState.Off, "العقل الأونلاين مسكّر، «محلي فقط» شغّال");
        if (silent || f.OnlineKeys is null) return L(SelfState.Unknown, "ما عرفت كيف العقل الأونلاين");
        if (f.OnlineKeys == 0) return f.ChatsOnline ? L(SelfState.Bad, "العقل الأونلاين بلا مفتاح", "حطّ مفتاح من إعداداتي، صفحة «العقل أونلاين».") : L(SelfState.Off, "العقل الأونلاين بلا مفتاح");
        return f.OnlineOut ? L(SelfState.Bad, "حصة العقل الأونلاين خلصت لليوم", "بترجع بكرا، ولهلق بجاوبك من المحلي.") : L(SelfState.Good, "العقل الأونلاين جاهز");
    }

    private static SelfLine Net(SelfFacts f) => f.Net ? new("net", "النت", SelfState.Good, "النت موصول")
        : new("net", "النت", SelfState.Bad, "ما في نت", "شوف الواي فاي أو الكبل.");

    private static SelfLine Eyes(SelfFacts f, bool silent)
    {
        SelfLine L(SelfState s, string text, string? fix = null) => new("eyes", "عيوني", s, text, fix);
        if (!f.EyesOn || !f.MindOn) return L(SelfState.Off, "عيوني مطفية");
        if (silent || f.EyesReady is null) return L(SelfState.Unknown, "ما عرفت كيف عيوني");
        return f.EyesReady == true ? L(SelfState.Good, "عيوني شغّالة") : L(SelfState.Bad, "عيوني مشغّلة بس ما عم تشوف", "كمّل ملفها من إعداداتي، صفحة «النماذج».");
    }

    private static SelfLine Research(SelfFacts f, bool silent)
    {
        SelfLine L(SelfState s, string text, string? fix = null) => new("research", "الباحث", s, text, fix);
        if (!f.ResearchOn || !f.MindOn) return L(SelfState.Off, "الباحث مطفي");
        if (silent) return L(SelfState.Unknown, "ما عرفت كيف الباحث");
        if (f.ResearchKey == false) return L(SelfState.Bad, "الباحث بلا مفتاح", "حطّو من إعداداتي، صفحة «شغلي».");
        return f.ResearchCheck switch
        {
            "ok" => L(SelfState.Good, "الباحث جاهز"),
            null => L(SelfState.Unknown, "الباحث لسا ما انفحص"),
            "key-bad" => L(SelfState.Bad, "مفتاح الباحث ما عم يمشي", "بدّلو من إعداداتي، صفحة «شغلي»."),
            _ => L(SelfState.Bad, "الباحث ما عم يجاوب", "اكبس «افحص هلق» بإعداداتي، صفحة «شغلي»."),
        };
    }

    private static SelfLine Memory(SelfFacts f)
    {
        SelfLine L(SelfState s, string text, string? fix = null) => new("memory", "ذاكرتي", s, text, fix);
        if (!f.MemoryOk) return L(SelfState.Bad, "ما عم اقدر افتح ذاكرتي", "لا تمسح شي. سكّرني وافتحني من جديد.");
        return f.Learns ? L(SelfState.Good, "ذاكرتي سليمة") : L(SelfState.Off, "ذاكرتي سليمة، بس ما عم اتعلّم من حكينا");
    }

    private static SelfLine Disk(SelfFacts f) => f.FreeGb is not { } gb ? new("disk", "القرص", SelfState.Unknown, "ما عرفت قديش فاضي بالقرص")
        : gb < LowDiskGb ? new("disk", "القرص", SelfState.Bad, $"القرص قرّب يتعبّى، باقي {gb} غيغا", "فضّي شوي مطرح، حتى ما يضيع شي عم احفظو.")
        : new("disk", "القرص", SelfState.Good, "في مطرح بالقرص");

    private static SelfLine Version(SelfFacts f) => f.Newer is { } n ? new("version", "نسختي", SelfState.Off, $"في نسخة جديدة مني {n}", "ثبّتها من «دوّر على تحديث».")
        : new("version", "نسختي", SelfState.Good, $"نسختي {f.Version}");

    /// <summary>The answer in his chat: the broken first, each with what he does; then what waits or is off; then what is fine, by name.</summary>
    public static string Say(IReadOnlyList<SelfLine> all)
    {
        List<SelfLine> Of(SelfState s) => [.. all.Where(l => l.State == s)];
        var bad = Of(SelfState.Bad);
        var said = new List<string>
        {
            bad.Count switch { 0 => $"كلو تمام، فحصت {all.Count(l => l.Id != "plan")} شغلات.", 1 => "في شغلة وحدة بدها تصليح:", 2 => "في شغلتين بدهن تصليح:", var n => $"في {n} شغلات بدهن تصليح:" },
        };
        said.AddRange(bad.Select(l => $"• {l.Text}. {l.Fix}"));
        if (Of(SelfState.Unknown) is { Count: > 0 } unknown) said.Add("ما قدرت اعرف: " + string.Join("، ", unknown.Select(l => l.Name)) + ".");
        var off = Of(SelfState.Off);
        said.AddRange(off.Where(l => l.Fix is not null).Select(l => $"• {l.Text}. {l.Fix}"));
        if (off.Where(l => l.Fix is null).ToList() is { Count: > 0 } quiet) said.Add("مطفي: " + string.Join("، ", quiet.Select(l => l.Name)) + ".");
        if (bad.Count > 0 && Of(SelfState.Good) is { Count: > 0 } good) said.Add("التمام: " + string.Join("، ", good.Select(l => l.Name)) + ".");
        return string.Join('\n', said);
    }
}
