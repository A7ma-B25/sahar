namespace Sahar.Core.Heart;

/// <summary>Her 21 feelings (spec 2026-11-30 heart §4.1); love is the warm part of the bond. Wire names are
/// <see cref="Feelings.Wire"/>.</summary>
public enum Feeling
{
    Joy, Excitement, Pride, Gratitude, Tenderness, Curiosity, Relief, Calm, Surprise, Missing, Worry, Sadness,
    Disappointment, Frustration, Anger, Tension, Shyness, Boredom, Sleepy, Jealousy, Love,
}

/// <summary>What grows with time and falls when met (spec §4).</summary>
public enum Need { Curiosity, Closeness, Rest, Achievement }

/// <summary>The settings page's sensitivity groups (0–2 each, default 1; the §7 rules stay above them).</summary>
public enum FeelingFamily { Warm, Curious, Quiet, Worry, Hurt, Heat }

/// <summary>One feeling's fixed facts: its family, whether it is a negative one (§5.5 cut-off, mood bias, his
/// distress), its half-life, and its words.</summary>
public sealed record FeelingInfo(Feeling Feeling, string Wire, FeelingFamily Family, bool Negative, TimeSpan HalfLife, string Arabic, string English);

public static class Feelings
{
    private static FeelingInfo F(Feeling f, string wire, FeelingFamily fam, bool neg, double minutes, string ar, string en) =>
        new(f, wire, fam, neg, TimeSpan.FromMinutes(minutes), ar, en);

    /// <summary>Half-lives from §4.1 (calm, the base state: an hour; love: days, as part of the bond; missing and
    /// boredom grow by themselves and fall like this once the reason ends).</summary>
    public static IReadOnlyList<FeelingInfo> All { get; } =
    [
        F(Feeling.Joy, "joy", FeelingFamily.Warm, false, 20, "فرح", "joy"),
        F(Feeling.Excitement, "excitement", FeelingFamily.Warm, false, 10, "حماس", "excitement"),
        F(Feeling.Pride, "pride", FeelingFamily.Warm, false, 60, "فخر", "pride"),
        F(Feeling.Gratitude, "gratitude", FeelingFamily.Warm, false, 60, "امتنان", "gratitude"),
        F(Feeling.Tenderness, "tenderness", FeelingFamily.Warm, false, 120, "حنية", "tenderness"),
        F(Feeling.Curiosity, "curiosity", FeelingFamily.Curious, false, 30, "فضول", "curiosity"),
        F(Feeling.Relief, "relief", FeelingFamily.Warm, false, 20, "ارتياح", "relief"),
        F(Feeling.Calm, "calm", FeelingFamily.Quiet, false, 60, "هدوء", "calm"),
        F(Feeling.Surprise, "surprise", FeelingFamily.Curious, false, 1, "مفاجأة", "surprise"),
        F(Feeling.Missing, "missing", FeelingFamily.Worry, false, 30, "اشتياق", "missing him"),
        F(Feeling.Worry, "worry", FeelingFamily.Worry, true, 60, "قلق عليه", "worry"),
        F(Feeling.Sadness, "sadness", FeelingFamily.Hurt, true, 60, "حزن", "sadness"),
        F(Feeling.Disappointment, "disappointment", FeelingFamily.Hurt, true, 30, "خيبة", "disappointment"),
        F(Feeling.Frustration, "frustration", FeelingFamily.Heat, true, 10, "انقهار", "frustration"),
        F(Feeling.Anger, "anger", FeelingFamily.Heat, true, 5, "غضب خفيف", "mild anger"),
        F(Feeling.Tension, "tension", FeelingFamily.Worry, true, 10, "توتر", "tension"),
        F(Feeling.Shyness, "shyness", FeelingFamily.Hurt, false, 5, "خجل", "shyness"),
        F(Feeling.Boredom, "boredom", FeelingFamily.Quiet, false, 10, "ملل", "boredom"),
        F(Feeling.Sleepy, "sleepy", FeelingFamily.Quiet, false, 30, "نعس", "sleepy"),
        F(Feeling.Jealousy, "jealousy", FeelingFamily.Heat, true, 5, "غيرة خفيفة", "playful jealousy"),
        F(Feeling.Love, "love", FeelingFamily.Warm, false, 3 * 24 * 60, "حب", "love"),
    ];

    public const int Count = 21;

    public static FeelingInfo Of(Feeling f) => All[(int)f];

    public static Feeling? Parse(string? wire)
    {
        foreach (var i in All) if (i.Wire == wire) return i.Feeling;
        return null;
    }

    public static readonly string[] NeedWires = ["curiosity", "closeness", "rest", "achievement"];
    public static readonly string[] NeedArabic = ["فضول", "قرب منه", "راحة", "إنجاز"];
    public static readonly string[] FamilyWires = ["warm", "curious", "quiet", "worry", "hurt", "heat"];

    public static Need? ParseNeed(string? wire) => Array.IndexOf(NeedWires, wire) is var i and >= 0 ? (Need)i : null;
    public static FeelingFamily? ParseFamily(string? wire) => Array.IndexOf(FamilyWires, wire) is var i and >= 0 ? (FeelingFamily)i : null;
}
