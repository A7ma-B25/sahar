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

    /// <summary><paramref name="played"/>: the speakers played into the piece, so the words after her name may be a video's: never the whole of it yet.</summary>
    public static WakeNext After(WakeWord.Hit hit, bool capped, bool played = false) =>
        capped ? WakeNext.Listen : hit.Rest.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length switch { 0 => WakeNext.Listen, 1 => WakeNext.Short, _ => played ? WakeNext.Short : WakeNext.SameBreath };

    // whole lines whisper is known to write when nobody spoke (they come from video subtitles)
    private static readonly string[][] Ghosts = Phrases("شكرا للمشاهده", "شكرا لمشاهدتكم", "شكرا على المشاهده", "شكرا على مشاهدتكم", "اشتركوا في القناه", "اشتركوا بالقناه",
        "لا تنسوا الاشتراك في القناه", "ترجمه نانسي قنقر", "نانسي قنقر", "المترجم للقناه", "سبحان الله وبحمده", "thanks for watching", "thank you for watching", "please subscribe");
    // a word alone that may be all of his request after her name, and is only a sound in the room without it
    private static readonly string[][] Sounds = Phrases("موسيقى", "music", "you");

    /// <summary>Nobody spoke to her: a subtitle (after her name too: whisper is led to write it), a «[sound]», a stray letter.</summary>
    public static bool Noise(string text, bool follow = false)
    {
        var t = text.Trim();
        if (t.Length > 1 && (t[0], t[^1]) is ('[', ']') or ('(', ')') or ('*', '*') || t.StartsWith('♪')) return true;
        var said = Words(text);
        var rest = Unnamed(said);
        if (rest.Count == 0) return said.Count == 0;
        return rest is [{ Length: 1 } one] && !char.IsDigit(one[0]) || Covered(rest, Ghosts) || follow && Covered(rest, Sounds);
    }

    /// <summary>Only «سحر», «يا سحر», «سحر…».</summary>
    public static bool OnlyName(string text) => Words(text) is { Count: > 0 } said && Unnamed(said).Count == 0;

    private static readonly string[][] Byes = Phrases("خلص", "خلاص", "خلصنا", "بس", "شكرا", "شكرا الك", "يسلمو", "يسلموا", "يعطيكي العافيه", "يعطيك العافيه", "الله يعطيكي العافيه",
        "الله يعطيك العافيه", "تسلمي", "باي", "سلام", "مع السلامه", "تصبحي على خير", "لا شكرا", "bye", "thanks", "thank you", "that is all");
    private static readonly string[][] Around = Phrases("تمام", "اي", "طيب", "كتير", "لا");

    /// <summary>The whole line is goodbyes, small words around them and her name — and one real goodbye at least («إي» is an answer).</summary>
    public static bool Goodbye(string text)
    {
        var said = Unnamed(Words(text));
        return Covered(said, [.. Byes, .. Around]) && !Covered(said, Around);
    }

    private static string[][] Phrases(params string[] lines) => [.. lines.Select(l => Words(l).ToArray()).OrderByDescending(p => p.Length)];

    private static List<string> Unnamed(List<string> words) => [.. words.Where(w => w != "يا" && !WakeWord.Forms.Contains(w))];

    /// <summary>The words are these phrases one after another, with nothing between (the longest first).</summary>
    private static bool Covered(List<string> words, string[][] phrases)
    {
        if (words.Count == 0) return false;
        for (int at = 0; at < words.Count;)
        {
            if (phrases.FirstOrDefault(p => p.Length <= words.Count - at && words.Skip(at).Take(p.Length).SequenceEqual(p)) is not { } p) return false;
            at += p.Length;
        }
        return true;
    }

    /// <summary>Folded, letters and digits only.</summary>
    private static List<string> Words(string text) =>
        [.. new string([.. ArabicFold.Fold(text).Select(c => char.IsLetterOrDigit(c) ? c : ' ')]).Split(' ', StringSplitOptions.RemoveEmptyEntries)];
}
