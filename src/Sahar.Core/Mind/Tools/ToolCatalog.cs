namespace Sahar.Core.Mind.Tools;

/// <summary>
/// Every tool she may propose (spec §3.4), mapped to her real abilities in the engine. The engine announces the
/// subset it has now (<see cref="Core"/> always; <see cref="Activities"/> when the 0.13 sources are wired; 0.23
/// <see cref="Hands.HandsCatalog"/> «الإيدين», each with its level). There is deliberately NO tool that answers Claude
/// Code permission prompts, deletes anything, sends anything, installs or pays (owner: never answers Claude Code
/// permissions; 0.23 §10.6: never deletes, even when he asks).
/// </summary>
public static class ToolCatalog
{
    /// <summary><c>settings.set</c> keys of her own world (look, liveliness, card): class A.</summary>
    public static IReadOnlyList<string> SettingsA { get; } =
        ["activity", "size", "innerStars", "autoMood", "playsAlone", "appearance", "menuHeader", "menuPlace"];

    /// <summary><c>settings.set</c> keys about privacy, network or how she reaches him: class B (always asks).</summary>
    public static IReadOnlyList<string> SettingsB { get; } =
    [
        "awarenessEnabled", "weatherEnabled", "language", "menuShortcut", "menuOpen", "menuItems", "prayerMethod",
        "prayerHanafiAsr", "prayerReminderOn", "prayerReminderMinutes", "quranReciter", "userName", "userGender",
    ];

    /// <summary>The tools handled inside the Mind (proposals into its store); the engine never runs them.</summary>
    public static IReadOnlySet<string> MindLocal { get; } = new HashSet<string>(StringComparer.Ordinal) { "memory.remember", "goal.add", "memory.forget", "memory.about" };

    private static ArgSpec Int(string n, int min, int max, bool req = true) => new(n, ArgType.Int, req, min, max);
    private static ArgSpec Str(string n, int max, bool req = true) => new(n, ArgType.String, req, MaxLength: max);
    private static ArgSpec En(string n, bool req, params string[] values) => new(n, ArgType.Enum, req, Values: values);

    /// <summary>0.15.0: every life motion she already does alone is a move he can ask for (owner: «العبي مع الفراشة»
    /// started the Chase game because no move named the butterfly). The engine maps each value to its motion.</summary>
    public static IReadOnlyList<string> Moves { get; } =
    [
        "dance", "stretch", "hop", "butterfly", "moon", "moon-toss", "walk", "fly", "wave", "wander", "celebrate", "curious",
        "peek", "perch", "hop-icons", "hop-windows", "orbit", "follow", "hide-window", "breathe", "yawn", "scratch", "watch",
    ];

    private const string MoveDescription =
        "حركة إلك لحالك وهو بيتفرّج (مو لعبة معه): butterfly=تلحقي فراشة، moon=تلعبي بالقمر، moon-toss=ترمي القمر وتلقطيه، " +
        "walk=تتمشّي عشريط المهام، fly=تطيري حركة طيران، wave=تطيري متل الموجة، dance=ترقصي، stretch=تتمطّي، hop=تنطّي، " +
        "wander=تلفّي شوي، celebrate=تحتفلي، curious=تتفرّجي بفضول، peek=تطلّي من تحت الشريط، perch=تقعدي فوق نافذة، " +
        "hop-icons=تنطّي عالأيقونات، hop-windows=تنطّي عالنوافذ، orbit=تدوري حوالين الماوس، follow=تلحقي الماوس، " +
        "hide-window=تتخبّي ورا نافذة، breathe=تتنفّسي بهدوء، yawn=تتثاوبي، scratch=تحكّي راسك، watch=تطلّعي فيه";

    public static IReadOnlyList<ToolSpec> Core { get; } =
    [
        new("timer.start", "شغّلي مؤقت: بالدقايق (minutes) أو بالثواني (seconds) أو الاتنين؛ الساعة = 60 دقيقة",
            [Int("minutes", 0, 600, false), Int("seconds", 0, 3600, false), Str("label", 40, false)], ActionClass.A, Undoable: true),
        new("timer.cancel", "وقّفي المؤقت", [], ActionClass.A),
        new("reminder.set", "ذكّريه بشي: بعد كم دقيقة أو بساعة محددة", [Int("inMinutes", 1, 1440, false), new("at", ArgType.Time, false), Str("text", 80)],
            ActionClass.A, Undoable: true, Waits: true),
        new("note.save", "احفظي ملاحظة (كلامه هو، قصير)", [Str("text", 300)], ActionClass.A, Undoable: true, Waits: true),
        new("note.open", "افتحي الملاحظات", [], ActionClass.A),
        new("hush.on", "اسكتي (بلا تعليقات) لمدة أو لحد ما يقلّك", [Int("minutes", 1, 600, false)], ActionClass.A, Undoable: true),
        new("hush.off", "رجعي احكي", [], ActionClass.A),
        new("sleep.hide", "اختفي شوي (افتراضي 60 دقيقة)", [Int("minutes", 5, 240, false)], ActionClass.A, Undoable: true),
        new("game.start", "لعبة معه هو (هو بيلعب بالماوس): chase=الحقني (هو بيلحقك بالماوس)، hide=الغميضة، ball=الطابة، stars=لقط النجوم. مو للفراشة ولا للقمر: هدول move.play",
            [En("game", true, "chase", "hide", "ball", "stars")], ActionClass.A),
        new("games.open", "افتحي قائمة الألعاب", [], ActionClass.A),
        new("move.play", MoveDescription, [En("move", true, [.. Moves])], ActionClass.A),
        new("prayer.next", "شو الصلاة الجاية وبعد قديش", [], ActionClass.Read, ReadOnly: true),
        new("prayer.open", "افتحي أوقات الصلاة", [], ActionClass.A),
        new("security.week", "شو صار بالأمن هالأسبوع (أرقام بس)", [], ActionClass.Read, ReadOnly: true),
        new("music.now", "شو عم يشتغل هلق", [], ActionClass.Read, ReadOnly: true),
        new("music.control", "تحكّمي بالموسيقى", [En("op", true, "toggle", "next", "prev", "pause")], ActionClass.A, Undoable: true),
        new("quran.open", "افتحي القرآن", [], ActionClass.A),
        new("quran.stop", "وقّفي القرآن", [], ActionClass.A),
        new("settings.set", "غيّري إعداد من إعداداتي", [new("key", ArgType.Enum, Values: [.. SettingsA, .. SettingsB]), new("value", ArgType.String)],
            ActionClass.A, Undoable: true),
        new("memory.remember", "اقترحي شي تتذكّريه عنه (هو بيأكّده)", [Str("text", 200), En("kind", true, "fact", "preference", "goal", "event")], ActionClass.A),
        // 2هـ-2: his memory is struck by him, never deleted; and he can ask what she knows, since when, from where
        new("memory.forget", "انسي شغلة عنو (بتنشطب وبتروح عالأرشيف)", [Str("text", 200)], ActionClass.A),
        new("memory.about", "شو بتعرف عنو بموضوع، مع إيمت ومن وين", [Str("topic", 100)], ActionClass.Read, ReadOnly: true),
        // 0.30 a page he asks her to watch
        new("watch.add", "راقبي صفحة https وخبّريه إذا نزل عليها شي جديد (label = اسم قصير إلها)", [Str("url", 500), Str("label", 60)], ActionClass.A, Undoable: true, Waits: true),
        new("watch.list", "شو الصفحات يلي عم تراقبيها", [], ActionClass.Read, ReadOnly: true, HisContent: true),
        new("watch.stop", "وقّفي مراقبة صفحة (n = رقمها من watch.list)", [Int("n", 1, 10)], ActionClass.A, Undoable: true, Waits: true),
        new("goal.add", "اقترحي هدف (هو بيأكّده)", [Str("text", 120), En("checkEvery", false, "day", "week"), Str("until", 10, false)], ActionClass.A),
    ];

    /// <summary>0.13 activities: announced only when the engine has them (weather on, Claude Code's hooks, the shelf).</summary>
    public static IReadOnlyList<ToolSpec> Activities { get; } =
    [
        new("weather.now", "كيف الطقس هلق", [], ActionClass.Read, ReadOnly: true),
        new("claude.status", "Claude Code: كم جلسة شغّالة أو ناطرة (بلا محتوى)", [], ActionClass.Read, ReadOnly: true),
        // 2ج spec §6ب.2: his page, his screen, his day are his (HisContent: never to an online brain); the clock is not.
        new("page.read", "اقري الصفحة يلي فاتحها هلق بكروم", [], ActionClass.Read, ReadOnly: true, HisContent: true),
        new("screen.look", "شوفي الشباك يلي قدامه هلق", [], ActionClass.Read, ReadOnly: true, HisContent: true),
        new("day.summary", "شو عملتي اليوم (من سجلّك)", [], ActionClass.Read, ReadOnly: true, HisContent: true),
        new("clock.now", "قديش الساعة وشو اليوم", [], ActionClass.Read, ReadOnly: true),
        new("self.check", "افحصي حالك: شو شغّال فيكي وشو خربان (المايك، صوتك، عقلك، النت، ذاكرتك)", [], ActionClass.Read, ReadOnly: true),
        new("shelf.open", "افتحي رفّي", [], ActionClass.A),
        new("shelf.tidy", "رتّبي رفّي", [], ActionClass.A, Waits: true),
        new("shelf.clear", "فضّي رفّي", [], ActionClass.B, Waits: true),
    ];

    public static IReadOnlyList<ToolSpec> All { get; } = [.. Core, .. Activities, .. Hands.HandsCatalog.All];

    public static ToolSpec? Get(string name) => All.FirstOrDefault(t => t.Name == name);
}
