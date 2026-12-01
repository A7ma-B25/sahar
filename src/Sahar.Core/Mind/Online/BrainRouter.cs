using Sahar.Core.Mind.Safety;

namespace Sahar.Core.Mind.Online;

/// <summary>Which brain answers a turn.</summary>
public enum BrainChoice { Local, Online }

/// <summary>What the router reads (spec 0.17 §5). <see cref="Toggle"/>: the chat window's «أونلاين»/«محلي» (online | local;
/// null = online). <see cref="AnyOnline"/>: a provider in the chain has a key and is not out for today.</summary>
public sealed record RouteInput(string Source, bool Window, string? Toggle, bool LocalOnly, bool Consent, string Line, bool AnyOnline, bool Distress = false)
{
    /// <summary>0.19: the names of his announced MCP tools and their servers (a line naming one runs it locally).</summary>
    public IReadOnlyList<string> ToolWords { get; init; } = [];
    /// <summary>0.27 (fix round 2 ruling 5): research.start is offered now; otherwise «ابحثيلي…» routes as before 0.27.</summary>
    public bool ResearchOffered { get; init; }
}

/// <summary>
/// The deterministic router (spec 0.17 §5; research lesson 2: route before you think; no LLM routing). Everything
/// that does something, every background turn and every draft stays with the local decision-JSON brain; only the chat
/// window's free words may go online, and only with his consent, a key, and «محلي فقط» off. Pure.
/// </summary>
public static class BrainRouter
{
    public static (BrainChoice Brain, string Reason) Decide(RouteInput r)
    {
        if (r.Source == "draft") return (BrainChoice.Local, "draft");
        if (r.Source != "chat") return (BrainChoice.Local, "background");
        // Review I2: a distress cue gets the fixed reply from the local runner, which also keeps her quiet a day after.
        if (r.Distress) return (BrainChoice.Local, "distress");
        if (r.LocalOnly) return (BrainChoice.Local, "local-only");
        if (!r.Consent) return (BrainChoice.Local, "no-consent");
        if (!r.Window) return (BrainChoice.Local, "card");
        if (r.Toggle == "local") return (BrainChoice.Local, "toggle");
        if (Intents.Action(r.Line)) return (BrainChoice.Local, "action");
        // 0.27 Jarvis (spec §5.1): «ابحثيلي…» is research.start, a decision only her local brain can make.
        if (r.ResearchOffered && Intents.Research(r.Line)) return (BrainChoice.Local, "research");
        // 0.19 review: a picture, a voice clip or one of his tools is a tool call: online replies never run tools.
        if (Intents.Media(r.Line) || Intents.Names(r.Line, r.ToolWords)) return (BrainChoice.Local, "tool");
        // 0.26.1 (#10): «شو شايفة على شاشة الجهاز؟» is her local eyes (the projector lives there), never the online brain.
        if (Intents.Screen(r.Line)) return (BrainChoice.Local, "screen");
        if (!r.AnyOnline) return (BrainChoice.Local, "no-provider");
        return (BrainChoice.Online, "chat");
    }
}

/// <summary>
/// Two word lists on folded text (whole words, Arabic's attached و ف ب ل ال allowed; * = a stem): does a line ask her
/// to DO something (her tools: timers, reminders, music, prayer, weather, Quran, notes, games, moves, hush, sleep,
/// opening things), or to WRITE/EXPLAIN (long words are welcome online)? Action wins over writing. Pure.
/// </summary>
public static class Intents
{
    // Strong: asking her to DO a thing (her tool verbs, and the objects only a tool makes: a timer, a reminder, a note).
    private static readonly string[] ActionWords = Phrases.FoldAll([
        "مؤقت*", "موقت*", "تايمر", "منبه", "ذكريني*", "ذكرني*", "تذكير*", "نبهيني*", "فيقيني*", "صحيني*",
        "ملاحظه*", "سجلي*", "احفظي*", "دوني*", "سمعيني*",
        "العبي*", "نلعب", "غميضه", "الحقيني", "الحقني", "ارقصي", "نطي", "تمطي",
        "اسكتي", "اسكت", "نامي", "اختفي", "تخبي*", "علي الصوت", "وطي الصوت",
        "شغلي*", "شغليلي*", "وقفي*", "وقفيلي*", "طفي*", "طفيلي*", "سكري*", "سكريلي*", "افتحي*", "افتحيلي*", "حطيلي*", "حطلي*",
        "كمليلي", "رجعيلي", "الغي*", "امسحي*", "انسخي*",
        "timer", "remind*", "alarm", "take a note", "save a note", "let's play", "play with me", "play some", "dance", "hush",
        "be quiet", "go to sleep", "open the", "open my", "turn on", "turn off", "set a", "volume", "next song",
    ]);

    // Weak: a topic her tools also cover (the weather, music, prayer, the Quran…): an action unless he asks her to write
    // or explain about it (review: «اكتبلي شعر عن المطر» is words, not the weather card).
    private static readonly string[] TopicWords = Phrases.FoldAll([
        "موسيقى", "موسيقا", "غنيه", "اغنيه", "اغاني", "صوت", "صلاه", "اذان", "طقس", "مطر", "شتي", "حراره", "قرآن", "قران", "سوره",
        "تلاوه", "لعبه", "نسخ", "الحافظه", "الكليب بورد", "بطاريه",
        "music", "song", "prayer", "adhan", "weather", "quran", "surah", "clipboard", "battery",
    ]);

    private static readonly string[] WritingWords = Phrases.FoldAll([
        "اكتبلي", "اكتبيلي", "اكتبي", "اكتب", "اشرحلي", "اشرحيلي", "اشرحي", "اشرح", "فسرلي", "فسريلي", "فسري", "ترجملي", "ترجميلي",
        "ترجمي", "لخصلي", "لخصيلي", "لخصي", "حللي", "حلليلي", "صيغيلي", "صيغلي", "عدليلي", "صححيلي", "صححلي", "قارنيلي", "ساعديني اكتب",
        "شو الفرق بين", "ليش بيصير", "كيف بيشتغل", "كيف بتشتغل",
        "write", "explain", "translate", "summarize", "summarise", "rewrite", "draft an", "compare", "how does", "why does",
    ]);

    public const int LongLine = 160;

    // 0.19 → 0.20: image.make and voice.make, in his words. A drawing verb is enough («بدي ترسمي» went online in his first
    // test); a picture noun needs a request beside it (plain talk about a photo stays online).
    private static readonly string[] DrawWords = Phrases.FoldAll([
        "ارسم*", "ترسم*", "نرسم*", "رسميلي*", "رسملي*", "رسميلنا*", "رسمها", "رسميها",
        "draw", "draw me", "paint me", "sketch me",
    ]);

    private static readonly string[] PictureWords = Phrases.FoldAll([
        "صوره", "صورة", "صور", "رسمه", "رسمة", "لوحه",
        "picture", "pic", "image", "drawing", "painting", "illustration",
    ]);

    private static readonly string[] RequestWords = Phrases.FoldAll([
        "بدي", "بدنا", "ممكن", "اعمليلي*", "اعملي", "اعملّي", "سويلي*", "اعطيني", "عطيني", "ابعتيلي*", "ابعتلي*", "بعتيلي*",
        "جيبيلي*", "طلعيلي*", "ولديلي*", "فرجيني*", "وريني*",
        "make", "make me", "give me", "send me", "generate", "create", "i want", "i'd like", "show me",
    ]);

    private static readonly string[] VoiceWords = Phrases.FoldAll([
        "ملف صوتي", "مقطع صوتي", "تسجيل صوتي", "رساله صوتيه", "صوتيه", "قولي بصوت*", "قوليلي بصوت*", "قوليها بصوت*",
        "قولها بصوت*", "احكيها بصوت*",
        "voice clip", "audio clip", "voice note", "voice message", "say it out loud", "read it out loud", "say it in your voice",
    ]);

    private static readonly string[] RecordWords = Phrases.FoldAll(["سجلي*", "سجليلي*", "record*"]);
    private static readonly string[] SoundWords = Phrases.FoldAll(["صوت*", "بصوت*", "voice", "audio"]);

    /// <summary>0.20: "image" | "voice" when he asks for a picture or a voice clip (and not to write about one); else null.</summary>
    public static string? MediaKind(string? line)
    {
        var f = Phrases.Fold(line);
        if (f.Length == 0 || Phrases.Any(f, WritingWords)) return null;
        if (Phrases.Any(f, VoiceWords) || (Phrases.Any(f, RecordWords) && Phrases.Any(f, SoundWords))) return "voice";
        if (Phrases.Any(f, DrawWords) || (Phrases.Any(f, PictureWords) && Phrases.Any(f, RequestWords))) return "image";
        return null;
    }

    /// <summary>0.19: does he ask for a picture or a voice clip (and not to write about one)?</summary>
    public static bool Media(string? line) => MediaKind(line) is not null;

    /// <summary>0.19: does the line name one of his tools or servers (whole words; 3+ letters)?</summary>
    public static bool Names(string? line, IReadOnlyList<string> words)
    {
        if (words.Count == 0) return false;
        var f = Phrases.Fold(line);
        if (f.Length == 0) return false;
        var names = words.SelectMany(w => new[] { w, w.Replace('_', ' ').Replace('-', ' ') }).Where(w => w.Trim().Length >= 3);
        return Phrases.Any(f, Phrases.FoldAll(names));
    }

    // 0.26.1 (#10): a question about what is on his screen is a look through her local eyes («شو عالشاشة؟»).
    private static readonly string[] ScreenWords = Phrases.FoldAll([
        "شاشه*", "شاشت*", "عالشاشه", "شو شايفه", "شو عم تشوفي", "شوفي", "بتشوفي", "شايفه شي",
        "screen", "what do you see", "look at my",
    ]);

    /// <summary>0.26.1: does he ask what she sees on his screen? Local: only her local brain has the eyes.</summary>
    public static bool Screen(string? line)
    {
        var f = Phrases.Fold(line);
        return f.Length > 0 && Phrases.Any(f, ScreenWords);
    }

    // 0.27 Jarvis (spec §1, §5.1): asking her to research something (research.start, handed to Hermes). Fix round 1: only an
    // imperative at the start of the line (after her name), never a line that merely contains the word.
    private static readonly string[] ResearchStarts = Phrases.FoldAll([
        "ابحثيلي", "ابحثيلنا", "ابحثي عن", "ابحثي على", "ابحثي ع", "دوريلي", "دوريلنا", "فتشيلي", "فتشيلنا", "شوفيلي عن", "شوفيلي شو",
        "research",
    ]);
    private static readonly string[] HerNames = Phrases.FoldAll(["يا سحر", "سحر", "سحوره", "يا سحوره"]);

    /// <summary>0.27: does he ask her to research something (a job for Hermes)? Routed to her local decision brain.</summary>
    public static bool Research(string? line)
    {
        var f = Phrases.Fold(line).TrimStart(' ', '،', ',', '!', '.');
        foreach (var n in HerNames.OrderByDescending(n => n.Length))
            if (f.StartsWith(n + " ", StringComparison.Ordinal) || f.StartsWith(n + "،", StringComparison.Ordinal) || f.StartsWith(n + ",", StringComparison.Ordinal))
            { f = f[n.Length..].TrimStart(' ', '،', ',', '!', '.'); break; }
        return ResearchStarts.Any(p => f.StartsWith(p, StringComparison.Ordinal) && (f.Length == p.Length || !char.IsLetterOrDigit(f[p.Length])));
    }

    public static bool Action(string? line)
    {
        var f = Phrases.Fold(line);
        if (f.Length == 0) return false;
        if (Phrases.Any(f, ActionWords)) return true;
        return Phrases.Any(f, TopicWords) && !Phrases.Any(f, WritingWords);
    }

    public static bool Writing(string? line)
    {
        if (line is null) return false;
        if (line.Trim().Length >= LongLine) return true;
        var f = Phrases.Fold(line);
        return f.Length > 0 && Phrases.Any(f, WritingWords);
    }
}
