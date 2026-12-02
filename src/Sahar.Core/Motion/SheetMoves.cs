using System.Numerics;
using Sahar.Core.Brain;
using Sahar.Core.Life;
using E = Sahar.Core.Expressions.Eyes;
using M = Sahar.Core.Expressions.Mouth;

namespace Sahar.Core.Motion;

/// <summary>
/// 0.25 «حياتها»: the owner's motion sheets M2 #40, 43, 47 (the mouse), M3 #51–53, 57, 61, 63, 64 (windows and the
/// taskbar) and M4 #82, 84–89, 91–94, 96–99 (magic and events), each as its sheet animates it — keyTimes and values
/// unchanged, sheet units turned into her body widths through the sheet mini's own size (her body is 160/300 of it).
/// Where a sheet starts a loop away from rest (a sway at −20°), she starts upright and keeps its amplitude and period
/// (as 0.22). Played by the engine's heart-move player; <see cref="ForEvent"/>, <see cref="Actions"/> and
/// <see cref="MoveGate"/> say when.
/// </summary>
public static class SheetMoves
{
    /// <summary>Sheet units → body widths for a mini Sahar of <paramref name="mini"/> units.</summary>
    public static float U(float units, float mini) => units / (mini * 160f / 300f);
    private static Vector2 V(float x, float y, float mini) => new(U(x, mini), U(y, mini));
    private static Key1 K(float t, float v) => new(t, v);
    private static Key2 K2(float t, float x, float y, float mini) => new(t, V(x, y, mini));
    /// <summary>A sway that starts upright: 0, −a, +a, 0 (period and amplitude as the sheet's −a;a;−a).</summary>
    private static Key1[] Sway(float a) => [K(0, 0), K(0.25f, -a), K(0.75f, a), K(1, 0)];

    public static IReadOnlyList<HeartMove> All { get; } =
    [
        // ---- M2: the mouse ----
        // #40 هاي فايف (mini 80): her squish 1 1;1 1;1.14 0.84;0.94 1.08;1.03 0.97;1 1 at 0;.3;.42;.55;.68;1 of 2.4 s; the sparks
        // (stroke #FFC24A 3) blink at 0.38–0.6 where the pointer meets her.
        new(MotionKind.HighFive, 40, "هاي فايف", 2.4f, 1,
            Scale: [new(0, Vector2.One), new(0.3f, Vector2.One), new(0.42f, new(1.14f, 0.84f)), new(0.55f, new(0.94f, 1.08f)), new(0.68f, new(1.03f, 0.97f)), new(1, Vector2.One)],
            Eyes: E.Happy, Mouth: M.Grin)
        {
            Props = [new(PropKind.Lines, V(46, -34, 80), 80 * 160f / 300f, Color: "#FFC24A", Path: "M0 -14 v-8 M12 -8 l6 -6 M14 4 h8",
                Opacity: [K(0, 0), K(0.38f, 0), K(0.44f, 1), K(0.6f, 0), K(1, 0)])],
        },
        // #43 دغدغة (mini 90): translate −3 0;3 0;−3 0 every 0.3 s, her laughing face; «هههه» (#E58A6E) rises 0 6 → 0 −10 over 2 s.
        new(MotionKind.Tickle, 43, "دغدغة", 0.3f, 8,
            Offset: [new(0, Vector2.Zero), new(0.25f, V(-3, 0, 90)), new(0.75f, V(3, 0, 90)), new(1, Vector2.Zero)], Expression: "laughing")
        {
            Props = [new(PropKind.Text, V(-100, -20, 90), U(18, 90), Glyph: "هههه", Color: "#E58A6E",
                Move: [new(0, V(0, 6, 90)), new(1, V(0, -10, 90))], Opacity: SheetKeys.Even(0, 1, 0), Cycle: 2f)],
        },
        // #47 الماوس فوقها (mini 86): rotate 0;−12;−12;0 at 0;.3;.7;1 of 3 s toward the pointer, a wink and a smile.
        new(MotionKind.LeanIn, 47, "الماوس فوقها", 3f, 1, Rotate: [K(0, 0), K(0.3f, -12), K(0.7f, -12), K(1, 0)], Eyes: E.Wink, Mouth: M.Smile)
        { LeanToPointer = true },

        // ---- M3: windows and the taskbar ----
        // #51 انسكرت نافذة (mini 60): to where the window was at 0.2–0.4, a look until 0.85, back by 1 (5 s).
        new(MotionKind.WindowPeek, 51, "انسكرت نافذة", 5f, 1, Eyes: E.Look, Mouth: M.O)
        { Toward = [K(0, 0), K(0.2f, 0), K(0.4f, 1), K(0.85f, 1), K(1, 0)] },
        // #52 نافذة تكبّرت (mini 50): up to the title bar by 0.4 of 4 s. 0.27 live bug 9: back by 1 (she stayed there before,
        // and her window took his clicks on the app's title bar).
        new(MotionKind.WindowTop, 52, "نافذة تكبّرت", 4f, 1, Eyes: E.Happy, Mouth: M.Smile) { Toward = [K(0, 0), K(0.4f, 1), K(0.5f, 1), K(1, 0)] },
        // #53 نافذة تصغّرت (mini 50): after it down to the bar by 0.35, wait until 0.9, back by 1 (4 s).
        new(MotionKind.WindowFollow, 53, "نافذة تصغّرت", 4f, 1, Eyes: E.Wide, Mouth: M.O) { Toward = [K(0, 0), K(0.35f, 1), K(0.9f, 1), K(1, 0)] },
        // #57 بتدق على النافذة (mini 56): rotate 0;−14;0;−14;0;0 at 0;.1;.2;.3;.4;1 of 1.8 s toward the window; two taps
        // (#B9B0FF 2.5) blink with it.
        new(MotionKind.TapWindow, 57, "بتدق على النافذة", 1.8f, 2, Rotate: [K(0, 0), K(0.1f, -14), K(0.2f, 0), K(0.3f, -14), K(0.4f, 0), K(1, 0)],
            Eyes: E.Open, Mouth: M.O)
        {
            LeanToPointer = true,
            Props = [new(PropKind.Lines, Vector2.Zero, 56 * 160f / 300f, Color: "#B9B0FF", Path: "M-24 -14 l-8 -6 M-24 0 h-10",
                Opacity: [K(0, 0), K(0.1f, 1), K(0.2f, 0), K(0.3f, 1), K(0.4f, 0), K(1, 0)], Width: 2.5f)],
        },
        // #61 بتكنس التاسك بار (mini 40): on the bar, 60→300→60 over 4 s, sweeping −20;20;−20 every 0.5 s.
        new(MotionKind.SweepTaskbar, 61, "بتكنس التاسك بار", 0.5f, 8, Rotate: Sway(20), Eyes: E.Focus, Mouth: M.Smile)
        { Anchor = MoveAnchor.Taskbar, Travel = [K2(0, 0, 0, 40), K2(0.5f, 240, 0, 40), K2(1, 0, 0, 40)] },
        // #63 بتطل من زر ابدأ (mini 50): from behind the bar at its start end, out (14, −64) at 0.2–0.35, back at 0.8–1 (5 s).
        new(MotionKind.PeekStart, 63, "بتطل من زر ابدأ", 5f, 1, Eyes: E.Happy, Mouth: M.Grin)
        { Anchor = MoveAnchor.StartCorner, Travel = [K2(0, 0, 0, 50), K2(0.2f, 0, 0, 50), K2(0.35f, 14, -64, 50), K2(0.8f, 14, -64, 50), K2(1, 0, 0, 50)] },
        // #64 بتختبي جنب الساعة (mini 38): beside the clock, breathing 1 1;1.04 0.96;1 1 every 3 s, half asleep; she stays.
        new(MotionKind.ByClock, 64, "بتختبي جنب الساعة", 3f, 3, Scale: [new(0, Vector2.One), new(0.5f, new(1.04f, 0.96f)), new(1, Vector2.One)],
            Eyes: E.Half, Mouth: M.Smile) { Anchor = MoveAnchor.Clock, Stays = true },

        // ---- M4: magic and events ----
        // #82 بتجيب التنزيل (mini 50): M60 40 Q 200 20, 300 160 in 3 s carrying 📦 (0, 26); the 📂 waits where she lands.
        new(MotionKind.Fetch, 82, "بتجيب التنزيل", 3f, 1, Eyes: E.Focus, Mouth: M.Smile)
        {
            Path = "M60 40 Q 200 20, 300 160", PathUnits = 50 * 160f / 300f,
            Props = [new(PropKind.Glyph, V(0, 26, 50), U(18, 50), Glyph: "📦", Opacity: [K(0, 1), K(0.85f, 1), K(1, 0)]),
                new(PropKind.Glyph, V(0, 22, 50), U(30, 50), Glyph: "📂", Opacity: [K(0, 0), K(0.75f, 0), K(0.85f, 1), K(1, 1)])],
        },
        // #84 بتتصوّر (mini 86): a wink and a grin; the flash 0;0;0.9;0;0 at 0;.45;.5;.65;1 of 2.4 s.
        new(MotionKind.Pose, 84, "بتتصوّر", 2.4f, 1, Eyes: E.Wink, Mouth: M.Grin)
        { Props = [new(PropKind.Flash, Vector2.Zero, 3.2f, Color: "#FFFFFF", Opacity: [K(0, 0), K(0.45f, 0), K(0.5f, 0.9f), K(0.65f, 0), K(1, 0)])] },
        // #85 بتجيب رسالة (mini 56): M380 40 Q 200 20, 160 110 in 3 s holding ✉️ at (24, −18).
        new(MotionKind.Letter, 85, "بتجيب رسالة", 3f, 1, Eyes: E.Open, Mouth: M.Smile)
        { Path = "M380 40 Q 200 20, 160 110", PathUnits = 56 * 160f / 300f, Props = [new(PropKind.Glyph, V(24, -18, 56), U(18, 56), Glyph: "✉️")] },
        // #86 بترن الجرس (mini 80): wide eyes; 🔔 at (60, −50) swinging −20;20;−20 every 0.3 s.
        new(MotionKind.RingBell, 86, "بترن الجرس", 0.3f, 10, Eyes: E.Wide, Mouth: M.O)
        { Props = [new(PropKind.Glyph, V(60, -50, 80), U(28, 80), Glyph: "🔔", Rotate: SheetKeys.Even(-20, 20, -20))] },
        // #87 بتطير تحت المظلة (mini 66): her rain face (its rain); 40→320→40 over 8 s swaying −6;6;−6 every 2 s.
        new(MotionKind.Umbrella, 87, "بتطير تحت المظلة", 2f, 4, Rotate: Sway(6), Expression: "rain")
        { Travel = [K2(0, 0, 0, 66), K2(0.5f, 280, 0, 66), K2(1, 0, 0, 66)] },
        // #88 بتتشحن (mini 80): scale 1;1.05;1 every 1.2 s from her bottom; ⚡ blinks 0.3;1;0.3; the cable (#9EE493) up to her.
        new(MotionKind.Charge, 88, "بتتشحن", 1.2f, 3, Scale: [new(0, Vector2.One), new(0.5f, new(1.05f, 1.05f)), new(1, Vector2.One)],
            Eyes: E.Closed, Mouth: M.Smile)
        {
            Props = [new(PropKind.Glyph, V(70, -48, 80), U(22, 80), Glyph: "⚡", Opacity: SheetKeys.Even(0.3f, 1, 0.3f)),
                new(PropKind.Lines, Vector2.Zero, 80 * 160f / 300f, Color: "#9EE493", Path: "M0 82 C 0 60, 60 65, 40 40")],
        },
        // #89 بطارية خلصانة (mini 70): down 90 units over 5 s, fading to 0.5, eyes closed; she rests there.
        new(MotionKind.BatteryOut, 89, "بطارية خلصانة", 5f, 1, Opacity: [K(0, 1), K(1, 0.5f)], Eyes: E.Closed, Mouth: M.Sleepy)
        { Travel = [K2(0, 0, 0, 70), K2(1, 0, 90, 70)], Stays = true },
        // #91 Claude خلّص: احتفال (mini 80): a whole turn 0;360;360 at 0;.5;1 of 2 s with her confetti face.
        new(MotionKind.Party, 91, "Claude خلّص: احتفال", 2f, 2, Rotate: [K(0, 0), K(0.5f, 360), K(1, 360)], Expression: "celebrate"),
        // #92 انتقال سحري (mini 64): gone 0.3–0.4, (170, −20) away from 0.5, back by 0.6 (4 s), her mystic eyes.
        new(MotionKind.Teleport, 92, "انتقال سحري", 4f, 1, Opacity: [K(0, 1), K(0.3f, 1), K(0.4f, 0), K(0.5f, 0), K(0.6f, 1), K(1, 1)],
            Eyes: E.Mystic, Mouth: M.Mystic)
        { Travel = [K2(0, 0, 0, 64), K2(0.45f, 0, 0, 64), K2(0.45f, 170, -20, 64), K2(1, 170, -20, 64)] },
        // #93 بتتفرّط نجوم وبترجع (mini 80): she fades 1;0;0;1 at 0;.3;.7;1 of 4 s while five stars fly out and back.
        new(MotionKind.Stardust, 93, "بتتفرّط نجوم وبترجع", 4f, 1, Opacity: [K(0, 1), K(0.3f, 0), K(0.7f, 0), K(1, 1)], Eyes: E.Happy, Mouth: M.Smile)
        {
            Props = [.. new (float X, float Y)[] { (-60, -30), (50, -40), (70, 20), (-40, 40), (0, -60) }.Select(p =>
                new MoveProp(PropKind.Stars, Vector2.Zero, U(16, 80), Color: "#FFE7A8", Move: [new(0, Vector2.Zero), new(0.5f, V(p.X, p.Y, 80)), new(1, Vector2.Zero)]))],
        },
        // #94 بتكبر وبتصغر (mini 70): scale 1;1.25;1 every 2 s from below her.
        new(MotionKind.Pulse, 94, "بتكبر وبتصغر", 2f, 2, Scale: [new(0, Vector2.One), new(0.5f, new(1.25f, 1.25f)), new(1, Vector2.One)],
            Eyes: E.Open, Mouth: M.Smile),
        // #96 بتلحق أثر القمر (mini 56): M40 150 C 120 20, 240 180, 320 50 in 5 s, looking up at her moon 0.7 s ahead.
        new(MotionKind.MoonTrail, 96, "بتلحق أثر القمر", 5f, 1, Eyes: E.Up, Mouth: M.Smile)
        {
            Path = "M40 150 C 120 20, 240 180, 320 50", PathUnits = 56 * 160f / 300f,
            Props = [new(PropKind.Glow, Vector2.Zero, U(20, 56), Color: "#F7D57E", Opacity: [K(0, 1), K(1, 1)], Lead: 0.7f)],
        },
        // #97 بتنحني وبتسلّم (mini 86): rotate 0;0;20;20;0 at 0;.2;.4;.7;1 of 3 s, eyes closed.
        new(MotionKind.Bow, 97, "بتنحني وبتسلّم", 3f, 1, Rotate: [K(0, 0), K(0.2f, 0), K(0.4f, 20), K(0.7f, 20), K(1, 0)], Eyes: E.Closed, Mouth: M.Smile),
        // #98 بترسم قلب بالنجوم (mini 50): the heart M180 170 C 60 100, 110 20, 180 70 C 250 20, 300 100, 180 170 in 5 s.
        new(MotionKind.HeartStars, 98, "بترسم قلب بالنجوم", 5f, 1, Eyes: E.Happy, Mouth: M.Smile)
        { Path = "M180 170 C 60 100, 110 20, 180 70 C 250 20, 300 100, 180 170", PathUnits = 50 * 160f / 300f },
        // #99 تأمّل (mini 86): scale 1;1.06;1 every 6 s, eyes closed, her glow (#B9B0FF 0.3) breathing r 44;70;44.
        new(MotionKind.Meditate, 99, "تأمّل", 6f, 2, Scale: [new(0, Vector2.One), new(0.5f, new(1.06f, 1.06f)), new(1, Vector2.One)],
            Eyes: E.Closed, Mouth: M.Smile)
        { Props = [new(PropKind.Glow, Vector2.Zero, U(88, 86), Color: "#B9B0FF", Opacity: [K(0, 0.3f), K(1, 0.3f)], Grow: SheetKeys.Even(1, 70f / 44, 1))] },
    ];

    public static HeartMove? Of(MotionKind k) => All.FirstOrDefault(m => m.Kind == k);
    public static bool Is(MotionKind k) => Of(k) is not null;

    /// <summary>The move an event plays (M4): a download, a screenshot, a notification, the timer or a reminder, rain,
    /// charging, a low battery, Claude done. Null: none.</summary>
    public static MotionKind? ForEvent(EventKind e) => e switch
    {
        EventKind.DownloadDone => MotionKind.Fetch,
        EventKind.Screenshot => MotionKind.Pose,
        EventKind.Notification => MotionKind.Letter,
        EventKind.TimerDone or EventKind.Reminder => MotionKind.RingBell,
        EventKind.WeatherRain => MotionKind.Umbrella,
        EventKind.BatteryCharging => MotionKind.Charge,
        EventKind.BatteryLow => MotionKind.BatteryOut,
        EventKind.ClaudeDone => MotionKind.Party,
        _ => null,
    };

    /// <summary>Her idle choices among them (sheet M3 #61, 63, 64; M4 #92, 93, 96) and the heart's (#98, love).</summary>
    public static LifeAction[] Actions { get; } =
        [LifeAction.SweepTaskbar, LifeAction.PeekStart, LifeAction.ByClock, LifeAction.Teleport, LifeAction.Stardust, LifeAction.MoonTrail, LifeAction.HeartStars];

    public static MotionKind? MotionFor(LifeAction a) => a switch
    {
        LifeAction.SweepTaskbar => MotionKind.SweepTaskbar, LifeAction.PeekStart => MotionKind.PeekStart, LifeAction.ByClock => MotionKind.ByClock,
        LifeAction.Teleport => MotionKind.Teleport, LifeAction.Stardust => MotionKind.Stardust, LifeAction.MoonTrail => MotionKind.MoonTrail,
        LifeAction.HeartStars => MotionKind.HeartStars,
        _ => null,
    };

    /// <summary>Her own weight for an idle one (LifeChooser): the moon's trail is an evening thing, the clock a calm one.</summary>
    public static float Weight(LifeAction a, int hour) => a switch
    {
        LifeAction.SweepTaskbar => 1f,
        LifeAction.PeekStart => 0.75f,
        LifeAction.ByClock => 0.75f,
        LifeAction.Teleport => 0.5f,
        LifeAction.Stardust => 0.5f,
        LifeAction.MoonTrail => hour is >= 17 and <= 23 ? 1.5f : 0.5f,
        _ => 0,
    };
}

/// <summary>
/// 0.25: when a sheet move may play — never while she is hidden or something is fullscreen, never over a video, never
/// while he types, a menu or game is open, she sulks or she is busy moving; and each kind at most once per
/// <see cref="Cooldown"/> (events and windows come often). Pure.
/// </summary>
public sealed class MoveGate
{
    public static readonly TimeSpan Cooldown = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan WindowCooldown = TimeSpan.FromMinutes(3);
    /// <summary>His play with the pointer (#40, 43, 47, 48) answers sooner.</summary>
    public static readonly TimeSpan PlayCooldown = TimeSpan.FromMinutes(1);
    private readonly Dictionary<MotionKind, DateTimeOffset> _last = [];

    public static bool Calm(bool hidden, bool fullscreen, bool video, bool typing, bool busy) =>
        !hidden && !fullscreen && !video && !typing && !busy;

    /// <summary>CI 46451730794: quiet holds them, as it holds her old moves — «لا تزعجني», the camera or the mic in use,
    /// the adhan or the Quran; only #99 (her calm) plays at the adhan and the Quran.</summary>
    public static bool Quiet(MotionKind k, bool dnd, bool cameraMic, bool prayerOrQuran) =>
        dnd || cameraMic || (prayerOrQuran && k != MotionKind.Meditate);

    public bool May(MotionKind k, DateTimeOffset now, bool calm)
    {
        if (!calm) return false;
        var gap = k is MotionKind.WindowPeek or MotionKind.WindowTop or MotionKind.WindowFollow ? WindowCooldown
            : k is MotionKind.HighFive or MotionKind.Tickle or MotionKind.LeanIn or MotionKind.Dizzy ? PlayCooldown : Cooldown;
        if (_last.TryGetValue(k, out var at) && now - at < gap && now >= at) return false;
        _last[k] = now;
        return true;
    }
}

/// <summary>
/// 0.25: which way a travelling sheet move goes from where she is (as <see cref="Life.FlightPath.Plan"/>): the sheet's
/// way first if it has room (sideways toward the side with more room), then mirrored up/down, then the other side. The
/// whole way must stay inside the work area, and a move that ends somewhere new must not end on the pointer or where he
/// types. Null: no way fits. Pure.
/// </summary>
public static class MovePlan
{
    /// <param name="offset">Where the move puts her at t (0–1), in px from where she starts, the sheet's way (+x, +y).</param>
    public static Vector2? Plan(Func<float, Vector2> offset, Geometry.RectF body, Geometry.RectF work, IReadOnlyList<Geometry.RectF> avoid)
    {
        float toward = body.X + body.Width / 2 > work.X + work.Width / 2 ? -1 : 1;
        foreach (var dir in new Vector2[] { new(toward, 1), new(toward, -1), new(-toward, 1), new(-toward, -1) })
            if (Fits(offset, body, work, avoid, dir)) return dir;
        return null;
    }

    private static bool Fits(Func<float, Vector2> offset, Geometry.RectF body, Geometry.RectF work, IReadOnlyList<Geometry.RectF> avoid, Vector2 dir)
    {
        for (int i = 0; i <= 80; i++)
        {
            var o = offset(i / 80f) * dir;
            if (!work.Contains(body with { X = body.X + o.X, Y = body.Y + o.Y })) return false;
        }
        var end = offset(1) * dir;
        if (end.Length() < 1) return true;
        var r = body with { X = body.X + end.X, Y = body.Y + end.Y };
        foreach (var a in avoid)
            if (r.Intersects(a)) return false;
        return true;
    }
}
