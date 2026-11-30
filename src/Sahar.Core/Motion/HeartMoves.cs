using System.Numerics;
using Sahar.Core.Heart;
using Sahar.Core.Life;

namespace Sahar.Core.Motion;

/// <summary>One key of a heart move: its time (0–1 of a cycle) and value.</summary>
public readonly record struct Key1(float T, float V);
public readonly record struct Key2(float T, Vector2 V);

/// <summary>
/// One heart move (0.22), as the owner's sheet animates it: the cycle's length and how many cycles she plays, and its
/// keys — a rotation (degrees, about her middle), a scale (x, y, from her bottom), an offset (in body widths), an opacity
/// — plus an optional circle (radius in body widths) and the face she makes. The engine plays the keys and ends with a
/// small spring settle.
/// </summary>
public sealed record HeartMove(MotionKind Kind, int Sheet, string Name, float Cycle, int Cycles,
    Key1[]? Rotate = null, Key2[]? Scale = null, Key2[]? Offset = null, Key1[]? Opacity = null, float Circle = 0,
    string? Expression = null, Expressions.Eyes? Eyes = null, Expressions.Mouth? Mouth = null)
{
    public float Seconds => Cycle * Cycles;

    // ---- 0.25 sheet moves (SheetMoves): what a heart move did not need ----
    /// <summary>Her window travels these keys (body widths from where she starts), once over <see cref="Seconds"/>.</summary>
    public Key2[]? Travel { get; init; }
    /// <summary>Her window flies the sheet's path (paced, body widths) once over <see cref="Seconds"/>; <see cref="PathUnits"/>
    /// is the sheet's mini body in path units.</summary>
    public string? Path { get; init; }
    public float PathUnits { get; init; }
    /// <summary>0–1 of the way to a target the trigger gives (a closed window, the bar), once over <see cref="Seconds"/>.</summary>
    public Key1[]? Toward { get; init; }
    /// <summary>Where she goes first (a short glide), before the keys.</summary>
    public MoveAnchor Anchor { get; init; }
    /// <summary>The things the sheet draws with her.</summary>
    public MoveProp[] Props { get; init; } = [];
    /// <summary>Rotation lean follows the pointer's side (#47): the keys' sign flips when the pointer is on her right.</summary>
    public bool LeanToPointer { get; init; }
    /// <summary>She stays where the move ends (#52: on the maximized window's top; #64: beside the clock).</summary>
    public bool Stays { get; init; }
}

/// <summary>0.25: where a sheet move starts (a glide there first).</summary>
public enum MoveAnchor { None, Taskbar, StartCorner, Clock }

/// <summary>0.25: what a sheet draws with her: an emoji, a flash, a breathing glow, stars that fly out and back, a few
/// strokes (sparks, taps), a word.</summary>
public enum PropKind { Glyph, Flash, Glow, Stars, Lines, Text }

/// <summary>
/// One thing a sheet draws with her. <see cref="At"/> and <see cref="Size"/> in her body widths from her middle (y down);
/// <see cref="Rotate"/>/<see cref="Opacity"/>/<see cref="Grow"/>/<see cref="Move"/> keys loop every <see cref="Cycle"/> s
/// (0 = the move's own cycle). Lines: <see cref="Path"/> in sheet units, <see cref="Size"/> being the sheet's body in those
/// units. <see cref="Lead"/>: seconds ahead of her along her path (#96: her moon leads her).
/// </summary>
public sealed record MoveProp(PropKind Kind, Vector2 At, float Size, string? Glyph = null, string? Color = null, string? Path = null,
    Key1[]? Rotate = null, Key1[]? Opacity = null, Key1[]? Grow = null, Key2[]? Move = null, float Cycle = 0, float Lead = 0, float Width = 3);

/// <summary>
/// 0.22 heart moves from the owner's sheets M3 (#70–75) and M4 (#76–81). Values are the sheet's own (its keyTimes and
/// values); sheet units are its mini Sahar's tile units, turned into body widths by <see cref="SheetBody"/> (her body is 48
/// of the tile's units). #73 خجل and #75 تثاوب وتمطّي are her existing Shy (17) and Yawn (30); #79/#80 (nods) are only in
/// the show and the link (no clean brain hook). <see cref="Pick"/> is the heart's say over which one her life chooses.
/// </summary>
public static class HeartMoves
{
    /// <summary>The sheets' mini Sahar: 90 units for her 300-unit canvas, so her 160-unit body is 48 units wide.</summary>
    public const float SheetBody = 48f;

    private static Vector2 V(float x, float y) => new(x, y);
    private static float U(float sheetUnits) => sheetUnits / SheetBody;

    public static IReadOnlyList<HeartMove> All { get; } =
    [
        // #70 فرحة صغيرة: rotate −10;10;−10, 0.6 s (from upright, so nothing jumps).
        new(MotionKind.Wiggle, 70, "فرحة صغيرة", 0.6f, 4, Rotate: [new(0, 0), new(0.25f, -10), new(0.75f, 10), new(1, 0)],
            Eyes: Expressions.Eyes.Happy, Mouth: Expressions.Mouth.Grin),
        // #71 زعل: down 70 units over 3 s while fading to 0.6; her sad face.
        new(MotionKind.Sink, 71, "زعل", 3f, 1, Offset: [new(0, V(0, 0)), new(1, V(0, U(70)))], Opacity: [new(0, 1), new(1, 0.6f)],
            Expression: "sad"),
        // #72 عصبية خفيفة: scale 1;1.15;1, 1.6 s; she reddens (her angry face: the nearest that turns her red).
        new(MotionKind.Huff, 72, "عصبية خفيفة", 1.6f, 2, Scale: [new(0, V(1, 1)), new(0.5f, V(1.15f, 1.15f)), new(1, V(1, 1))],
            Expression: "angry"),
        // #74 حماس: a 30-unit circle every 1.2 s.
        new(MotionKind.Twirl, 74, "حماس", 1.2f, 3, Circle: U(30), Eyes: Expressions.Eyes.Sparkle, Mouth: Expressions.Mouth.Grin),
        // #76 رجفة برد: translate −3;3;−3, 0.25 s.
        new(MotionKind.Shiver, 76, "رجفة برد", 0.25f, 10, Offset: [new(0, V(0, 0)), new(0.25f, V(-U(3), 0)), new(0.75f, V(U(3), 0)), new(1, V(0, 0))],
            Eyes: Expressions.Eyes.Closed, Mouth: Expressions.Mouth.Wobble),
        // #77 قلوب: up 8 and back, 2 s; hearts rise (her «بتحبك» face carries them).
        new(MotionKind.Hearts, 77, "قلوب", 2f, 2, Offset: [new(0, V(0, 0)), new(0.5f, V(0, -U(8))), new(1, V(0, 0))], Expression: "loves-you"),
        // #78 ضحكة كبيرة: scale 1 1;1.12 0.88;0.95 1.05;1 1, 0.7 s (her laughing face).
        new(MotionKind.Laugh, 78, "ضحكة كبيرة", 0.7f, 4,
            Scale: [new(0, V(1, 1)), new(1 / 3f, V(1.12f, 0.88f)), new(2 / 3f, V(0.95f, 1.05f)), new(1, V(1, 1))], Expression: "laughing"),
        // #79 بتهز راسها: إي — rotate 0;10;0;10;0;0 at 0;0.1;0.2;0.3;0.4;1 of 1.6 s.
        new(MotionKind.NodYes, 79, "بتهز راسها: إي", 1.6f, 2,
            Rotate: [new(0, 0), new(0.1f, 10), new(0.2f, 0), new(0.3f, 10), new(0.4f, 0), new(1, 0)], Eyes: Expressions.Eyes.Happy, Mouth: Expressions.Mouth.Smile),
        // #80 بتهز راسها: لأ — translate 0;−8;8;−8;8;0;0 at 0;.08;.16;.24;.32;.4;1 of 1.6 s.
        new(MotionKind.NodNo, 80, "بتهز راسها: لأ", 1.6f, 2,
            Offset: [new(0, V(0, 0)), new(0.08f, V(-U(8), 0)), new(0.16f, V(U(8), 0)), new(0.24f, V(-U(8), 0)), new(0.32f, V(U(8), 0)), new(0.4f, V(0, 0)), new(1, V(0, 0))],
            Eyes: Expressions.Eyes.Closed, Mouth: Expressions.Mouth.Flat),
        // #81 تنهيدة: scale 1 1;1.08 1.08;0.92 0.9;1 1 at 0;0.3;0.7;1 of 4 s.
        new(MotionKind.Sigh, 81, "تنهيدة", 4f, 1,
            Scale: [new(0, V(1, 1)), new(0.3f, V(1.08f, 1.08f)), new(0.7f, V(0.92f, 0.9f)), new(1, V(1, 1))], Eyes: Expressions.Eyes.Closed, Mouth: Expressions.Mouth.Smile),
    ];

    public static HeartMove? Of(MotionKind k) => All.FirstOrDefault(m => m.Kind == k);

    /// <summary>The life actions her heart can choose (each a move above, or Shy 17 for shyness).</summary>
    public static LifeAction[] Actions { get; } =
        [LifeAction.Wiggle, LifeAction.Laugh, LifeAction.Sink, LifeAction.Huff, LifeAction.Shy, LifeAction.Twirl, LifeAction.Shiver, LifeAction.Hearts, LifeAction.Sigh,
         LifeAction.HeartStars];   // 0.25: love may draw a heart of stars (M4 #98) as well as rise in hearts

    public static bool IsHeart(LifeAction a) => Array.IndexOf(Actions, a) >= 0;

    /// <summary>The motion a heart action plays.</summary>
    public static MotionKind MotionFor(LifeAction a) => a switch
    {
        LifeAction.Wiggle => MotionKind.Wiggle, LifeAction.Laugh => MotionKind.Laugh, LifeAction.Sink => MotionKind.Sink,
        LifeAction.Huff => MotionKind.Huff, LifeAction.Shy => MotionKind.Shy, LifeAction.Twirl => MotionKind.Twirl,
        LifeAction.Shiver => MotionKind.Shiver, LifeAction.Hearts => MotionKind.Hearts, LifeAction.Sigh => MotionKind.Sigh,
        LifeAction.HeartStars => MotionKind.HeartStars,
        _ => MotionKind.Hover,
    };

    /// <summary>
    /// The heart's weight for a heart action (0 = not now): its feeling must reach <see cref="HeartView.FaceAt"/>
    /// (joy below <see cref="HeartView.JoyHigh"/> wiggles, from it laughs; love counts at half, as for the face); then
    /// 2 + 6 × (feeling − 0.35). The coordinator's table: joy → 70/78, sadness → 71, frustration/anger → 72, shyness → 73,
    /// excitement → 74, tension (cold) → 76, love → 77, relief → 81 (sleepy → 75 is Yawn's own weight, in HeartView.Bias).
    /// </summary>
    public static float Pick(LifeAction a, HeartState s)
    {
        float joy = s[Feeling.Joy];
        float v = a switch
        {
            LifeAction.Wiggle => joy < HeartView.JoyHigh ? joy : 0,
            LifeAction.Laugh => joy >= HeartView.JoyHigh ? joy : 0,
            LifeAction.Sink => s[Feeling.Sadness],
            LifeAction.Huff => Math.Max(s[Feeling.Frustration], s[Feeling.Anger]),
            LifeAction.Shy => s[Feeling.Shyness],
            LifeAction.Twirl => s[Feeling.Excitement],
            LifeAction.Shiver => s[Feeling.Tension],
            LifeAction.Hearts or LifeAction.HeartStars => s[Feeling.Love] * 0.5f,
            LifeAction.Sigh => s[Feeling.Relief],
            _ => 0,
        };
        return v >= HeartView.FaceAt ? 2 + 6 * (v - HeartView.FaceAt) : 0;
    }
}
