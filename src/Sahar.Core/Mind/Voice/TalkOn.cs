using Sahar.Core.Text;

namespace Sahar.Core.Mind.Voice;

/// <summary>What her ear does after her name: waits for his words, waits a moment more (one word after the name may be all
/// of it, or the start of it), or takes the same breath as it is.</summary>
public enum WakeNext { Listen, Short, SameBreath }

/// <summary>
/// 0.29 «حكي متواصل»: after she answers him aloud her ear opens once more for a few seconds without «سحر» — only when he
/// turned it on, never while something says quiet, at most <see cref="Most"/> times in a row (a TV in the room would talk to
/// her all night), and not after a goodbye. Also what whisper writes for a noise, which is never a request. Pure.
/// </summary>
public sealed class TalkOn
{
    public const int Most = 5;
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(6), Breath = TimeSpan.FromSeconds(1.5);

    private int _times;
    private bool _over;

    /// <summary>He called her by name (or pressed the key): a new talk.</summary>
    public void Named() => (_times, _over) = (0, false);

    public void Heard(string text) => _over = Goodbye(text);

    public void Followed() => _times++;

    public bool MayFollow(bool on, bool quiet) => on && !quiet && !_over && _times < Most;

    public static WakeNext After(WakeWord.Hit hit, bool capped) =>
        capped ? WakeNext.Listen : hit.Rest.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length switch { 0 => WakeNext.Listen, 1 => WakeNext.Short, _ => WakeNext.SameBreath };

    // whole lines whisper is known to write when nobody spoke (they come from video subtitles)
    private static readonly string[] Ghosts = ["شكرا للمشاهده", "شكرا لمشاهدتكم", "شكرا على المشاهده", "اشتركوا في القناه", "لا تنسوا الاشتراك في القناه", "ترجمه نانسي قنقر",
        "نانسي قنقر", "سبحان الله وبحمده", "موسيقى", "thanks for watching", "thank you for watching", "please subscribe", "music", "you"];
    private static readonly HashSet<string> GhostSet = [.. Ghosts.Select(Plain)];

    public static bool Noise(string text)
    {
        var said = Plain(text);
        return said.Length < 2 || GhostSet.Contains(said);
    }

    private static readonly string[] Byes = ["خلص", "خلصنا", "بس", "شكرا", "شكرا الك", "يسلمو", "يعطيكي العافيه", "تسلمي", "باي", "سلام", "مع السلامه", "تصبحي على خير", "لا شكرا",
        "bye", "thanks", "thank you", "that is all"];

    /// <summary>The whole line is goodbyes and her name, nothing else.</summary>
    public static bool Goodbye(string text)
    {
        var said = " " + Plain(text) + " ";
        foreach (var bye in Byes.Select(Plain).OrderByDescending(b => b.Length)) said = said.Replace(" " + bye + " ", "  ");
        return Plain(text).Length > 0 && said.Split(' ', StringSplitOptions.RemoveEmptyEntries).All(w => w is "يا" or "تمام" or "اي" or "طيب" or "كتير" || WakeWord.Forms.Contains(w));
    }

    /// <summary>Folded, letters only, one space between words.</summary>
    private static string Plain(string text) =>
        string.Join(' ', new string([.. ArabicFold.Fold(text).ToLowerInvariant().Select(c => char.IsLetter(c) ? c : ' ')]).Split(' ', StringSplitOptions.RemoveEmptyEntries));
}
