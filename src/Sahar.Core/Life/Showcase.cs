using Sahar.Core.Expressions;
using Sahar.Core.Motion;

namespace Sahar.Core.Life;

public enum ShowcaseKind { Motion, Flight, Expression }

/// <summary>One step of "فرجيني حركاتك": a motion, a flight pattern or an expression, with its caption.</summary>
public sealed record ShowcaseStep(ShowcaseKind Kind, string Id, string Caption, float Seconds);

/// <summary>Everything she can do, in board order (motions 1–25 but the drag, the 10 flights, expressions 1–25).</summary>
public static class Showcase
{
    // Board "حركة سَحَر", motions 1–25.
    private static readonly string[] MotionNames =
    [
        "بتطير بالشاشة", "بتحوم بمكانها", "بتطل من ورا التاسك بار", "عيونها بتلحق الماوس", "بتسحبها بالماوس",
        "بترميها", "بتنزل وبتقعد", "بتغفى", "بتصحى", "بتختفي وقت الشاشة الكاملة",
        "بتقعد على حافة نافذة", "بتعمل لفّة من الفرحة", "بتلحق الماوس", "بتختبي ورا نافذة", "بتلعب مع قمرها",
        "فضولية", "بتستحي", "أول ما تشغّل الجهاز", "لما تطفي الجهاز", "بتنط على الأيقونات",
        "بترقص مع الموسيقى", "بتتنفّس معك", "بتلفت انتباهك", "بتدور حول الماوس", "بتغفى على أيقونة",
        // 0.8
        "بتدوخ (هزّيتها)", "بتعصّب (هزّيتها مرة تانية)", "بتمشي على التاسك بار", "بتتمطّى", "بتتثاوب", "بتحك راسها بورقتها",
        "بتتفرّج عليك", "بتكتب معك", "بتنط بين الشبابيك", "بترمي قمرها وبتلقطه", "بتلحق فراشة",
        "لعبة",   // 37 Game (never a show step)
        // 0.22 her heart's moves: the sheets' own names (M3 #70–74, M4 #76–81).
        "فرحة صغيرة", "زعل", "عصبية خفيفة", "حماس", "رجفة برد", "قلوب", "ضحكة كبيرة", "بتهز راسها: إي", "بتهز راسها: لأ", "تنهيدة",
        // 0.25 «حياتها»: the sheets' own names (M2 #40, 43, 47; M3 #51–53, 57, 61, 63, 64; M4 #82, 84–89, 91–94, 96–99).
        "هاي فايف", "دغدغة", "الماوس فوقها", "انسكرت نافذة", "نافذة تكبّرت", "نافذة تصغّرت", "بتدق على النافذة",
        "بتكنس التاسك بار", "بتطل من زر ابدأ", "بتختبي جنب الساعة", "بتجيب التنزيل", "بتتصوّر", "بتجيب رسالة", "بترن الجرس",
        "بتطير تحت المظلة", "بتتشحن", "بطارية خلصانة", "Claude خلّص: احتفال", "انتقال سحري", "بتتفرّط نجوم وبترجع", "بتكبر وبتصغر",
        "بتلحق أثر القمر", "بتنحني وبتسلّم", "بترسم قلب بالنجوم", "تأمّل",
    ];

    // Spec §5, expressions 1–25.
    private static readonly string[] ExpressionNames =
    [
        "موسيقى", "Claude شغال", "Claude بيطلب إذن", "Claude خلّص", "المؤقت خلص", "هدف / احتفال", "مطر أو تنبيه طقس",
        "بطارية ضعيفة", "عم تشحن", "تنزيل أو نسخ ملفات", "نوم", "رجعت", "إشعار جديد", "لا تزعجني", "الإنترنت انقطع",
        "الإنترنت رجع", "لقطة شاشة", "نسخت شي", "تذكير بموعد", "صار في خطأ", "الجهاز سخن", "كبست عليها", "سحبتها",
        "وقت استراحة", "سهرانين بعد نص الليل", "قرآن", "دايخة", "مريضة شوي", "معصّبة",
        // 0.22 H2: the heart's faces (the owner's sheets, their own names).
        "بتحبك", "زعلانة", "ضجرانة", "متفاجئة", "خايفة", "فخورة فيك", "خجلانة", "عم تضحك", "بتغمزلك", "بتفكّر", "عم تغني",
        "رجعت بعد غياب", "قلقانة عليك",
        // 0.22 her work states (sheet E2 #26–35, as hers).
        "بتفكّر بشغلة", "كتبت كود", "فتحت ملف", "عم تبحث بالويب", "عم تشغّل أداة", "طوّلت كتير", "عندها سؤال إلك",
        "خلّصت مهمة كبيرة", "وقفت بنص الشغل", "شغلة جديدة",
        // 0.25 «حياتها»: the owner's sheets E3 #51–59, 61–75 and E4 #91–99 (their own names).
        "صباح الخير", "الضهر", "العصر", "المغرب", "صار نص الليل", "بداية الأسبوع", "يوم الجمعة", "الويكند", "ساعة شغل متواصلة",
        "مشمس", "غايم", "عم تتلج", "في هوا قوي", "عاصفة رعدية", "حر كتير", "برد كتير", "قوس قزح",
        "عم تحضر فيديو", "عم تلعب", "عم تسمع بودكاست", "أغنية حزينة", "أغنية حماسية", "الأغنية خلصت", "عم تقرا",
        "عيد ميلادك", "رمضان كريم", "وقت الإفطار", "السحور", "عيد مبارك", "راس السنة", "يوم مهم بالرزنامة", "سنة مع بعض", "أول تعارف",
    ];

    // 0.25: the sheet M2's own names (#37 keeps its 0.8 name).
    private static string FlightName(FlightPattern f) => FlightPath.Of(f)?.Name ?? "دورية فوق التاسك بار";

    private static float MotionSeconds(MotionKind k) => k switch
    {
        MotionKind.Hover => 2.5f, MotionKind.EyesFollow => 3f, MotionKind.Wake => 3f, MotionKind.FullscreenHide => 3f,
        MotionKind.Goodbye => 3f, MotionKind.Shy => 3.5f, MotionKind.Throw or MotionKind.LandAndSit or MotionKind.StartupEntry
            or MotionKind.Attention or MotionKind.CelebrateLoop => 4f,
        MotionKind.HopIcons => 4.5f, MotionKind.PlayWithMoon or MotionKind.Curious or MotionKind.OrbitCursor => 5f,
        MotionKind.PeekTaskbar or MotionKind.SleepInCorner or MotionKind.NapOnIcon => 6f,
        MotionKind.Wander or MotionKind.PerchWindow or MotionKind.FollowCursor => 7f,
        MotionKind.HideBehindWindow => 8f, MotionKind.Breathe => 9f, MotionKind.Dance => 13f,
        MotionKind.Dizzy => 3.8f, MotionKind.Angry => 3.4f, MotionKind.WalkTaskbar => 10f, MotionKind.Stretch => 2.8f,
        MotionKind.Yawn or MotionKind.ScratchHead => 2.5f, MotionKind.WatchYou => 8f, MotionKind.HopWindows => 5f,
        MotionKind.MoonToss => 2.8f, MotionKind.ChaseButterfly => 6.8f,
        // 0.22: each heart move's own length, a breath for her settle.
        MotionKind.Wiggle or MotionKind.Sink or MotionKind.Huff or MotionKind.Twirl or MotionKind.Shiver or MotionKind.Hearts or MotionKind.Laugh
            or MotionKind.NodYes or MotionKind.NodNo or MotionKind.Sigh => HeartMoves.Of(k)!.Seconds + (k == MotionKind.Sink ? 2.5f : 0.6f),
        // 0.25: each sheet move's own length, her glide there (an anchor) and a breath for her settle.
        _ when SheetMoves.Of(k) is { } m => m.Seconds + (m.Anchor != MoveAnchor.None ? 1.4f : 0.8f),
        _ => 4f,
    };

    public static IReadOnlyList<ShowcaseStep> Steps { get; } = Build();

    /// <summary>"العبي": moves that make sense on their own, any time.</summary>
    public static IReadOnlyList<MotionKind> PlayPicks { get; } =
    [
        MotionKind.Wander, MotionKind.PeekTaskbar, MotionKind.PerchWindow, MotionKind.CelebrateLoop, MotionKind.FollowCursor,
        MotionKind.HideBehindWindow, MotionKind.PlayWithMoon, MotionKind.Curious, MotionKind.Shy, MotionKind.HopIcons,
        MotionKind.Dance, MotionKind.Breathe, MotionKind.OrbitCursor,
        MotionKind.WalkTaskbar, MotionKind.Stretch, MotionKind.Yawn, MotionKind.ScratchHead, MotionKind.MoonToss, MotionKind.ChaseButterfly,
    ];

    private static List<ShowcaseStep> Build()
    {
        var steps = new List<ShowcaseStep>();
        foreach (var k in Enum.GetValues<MotionKind>())
        {
            if (k is MotionKind.Drag or MotionKind.Game) continue;
            int n = (int)k;
            steps.Add(new(ShowcaseKind.Motion, k.ToString(), $"{n} · {MotionNames[n - 1]}", MotionSeconds(k)));
            if (k == MotionKind.Wander)
                foreach (var f in Enum.GetValues<FlightPattern>())
                    steps.Add(new(ShowcaseKind.Flight, f.ToString(), $"1 · طيرة: {FlightName(f)}", FlightPath.Seconds(f) + 1));
        }
        foreach (var e in ExpressionCatalog.All)
        {
            if (e.Key == "idle") continue;
            var name = e.Id >= 1 && e.Id <= ExpressionNames.Length ? ExpressionNames[e.Id - 1] : e.Key;
            steps.Add(new(ShowcaseKind.Expression, e.Key, $"تعبير {e.Id} · {name}", 2.5f));
        }
        return steps;
    }
}
