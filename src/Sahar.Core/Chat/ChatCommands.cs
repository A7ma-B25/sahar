using System.Text;
using Sahar.Core.Find;
using Sahar.Core.Games;
using Sahar.Core.Motion;
using Sahar.Core.Open;
using Sahar.Core.Text;
using Sahar.Core.Tools;

namespace Sahar.Core.Chat;

/// <summary>What a chat line asks for (spec §5.1; owner ruling 0.9 adds games and her moves).</summary>
/// <remarks>0.23 bug 22: <see cref="TimerStop"/> — «وقّف المؤقت» stops the running timer at once (from the card, the chat and
/// Claude's door), never a turn of her brain.
/// 0.24 Mark I-b: <see cref="ScreenLook"/> — «شو عالشاشة؟» asks for her deeper look at his front window (local; with
/// «أونلاين» in the same line, <see cref="ChatCommand.Online"/>).
/// 0.32.1: <see cref="Open"/>, <see cref="Find"/>, <see cref="FindStop"/> — «افتحي …», «دوّري …», «وقّفي»: the engine parses them from his
/// whole line; <see cref="ChatCommands.Parse"/> never returns them.</remarks>
public enum ChatKind { Empty, Timer, Note, Hush, Sleep, Play, Game, Move, Prayer, Greeting, Unknown, TimerStop, ScreenLook, Open, Find, FindStop }

/// <summary>
/// One parsed chat line. Timer: <see cref="Minutes"/>, or <see cref="OutOfRange"/> when the number is not 1–600.
/// Note: <see cref="Text"/> exactly as typed (null = no text). Hush: <see cref="HushFor"/> (null = until you say).
/// Game: <see cref="Game"/>. Move: <see cref="Move"/> (null = a soul hop, «نطّي»).
/// </summary>
public sealed record ChatCommand(ChatKind Kind, int? Minutes = null, string? Text = null, TimeSpan? HushFor = null, bool OutOfRange = false,
    GameKind? Game = null, MotionKind? Move = null, TimeSpan? Duration = null, bool Online = false, OpenTarget? Open = null, FindRequest? Find = null)
{
    /// <summary>A timer: its length (0.15.0: seconds and hours too); <see cref="Minutes"/> is set when it is whole minutes.</summary>
    public static ChatCommand TimerFor(TimeSpan length) =>
        new(ChatKind.Timer, length.TotalSeconds % 60 == 0 ? (int)length.TotalMinutes : null, Duration: length);
}

/// <summary>
/// Her local chat commands (v1, no AI): Arabic or English, any digits (Latin, Arabic-Indic, Persian), diacritics and
/// tatweel ignored. The first word decides (a leading «يلا» is skipped); a note keeps its text exactly as typed.
/// </summary>
public static class ChatCommands
{
    /// <summary>2ج spec §5.3/§5.5: the fast path runs a clean command only when no brain can take the line (stopping a
    /// running find is a button, so it always runs). Free words, greetings and an out-of-range timer always go to a brain.
    /// His call (09/12, «القواعد بتضل اختصار للأكيد بس»): the sure screen ask («شو عالشاشة؟») always looks, so a small
    /// local brain never answers it without looking.</summary>
    public static bool FastPath(ChatKind kind, bool outOfRange, bool brain) =>
        kind is ChatKind.FindStop or ChatKind.ScreenLook || !brain && kind is not (ChatKind.Unknown or ChatKind.Greeting) && !(kind == ChatKind.Timer && outOfRange);

    /// <summary>12/12 laptop trial: whether a brain can take a command — it is there and can call tools (its bench did not
    /// judge it chat-only; CI's script model always can). A chat-only brain still gets free words; commands go to the parser.</summary>
    public static bool BrainActs(bool ready, Sahar.Core.Mind.Runtime.ModelAbility? ability, bool script) =>
        ready && (script || ability != Sahar.Core.Mind.Runtime.ModelAbility.ChatOnly);

    public const int DefaultTimerMinutes = 25;

    private static readonly HashSet<string> Polite = ["حطيلي", "حطلي", "شغليلي", "شغلي", "اعمليلي", "اعملي", "بدي", "سجلي", "سجليلي", "اكتبيلي", "ضيفي"];
    private static readonly HashSet<string> TimerWords = ["مؤقت", "موقت", "المؤقت", "الموقت", "تايمر", "التايمر", "timer"];
    private static readonly HashSet<string> StopWords = ["وقف", "وقفي", "الغي", "لغي", "الغ", "سكر", "سكري", "stop", "cancel", "end"];
    private static readonly HashSet<string> NoteWords = ["ملاحظة", "ملاحظه", "note"];
    private static readonly HashSet<string> HushWords = ["اسكتي", "اسكت", "hush", "quiet"];
    private static readonly HashSet<string> SleepWords = ["نامي", "نام", "sleep"];
    private static readonly HashSet<string> PlayWords = ["نلعب", "العب", "play"];
    private static readonly HashSet<string> PrayerWords = ["الصلاة", "الصلاه", "صلاة", "prayer"];
    private static readonly HashSet<string> GreetingWords = ["كيفك", "شلونك", "مرحبا", "اهلين", "اهلا", "هلا", "السلام", "hi", "hello", "hey"];

    private static readonly string[] ScreenAsks =
    [
        "شو عالشاشة", "شو عالشاشه", "شو على الشاشة", "شو على الشاشه", "شو في عالشاشة", "شو في على الشاشة", "شو بالشاشة",
        "شوفي الشاشة", "شوفي الشاشه", "شوفي شاشتي", "طلعي عالشاشة", "اطلعي عالشاشة", "طلعي على الشاشة", "شو شايفة عالشاشة",
        "what's on my screen", "what’s on my screen", "whats on my screen", "what is on my screen", "look at my screen",
    ];
    private static readonly HashSet<string> ScreenVerbs = ["شوفي", "طلعي", "اطلعي", "look"];
    private static readonly HashSet<string> ScreenIn = ["على", "في", "ع", "فى"];

    /// <summary>Bug 6: «شو شايفة؟», «شو على الشاشة», «شوفي الشاشة وقليلي …» — a short line (≤ 8 whole words; ة/ه folded here only) with a screen
    /// word and an ask, or «شو شايفة». The fixed list stays as extra positives. «شو هالصفحة» has no screen word: the page read keeps it.</summary>
    public static bool IsScreenAsk(string line)
    {
        var w = Normalize(line).Split([' ', '?', '؟', '!', '.', '،', ','], StringSplitOptions.RemoveEmptyEntries).Select(t => t.Replace('ة', 'ه')).ToArray();
        if (w.Length is 0 or > 8) return false;
        static bool Screen(string t) => t.StartsWith('ع') || t.StartsWith('ب') || t.StartsWith('و') ? Screen(t[1..]) : t is "شاشه" or "الشاشه";
        bool At(int i) => i < w.Length && Screen(w[i]);
        bool Prefixed(int i) => i < w.Length && w[i][0] is 'ع' or 'ب' && Screen(w[i]);   // «شو الشاشة الأحسن للألعاب» is chat; «شو عالشاشة» is not
        // «شو» + screen word, «شو على/في» + screen word, or «شو شايفة» alone (or with only filler / a screen word after it).
        bool Ask(int i) => w[i] is "شو" && i + 1 < w.Length && (Prefixed(i + 1) || (ScreenIn.Contains(w[i + 1]) && At(i + 2))
            || (w[i + 1] is "شايفه" && w[(i + 2)..].All(t => Filler.Contains(t) || Screen(t))));
        // the look verb sits right before the screen word («شوفي الشاشة», «طلعي عالشاشة»)
        bool Look(int i) => ScreenVerbs.Contains(w[i]) && i + 1 < w.Length && (At(i + 1) || (ScreenIn.Contains(w[i + 1]) && At(i + 2)));
        int first = w[0] is HerName.Plain or "يا" ? Math.Min(1 + (w.Length > 1 && w[0] == "يا" ? 1 : 0), w.Length - 1) : 0;   // a search ask stays a search
        if (SearchVerbs.Contains(w[first])) return false;
        return Enumerable.Range(0, w.Length).Any(i => Ask(i) || Look(i));
    }

    private static readonly HashSet<string> SearchVerbs = ["دوري", "دوريلي", "دوريلنا", "فتشي", "فتشيلي", "ابحثي", "ابحثيلي", "search"];
    private static readonly HashSet<string> Filler = ["هلق", "هون", HerName.Plain, "يا", "الان"];

    private static readonly HashSet<string> OnlineWords = ["اونلاين", "بالنت", "بالانترنت", "online"];

    public static ChatCommand Parse(string text)
    {
        var norm = Normalize(text ?? "");
        if (norm.Length == 0) return new(ChatKind.Empty);
        if (norm == "be quiet") return new(ChatKind.Hush);
        var words = norm.Split(' ');
        // 0.24 «شو عالشاشة؟»: a short line that asks for it (a leading «سحر» is fine), «أونلاين» in it sends it online.
        var plain = " " + string.Join(' ', norm.Split([' ', '?', '؟', '!', '.', '،', ','], StringSplitOptions.RemoveEmptyEntries)) + " ";
        if ((words.Length <= 7 && ScreenAsks.Any(p => plain.Contains(" " + p + " ", StringComparison.Ordinal))) || IsScreenAsk(text ?? ""))
            return new(ChatKind.ScreenLook, Online: OnlineWords.Any(w => plain.Contains(" " + w + " ", StringComparison.Ordinal)));
        int skip = words.Length > 1 && words[0] == "يلا" ? 1 : 0;
        // 0.14.1: «حطيلي مؤقت 5 دقايق», «سجلي ملاحظة: …» — a polite verb before a command word is skipped too.
        if (words.Length > skip + 1 && Polite.Contains(words[skip]) && (TimerWords.Contains(words[skip + 1]) || NoteWords.Contains(words[skip + 1].TrimEnd(':'))))
            skip++;
        var first = words[skip].TrimEnd(':', '،');
        var rest = string.Join(' ', words.Skip(skip + 1));

        // 0.23 bug 22: «وقّف المؤقت», «وقفي التايمر», «الغي المؤقت», «stop the timer».
        if (StopWords.Contains(first) && words.Skip(skip + 1).Where(w => w is not ("the" or "my")).FirstOrDefault() is { } what && TimerWords.Contains(what))
            return new(ChatKind.TimerStop);

        if (TimerWords.Contains(first))
        {
            if (rest.Length == 0) return ChatCommand.TimerFor(TimeSpan.FromMinutes(DefaultTimerMinutes));
            return TimerInput.ParseDuration(rest) is { } d ? ChatCommand.TimerFor(d) : new(ChatKind.Timer, OutOfRange: true);
        }
        if (NoteWords.Contains(first))
        {
            var note = AfterWords(text!, skip + 1);
            return new(ChatKind.Note, Text: note.Length == 0 ? null : note);
        }
        if (HushWords.Contains(first))
        {
            var span = HushDuration(rest);
            // 1ج: a time she could not read is asked about (her brain), never a silence without an end
            return span is null && TimerInput.SaysTime(rest) ? new(ChatKind.Unknown) : new(ChatKind.Hush, HushFor: span);
        }
        if (SleepWords.Contains(first)) return new(ChatKind.Sleep);
        if (PlayWords.Contains(first))
            return GameNamed(rest) is { } g ? new(ChatKind.Game, Game: g) : new(ChatKind.Play);
        if (first is "ارقصي" or "dance") return new(ChatKind.Move, Move: MotionKind.Dance);
        if (first is "تمطي" or "stretch") return new(ChatKind.Move, Move: MotionKind.Stretch);
        if (first is "نطي" or "hop" or "jump") return new(ChatKind.Move);
        if (PrayerWords.Contains(first)) return new(ChatKind.Prayer);
        if (GreetingWords.Contains(first)) return new(ChatKind.Greeting);
        return new(ChatKind.Unknown);
    }

    /// <summary>Trimmed; tatweel and diacritics dropped; أ إ آ → ا; any digits → 0–9; lower case; single spaces; no trailing punctuation.</summary>
    public static string Normalize(string text)
    {
        var b = new StringBuilder(text.Length);
        bool space = false;
        foreach (var raw in Digits.ToLatin(text))
        {
            var ch = raw;
            if (ch == 'ـ' || ch is >= 'ً' and <= 'ْ' || ch == 'ٰ') continue;
            if (ch is 'أ' or 'إ' or 'آ') ch = 'ا';
            if (char.IsWhiteSpace(ch)) { space = b.Length > 0; continue; }
            if (space) { b.Append(' '); space = false; }
            b.Append(char.ToLowerInvariant(ch));
        }
        var s = b.ToString();
        return s.TrimEnd('.', '!', '?', '؟', '،', ',', ' ');
    }

    /// <summary>The original text after its first <paramref name="n"/> words, trimmed (a note keeps its own spelling).</summary>
    private static string AfterWords(string original, int n)
    {
        var s = original.Trim();
        for (int i = 0; i < n && s.Length > 0; i++)
        {
            int at = 0;
            while (at < s.Length && !char.IsWhiteSpace(s[at])) at++;
            s = s[at..].TrimStart();
        }
        return s.Trim();
    }

    private static TimeSpan? HushDuration(string rest) => rest switch
    {
        "half an hour" or "half hour" => TimeSpan.FromMinutes(30),
        "an hour" => TimeSpan.FromHours(1),
        _ => TimerInput.ParseDuration(rest),
    };

    private static GameKind? GameNamed(string rest) => rest switch
    {
        "الحقني" or "الحقيني" or "chase" => GameKind.Chase,
        "غمضلي" or "غميضة" or "hide" or "hide and seek" => GameKind.HideSeek,
        "الطابة" or "طابة" or "ball" => GameKind.Ball,
        "النجوم" or "لقط النجوم" or "stars" => GameKind.Stars,
        _ => null,
    };
}
