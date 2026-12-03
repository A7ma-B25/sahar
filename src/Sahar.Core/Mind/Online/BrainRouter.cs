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
    /// <summary>0.28: the answer needs a piece of one of his own files: it never leaves the laptop.</summary>
    public bool HisFile { get; init; }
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
        // 0.27 live bug 3: the time and the next prayer are answered by code (DirectCalls), never by a page or a guess.
        if (Intents.Clock(r.Line) != default) return (BrainChoice.Local, "clock");
        if (Intents.Action(r.Line)) return (BrainChoice.Local, "action");
        // 0.27 Jarvis (spec §5.1): «ابحثيلي…» is research.start, a decision only her local brain can make.
        if (r.ResearchOffered && Intents.Research(r.Line)) return (BrainChoice.Local, "research");
        // 0.19 review: a picture, a voice clip or one of his tools is a tool call: online replies never run tools.
        if (Intents.Media(r.Line) || Intents.Names(r.Line, r.ToolWords)) return (BrainChoice.Local, "tool");
        // 0.26.1 (#10): «شو شايفة على شاشة الجهاز؟» is her local eyes (the projector lives there), never the online brain.
        if (Intents.Screen(r.Line)) return (BrainChoice.Local, "screen");
        if (r.HisFile) return (BrainChoice.Local, "his-file");
        if (!r.AnyOnline) return (BrainChoice.Local, "no-provider");
        return (BrainChoice.Online, "chat");
    }
}

/// <summary>
/// Two word lists on folded text (whole words, Arabic's attached و ف ب ل ال allowed; * = a stem): does a line ask her
/// to DO something (her tools: timers, reminders, music, prayer, weather, Quran, notes, games, moves, hush, sleep,
/// opening things), or to WRITE/EXPLAIN (long words are welcome online)? Action wins over writing. Pure.
/// </summary>
public static partial class Intents
{
    // Strong: asking her to DO a thing (her tool verbs, and the objects only a tool makes: a timer, a reminder, a note).
    private static readonly string[] ActionWords = Phrases.FoldAll([
        "مؤقت*", "موقت*", "تايمر", "منبه", "ذكريني*", "ذكرني*", "تذكير*", "نبهيني*", "فيقيني*", "صحيني*",
        "ملاحظه*", "سجلي*", "احفظي*", "دوني*", "سمعيني*",
        "العبي*", "نلعب", "غميضه", "الحقيني", "الحقني", "ارقصي", "نطي", "تمطي",
        "اسكتي", "اسكت", "نامي", "اختفي", "تخبي*", "علي الصوت", "وطي الصوت",
        "شغلي*", "شغليلي*", "وقفي*", "وقفيلي*", "طفي*", "طفيلي*", "سكري*", "سكريلي*", "افتحي*", "افتحيلي*", "حطيلي*", "حطلي*",
        "كمليلي", "رجعيلي", "الغي*", "امسحي*", "انسخي*",
        // 0.27: asked another way («ممكن تفتحيلي…», «فيكي تشغليلي…»): still a request for her hands.
        "تفتحي*", "تشغلي*", "تسكري*", "تحطيلي*", "تحطلي", "تذكريني*", "تنبهيني*", "تفيقيني*", "تصحيني*", "تطفي*", "توقفي*",
        "تسجلي*", "تحفظي*", "تقفلي*", "تنيمي الجهاز", "تعلي", "تعليلي*", "توطي", "توطيلي*", "تصغريلي*", "تكبريلي*", "تلاقيلي*",
        "فتحيلي*", "اقفلي*", "قفلي", "قفليلي*", "صغريلي*", "كبريلي*", "وطيلي*", "عليلي*", "فوتي على", "فوتي ع", "لاقيلي*", "لقيلي*",
        "دوريلي على ملف*", "دوريلي ع ملف*", "علي السطوع", "وطي السطوع",
        "timer", "remind*", "alarm", "take a note", "save a note", "let's play", "play with me", "play some", "dance", "hush",
        "be quiet", "go to sleep", "open the", "open my", "turn on", "turn off", "set a", "volume", "next song",
        "can you open", "could you open", "please open", "can you close", "could you close", "please close",
        "lock my", "find my file",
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
    // ResearchOnly says «search» to her and nothing else (0.27 live bug 2: «بدي بحث موثّق…»); the rest may mean another tool,
    // so they are routed local but the model decides.
    private static readonly string[] ResearchOnly = Phrases.FoldAll([
        "ابحثيلي", "ابحثيلنا", "ابحثي عن", "ابحثي على", "ابحثي ع", "بدي بحث", "بدنا بحث", "ممكن بحث",
        "بدي تبحثيلي", "بدي ياكي تبحثيلي", "ممكن تبحثيلي", "فيكي تبحثيلي", "بتبحثيلي", "تبحثيلي",
        "سلمي هيرمز", "سلمي لهيرمز", "خلي هيرمز يبحث", "خلي هيرمز يدور", "قولي لهيرمز يبحث",
    ]);
    private static readonly string[] ResearchStarts =
    [
        .. ResearchOnly,
        .. Phrases.FoldAll(["دوريلي", "دوريلنا", "فتشيلي", "فتشيلنا", "شوفيلي عن", "شوفيلي شو", "اسألي هيرمز",
            "اعمليلي بحث", "اعملي بحث", "سويلي بحث", "research"]),
    ];
    private static readonly string[] HerNames = Phrases.FoldAll(["يا سحر", "سحر", "سحوره", "يا سحوره"]);

    private static readonly string[] DiaryWords = Phrases.FoldAll(["دفترك*", "دفتر", "دفاتر*", "يومياتك*", "مذكراتك*", "كتبتي", "diary", "journal"]);

    /// <summary>0.27: does he talk about her diary?</summary>
    public static bool Diary(string? line) => Phrases.Any(Phrases.Fold(line), DiaryWords);

    /// <summary>0.27: does he ask her to research something (a job for Hermes)? Routed to her local decision brain.</summary>
    public static bool Research(string? line) => Rest(line, ResearchStarts) is not null;

    // Not a job for Hermes: the browser he named, his own computer, screen or notes, her memory, a text to write.
    private static readonly string[] NotResearchWords = Phrases.FoldAll([
        "متصفح", "بغوغل", "بجوجل", "بقوقل", "بكروم", "على غوغل", "على جوجل", "on google", "in chrome", "browser",
        "عن ملف", "على ملف", "ملفي", "ملفاتي", "بالملفات", "مجلداتي", "بالمجلد", "بمجلد", "جهازي", "عالجهاز", "بالجهاز", "كمبيوتري",
        "تنزيلاتي", "بالتنزيلات", "سطح المكتب", "مستنداتي", "بالمستندات", "my files", "my documents",
        "شاشتي", "عالشاشة", "بالشاشة", "ذاكرتك", "ملاحظاتي", "دفترك", "عندي", "اكتبي*", "اكتبلي*",
    ]);
    // A second request in the same line, wherever it stands (any other action word counts only with its «و»: «وشغليلي…»).
    private static readonly string[] CommandWords = Phrases.FoldAll([
        "ذكريني*", "ذكرني*", "نبهيني*", "فيقيني*", "صحيني*", "حطيلي*", "افتحيلي*", "شغليلي*", "سمعيني*", "سجليلي*",
    ]);
    // Words that name no subject by themselves («ابحثيلي عنه»: only the conversation knows what).
    private static readonly HashSet<string> NoSubject = [.. Phrases.FoldAll([
        "عن", "على", "ع", "عنه", "عنو", "عنها", "عنهن", "عليه", "عليها", "هاد", "هاي", "هيدا", "هدول", "هيك", "شي", "فيه", "موثق", "بهيرمز", "هيرمز",
        "هلق", "بالنت", "لو", "سمحتي", "بالله", "انه", "انو",
    ])];

    /// <summary>0.27 live bug 1: a research request with a subject and nothing else, so code starts it with his words (no model
    /// picks the tool); <paramref name="minutes"/> his own limit («ابحثيلي 20 دقيقة عن…»). Whatever may mean something else, or
    /// something of his own, stays with the model: nothing of his leaves the laptop by a guess.</summary>
    public static bool PlainResearch(string? line, IReadOnlyList<string> toolWords, out int? minutes)
    {
        minutes = null;
        if (Rest(line, ResearchOnly) is not { } rest || Names(line, toolWords)) return false;
        if (Minutes().Match(rest) is { Success: true } m)
        {
            minutes = int.Parse(m.Groups[1].ValueSpan, System.Globalization.CultureInfo.InvariantCulture);
            rest = rest[m.Length..];
        }
        var f = Phrases.Fold(line);
        var words = rest.Split(Breaks, StringSplitOptions.RemoveEmptyEntries);
        return words.Any(w => !NoSubject.Contains(w)) && !Phrases.Any(f, NotResearchWords) && !Phrases.Any(f, CommandWords)
            && !words.Any(w => w[0] == 'و' && Phrases.Any(w[1..], ActionWords));
    }

    private static readonly char[] Breaks = [' ', '?', '؟', '!', '.', '،', ','];

    [System.Text.RegularExpressions.GeneratedRegex(@"^\s*(?:لمده\s+)?([0-9]{1,3})\s+(?:دقيقه|دقايق|دقائق)(?!\w)")]
    private static partial System.Text.RegularExpressions.Regex Minutes();

    private static readonly HashSet<string> ClockAsk = [.. Phrases.FoldAll(["قديش", "أديش", "أديه", "قديه", "شقد", "كم", "شو"])];
    private static readonly HashSet<string> WhenAsk = [.. Phrases.FoldAll(["إيمتى", "إيمتا", "إيمت", "امتى", "امتا", "متى"])];
    private static readonly HashSet<string> TimeNouns = [.. Phrases.FoldAll(["الساعة", "الوقت"])];
    private static readonly HashSet<string> PrayerNouns = [.. Phrases.FoldAll(["الصلاة", "للصلاة", "الأذان", "للأذان"])];
    private static readonly HashSet<string> ClockFill = [.. Phrases.FoldAll([
        "سحر", "سحورة", "يا", "هلق", "هلأ", "الآن", "صار", "صارت", "على", "لل", "قوليلي", "قليلي",
        "خبريني", "احكيلي", "بالله", "لو", "سمحتي",
    ])];

    private static readonly HashSet<string> LeftWords = [.. Phrases.FoldAll(["باقي", "بقي", "ضل"])];
    private static readonly HashSet<string> NextWords = [.. Phrases.FoldAll(["الجاية", "الجاي", "القادمة", "وقت"])];

    /// <summary>0.27 live bug 3: a line that asks only for the time and/or the next prayer (every word is one of these).</summary>
    public static (bool Time, bool Prayer) Clock(string? line)
    {
        bool ask = false, when = false, time = false, prayer = false, left = false, next = false;
        foreach (var w in Phrases.Fold(line).Split(Breaks, StringSplitOptions.RemoveEmptyEntries))
        {
            bool Is(HashSet<string> set) => set.Contains(w) || (w[0] == 'و' && set.Contains(w[1..]));
            if (Is(ClockAsk)) ask = true;
            else if (Is(WhenAsk)) when = true;
            else if (Is(TimeNouns)) time = true;
            else if (Is(PrayerNouns)) prayer = true;
            else if (Is(LeftWords)) left = true;
            else if (Is(NextWords)) next = true;
            else if (!Is(ClockFill)) return default;
        }
        if (left && !prayer) return default;   // «قديش ضل الوقت؟» is his timer, not the clock
        return (time && ask, prayer && (when || (ask && (left || next))));
    }

    /// <summary>What follows the start of his line (after her name); null when it starts with none of them.</summary>
    private static string? Rest(string? line, string[] starts)
    {
        var f = Phrases.Fold(line).TrimStart(' ', '،', ',', '!', '.');
        foreach (var n in HerNames.OrderByDescending(n => n.Length))
            if (f.StartsWith(n + " ", StringComparison.Ordinal) || f.StartsWith(n + "،", StringComparison.Ordinal) || f.StartsWith(n + ",", StringComparison.Ordinal))
            { f = f[n.Length..].TrimStart(' ', '،', ',', '!', '.'); break; }
        foreach (var p in starts.OrderByDescending(p => p.Length))
            if (f.StartsWith(p, StringComparison.Ordinal) && (f.Length == p.Length || !char.IsLetterOrDigit(f[p.Length]))) return f[p.Length..];
        return null;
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
