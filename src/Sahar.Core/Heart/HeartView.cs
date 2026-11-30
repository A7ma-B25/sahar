using System.Globalization;
using Sahar.Core.Art;
using Sahar.Core.Life;

namespace Sahar.Core.Heart;

/// <summary>
/// Spec §6: what her heart shows, from one moment of the state. The face only when the strongest feeling is at least
/// <see cref="FaceAt"/> (H1: the nearest of her existing 30 expressions; H2 draws new ones); the body tint between the
/// expression's colours and the mood's; the motion tempo and choice (energy, boredom; existing motions only); the
/// <see cref="Feelings"/> line for the model (the strongest two, the mood, the highest need); the initiative topic.
/// Love never leads the face alone (it is the bond's lasting warmth: it shows in the tint and the words). Pure.
/// </summary>
public sealed class HeartView
{
    public const float FaceAt = 0.35f;
    public const string TopicAsk = "ask", TopicWelcome = "welcome", TopicShare = "share", TopicCheckIn = "check-in";

    private readonly HeartState _s;
    private readonly HeartRules _rules;

    internal HeartView(HeartState s, HeartRules rules) { _s = s; _rules = rules; }

    private (Feeling Feeling, float Value)[]? _ranked;

    /// <summary>The feelings by strength (love counted at half: it is always there with the bond). Made once per view
    /// (the engine asks every second: no list per property read).</summary>
    public IReadOnlyList<(Feeling Feeling, float Value)> Ranked => _ranked ??= Rank();

    private (Feeling Feeling, float Value)[] Rank()
    {
        var r = new (Feeling Feeling, float Value)[Sahar.Core.Heart.Feelings.Count];
        for (int i = 0; i < r.Length; i++) r[i] = ((Feeling)i, _s.Feel[i]);
        static float Lead((Feeling Feeling, float Value) x) => x.Feeling == Feeling.Love ? x.Value * 0.5f : x.Value;
        Array.Sort(r, (a, b) => Lead(b).CompareTo(Lead(a)) is var c && c != 0 ? c : ((int)a.Feeling).CompareTo((int)b.Feeling));
        return r;
    }

    public (Feeling Feeling, float Value) Dominant => Ranked[0];

    /// <summary>The nearest existing face for a feeling (spec §6.1: until H2 draws the missing ones).</summary>
    public static string FaceFor(Feeling f) => f switch
    {
        Feeling.Joy or Feeling.Gratitude or Feeling.Relief => "break",
        Feeling.Excitement or Feeling.Pride or Feeling.Missing => "back",
        Feeling.Tenderness or Feeling.Shyness => "screenshot",
        Feeling.Curiosity => "notification",
        Feeling.Calm => "idle",
        Feeling.Surprise => "dragged",
        Feeling.Worry or Feeling.Sadness => "offline",
        Feeling.Disappointment or Feeling.Boredom => "dnd",
        Feeling.Frustration or Feeling.Tension => "hot",
        Feeling.Anger => "angry",
        Feeling.Sleepy => "sleep",
        Feeling.Jealousy => "poked",
        Feeling.Love => "claude-done",
        _ => "idle",
    };

    /// <summary>Her resting face now, or null (no feeling but calm reaches <see cref="FaceAt"/>).</summary>
    public string? Face
    {
        get
        {
            // Calm is her base state (her own idle face): the strongest other feeling decides.
            var ranked = Ranked;
            var (f, v) = ranked[0].Feeling != Feeling.Calm ? ranked[0] : ranked[1];
            float lead = f == Feeling.Love ? v * 0.5f : v;
            return lead < FaceAt ? null : FaceFor(f);
        }
    }

    /// <summary>The mood's colour and how much of it mixes into the expression's colours (0 = none, at most 0.35).</summary>
    public (Mood Mood, float Amount) Tint
    {
        get
        {
            float v = _s.Valence, e = _s.Energy;
            if (_s[Feeling.Love] >= 0.5f && v > 0) return (Mood.Love, 0.2f);
            Mood m = v > 0.2f && e > 0.2f ? Mood.Excited : v > 0.2f ? Mood.Happy : v < -0.2f && e < 0 ? Mood.Dim
                : v < -0.2f ? Mood.Cold : e < -0.35f ? Mood.Sleepy : Mood.Calm;
            if (m == Mood.Calm) return (Mood.Calm, 0f);
            float amount = Math.Clamp(Math.Max(Math.Abs(v), Math.Abs(e)) * 0.4f, 0.08f, 0.35f);
            return (m, MathF.Round(amount * 20) / 20);   // steps of 0.05: no redraw for a hair's change
        }
    }

    /// <summary>Her own actions come this much sooner (&lt; 1) or later (&gt; 1): lively and bored = sooner, tired = later.</summary>
    public float Tempo => Math.Clamp(1f - 0.25f * _s.Energy - 0.2f * _s[Feeling.Boredom], 0.7f, 1.4f);

    /// <summary>A multiplier on a life action's weight (spec §6: lively = hops and dance, tired = stretch, yawn, nap,
    /// bored = the butterfly and the moon).</summary>
    public float Bias(LifeAction a)
    {
        float e = _s.Energy, bored = _s[Feeling.Boredom], curious = _s[Feeling.Curiosity];
        float k = 1f;
        bool lively = a is LifeAction.Dance or LifeAction.HopIcons or LifeAction.HopWindows or LifeAction.CelebrateLoop or LifeAction.Flight;
        bool rest = a is LifeAction.Stretch or LifeAction.Yawn or LifeAction.Breathe or LifeAction.SleepInCorner;
        if (e > 0.3f && lively) k *= 1 + e;
        if (e < -0.3f) { if (rest) k *= 1 + 1.5f * -e; if (lively) k *= 0.5f; }
        if (bored >= FaceAt && a is LifeAction.ChaseButterfly or LifeAction.PlayWithMoon or LifeAction.MoonToss) k *= 1 + 2 * bored;
        if (curious >= FaceAt && a is LifeAction.Curious or LifeAction.PeekTaskbar or LifeAction.WatchYou) k *= 1 + curious;
        return k;
    }

    public Need TopNeed => (Need)Array.IndexOf(_s.Needs, _s.Needs.Max());

    /// <summary>Her mood in words (Arabic).</summary>
    public string MoodWords =>
        (_s.Valence > 0.2f ? "مبسوطة" : _s.Valence < -0.2f ? "زعلانة شوي" : "عادية") + " و" +
        (_s.Energy > 0.2f ? "نشيطة" : _s.Energy < -0.2f ? "تعبانة" : "هادية");

    /// <summary>The model's view of her heart (it replaces the old fixed «calm»): the strongest two (≥ 0.1) with their
    /// strength, the mood, the highest need. Short (≤ 90 characters); no event, no time, nothing of his.</summary>
    public string Feelings
    {
        get
        {
            var top = Ranked.Where(x => x.Feeling != Feeling.Calm && x.Value >= 0.1f).Take(2)
                .Select(x => Sahar.Core.Heart.Feelings.Of(x.Feeling).Arabic + " " + x.Value.ToString("0.0", CultureInfo.InvariantCulture)).ToList();
            var lead = top.Count > 0 ? string.Join("، ", top) : "هادية";
            return lead + " · مزاج: " + MoodWords + " · بدها: " + Sahar.Core.Heart.Feelings.NeedArabic[(int)TopNeed];
        }
    }

    /// <summary>What she might talk about on her own (the gate still decides whether she talks). Null: nothing.</summary>
    public string? Topic =>
        _s[Feeling.Worry] >= FaceAt ? TopicCheckIn
        : _s[Feeling.Missing] >= FaceAt && _rules.WelcomeAvailable ? TopicWelcome
        : _s[Feeling.Pride] >= FaceAt ? TopicShare
        : _s[Feeling.Curiosity] >= FaceAt || _s[Need.Curiosity] >= 0.6f ? TopicAsk
        : null;

    /// <summary>A topic in her prompt's words (no guilt, no pressure: §7.1, §7.6).</summary>
    public static string TopicWords(string topic, bool her) => topic switch
    {
        TopicCheckIn => her ? "تطمّني عليها بلطف، بلا ضغط" : "تطمّني عليه بلطف، بلا ضغط",
        TopicWelcome => her ? "ترحيب فرحان برجعتها، مرة وحدة، بلا عتب" : "ترحيب فرحان برجعته، مرة وحدة، بلا عتب",
        TopicShare => her ? "شاركيها شي حلو خلّص" : "شاركيه شي حلو خلّص",
        TopicAsk => her ? "سؤال صغير عنها أو عن شغلها" : "سؤال صغير عنه أو عن شغله",
        _ => "",
    };
}
