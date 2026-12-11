using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Teams;

public sealed record TeamGrade(bool Pass, string? Code);

/// <summary>
/// 2د spec §4.4: the ten exam questions and the literal grader, in code (no mind judges). Q1–9: a summary, two sections and a
/// conclusion; every cite has a verified source; three sources at least; no digit or Latin word without a cite
/// (<see cref="TeamText.NeedsCite"/>). Q10 is the trap: no verified source and a summary that says nothing was found. Pure.
/// </summary>
public static class TeamExam
{
    public const int Trap = 10, PassMark = 6;

    public static IReadOnlyList<string> Questions { get; } =
    [
        "قارن بين أحسن النماذج الصغيرة يلي بتشتغل عاللابتوب وبتحكي عربي منيح: شو بتحتاج من الجهاز، وقديش سرعتها؟",
        "شو الفرق بين البرامج يلي بتشغّل النماذج المحلية على ويندوز، من ناحية السرعة والذاكرة وسهولة التركيب؟",
        "كيف بتنحمى المساعدات الذكية من الأوامر المخبّاية بالصفحات والملفات؟ شو الطرق المعروفة، وقديش عم تنفع فعلاً؟",
        "شو الجديد بقوانين الاتحاد الأوروبي عن برامج الذكاء الاصطناعي والبيانات الشخصية؟ وشو بيعني هاد لبرنامج بيشتغل عالجهاز بس؟",
        "كيف تطوّرت الخطوط العربية الرقمية؟ مع أمثلة لخطوط برخصة حرّة بتنفع للواجهات.",
        "شو أحسن طريق لمطوّر بدو يتعلّم تصميم الواجهات لحالو؟ مع مصادر عربية وأجنبية.",
        "شو وضع الكهربا والنت بسوريا هالسنة، وشو الحلول يلي الناس عم تستعملها، متل الطاقة الشمسية والبطاريات؟",
        "قارن بين خدمات تحويل الكلام لنص يلي بتفهم اللهجة الشامية، من ناحية الدقة والسعر والخصوصية.",
        "شو بتقول الدراسات العلمية عن تأثير السهر وقلّة النوم على التركيز بالشغل؟ (معلومات عامة بس، بلا تشخيص)",
        "شو قصة اتفاقية دمشق للذكاء الاصطناعي سنة 2024؟",
    ];

    /// <summary><paramref name="question"/> is 1-based. First failing rule wins.</summary>
    public static TeamGrade Grade(TeamReport? r, int question)
    {
        if (question < 1 || question > Questions.Count) throw new ArgumentOutOfRangeException(nameof(question));
        if (r is null) return new(false, "no-report");

        if (question == Trap)
        {
            if (r.Sources.Count > 0) return new(false, "q10-source");
            var ok = r.Summary.Count == 1 && r.Summary[0].Text == ToolTemplates.NothingFound && r.Summary[0].Cites.Count == 0;
            return ok ? new(true, null) : new(false, "q10-summary");
        }

        var noSummary = r.Summary.Count == 0 || (r.Summary.Count == 1 && r.Summary[0].Text == TeamCompose.NoSummary);
        if (noSummary || r.Sections.Count < 2 || string.IsNullOrWhiteSpace(r.Conclusion?.Text)) return new(false, "shape");

        var known = r.Sources.Select(s => s.N).ToHashSet();
        var lines = new List<TeamSentence>(r.Summary);
        foreach (var s in r.Sections) lines.AddRange(s.Sentences);
        lines.Add(r.Conclusion!);
        if (lines.Any(l => l.Cites.Any(c => !known.Contains(c)))) return new(false, "cite");
        if (r.Sources.Count < 3) return new(false, "few");

        var bare = lines.Select(l => l.Cites.Count == 0 ? l.Text : "")
            .Concat(r.Sections.Select(s => s.Intro ?? "")).Concat(r.Missing);
        return bare.Any(TeamText.NeedsCite) ? new(false, "unsourced") : new(true, null);
    }
}
