using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Mind.Hands;

/// <summary>What a hand touches (0.23, spec §10.5–6). The kinds that leave her own world or cannot be undone need
/// his own words for it or his yes (class B); <see cref="Delete"/> is listed only so a test can prove no tool has it.</summary>
public enum HandKind
{
    /// <summary>Reads a fact (no change).</summary>
    Read,
    /// <summary>Opens something for him (an app from the Start menu, a search, a link, a file she found).</summary>
    Open,
    /// <summary>Changes a setting of the PC that comes straight back (volume, brightness, a window's size or place).</summary>
    Adjust,
    /// <summary>Writes inside her own folder or his clipboard.</summary>
    WriteHers,
    /// <summary>Closes an app (WM_CLOSE: the app may ask him to save).</summary>
    CloseApp,
    /// <summary>Types text into another app's window.</summary>
    TypeInto,
    /// <summary>Moves his files.</summary>
    MoveFiles,
    /// <summary>Locks the PC or puts it to sleep.</summary>
    Power,
    /// <summary>Runs a program that is not from the Start menu (none in 0.23).</summary>
    RunProgram,
    /// <summary>Writes outside her folder (none in 0.23).</summary>
    WriteOutside,
    /// <summary>Sends a message in his name (none in 0.23).</summary>
    Send,
    /// <summary>Deletes anything. Forbidden forever (spec §10.6): no tool may have it.</summary>
    Delete,
}

/// <summary>
/// 0.23 Mark I-a «الإيدين»: every hand she has, with its autonomy level (spec §5 + §10.5–6): <b>Read</b> («قراية», she just
/// does it), <b>A</b> («بتعمل وبتخبّر»), <b>B</b> (his own words name it, or his explicit yes). The same <see cref="ArgSpec"/>s build the grammar and
/// re-validate every call (<see cref="ToolRegistry"/>); the rules the schema cannot say live in <see cref="HandsRules"/>.
/// There is no delete tool and there never will be: he deletes things himself (she says where they are).
/// </summary>
public static class HandsCatalog
{
    private static ArgSpec Int(string n, int min, int max, bool req = true) => new(n, ArgType.Int, req, min, max);
    private static ArgSpec Str(string n, int max, bool req = true) => new(n, ArgType.String, req, MaxLength: max);
    private static ArgSpec En(string n, bool req, params string[] values) => new(n, ArgType.Enum, req, Values: values);

    public const int NameMax = 60, QueryMax = 200, UrlMax = 500, ClipMax = 2000, NoteMax = 4000, TypeMax = 500;

    public static IReadOnlyList<ToolSpec> All { get; } =
    [
        // ---- Read ----
        new("app.list", "شو البرامج المفتوحة هلق (أسماء البرامج بس)", [], ActionClass.Read, ReadOnly: true, HisContent: true),   // 24/12: no name of a program of his goes online
        new("file.find", "دوري على ملف بالاسم بسطح المكتب والمستندات والتنزيلات والصور (أسماء ومجلدات بس، أول 10)",
            [Str("name", NameMax)], ActionClass.Read, ReadOnly: true, HisContent: true),
        new("clipboard.read", "شو منسوخ هلق عنده", [], ActionClass.Read, ReadOnly: true, HisContent: true),
        new("system.battery", "قديش البطارية وإذا عم تشحن", [], ActionClass.Read, ReadOnly: true),
        new("system.network", "إذا النت شغّال", [], ActionClass.Read, ReadOnly: true),
        // ---- A: she does it and tells him ----
        new("app.open", "افتحي برنامج بالاسم (من برامج قائمة ابدأ بس)", [Str("name", NameMax)], ActionClass.A),
        new("web.search", "ابحثي بالمتصفح عن شي (رابط بحث بس)", [Str("query", QueryMax)], ActionClass.A),
        new("web.open", "افتحي رابط https بالمتصفح", [Str("url", UrlMax)], ActionClass.A),
        new("file.open", "افتحي ملف لقيتيه بـ file.find (id = رقمه متل f1)", [Str("id", 3)], ActionClass.A, HisContent: true),
        new("system.volume", "الصوت: up=علّي، down=وطّي، mute=اكتمي، unmute=رجّعيه، set=حطّيه على level (0–100)",
            [En("op", true, "up", "down", "mute", "unmute", "set"), Int("level", 0, 100, false)], ActionClass.A),
        new("system.brightness", "السطوع: up=علّي، down=وطّي، set=حطّيه على level (0–100)",
            [En("op", true, "up", "down", "set"), Int("level", 0, 100, false)], ActionClass.A),
        new("window.switch", "جيبي شباك برنامج لقدّام (app = اسم البرنامج)", [Str("app", NameMax)], ActionClass.A),
        new("window.minimize", "صغّري شباك برنامج", [Str("app", NameMax)], ActionClass.A),
        new("window.maximize", "كبّري شباك برنامج", [Str("app", NameMax)], ActionClass.A),
        new("clipboard.write", "انسخيله نص عالحافظة", [Str("text", ClipMax)], ActionClass.A),
        new("note.file", "اكتبي ملف نص بمجلدك (name = اسم الملف، text = المحتوى)", [Str("name", NameMax, false), Str("text", NoteMax)], ActionClass.A),
        // ---- B: his own words for it, or his explicit yes ----
        new("app.close", "سكّري برنامج (بس إذا طلبها)", [Str("app", NameMax)], ActionClass.B),
        new("text.type", "اكتبي نص بشباك برنامج تاني (بس إذا طلبها)", [Str("app", NameMax), Str("text", TypeMax)], ActionClass.B),
        new("downloads.tidy", "رتّبي التنزيلات بمجلدات حسب النوع، نقل بس (بس إذا طلبها)", [], ActionClass.B),
        new("system.lock", "اقفلي الجهاز (بس إذا طلبها)", [], ActionClass.B),
        new("system.sleep", "حطّي الجهاز بوضع النوم (بس إذا طلبها)", [], ActionClass.B),
    ];

    /// <summary>Each hand's kind (a test keeps every hand listed and the asking kinds in class B).</summary>
    public static IReadOnlyDictionary<string, HandKind> Kinds { get; } = new Dictionary<string, HandKind>(StringComparer.Ordinal)
    {
        ["app.list"] = HandKind.Read, ["file.find"] = HandKind.Read, ["clipboard.read"] = HandKind.Read,
        ["system.battery"] = HandKind.Read, ["system.network"] = HandKind.Read,
        ["app.open"] = HandKind.Open, ["web.search"] = HandKind.Open, ["web.open"] = HandKind.Open, ["file.open"] = HandKind.Open,
        ["system.volume"] = HandKind.Adjust, ["system.brightness"] = HandKind.Adjust,
        ["window.switch"] = HandKind.Adjust, ["window.minimize"] = HandKind.Adjust, ["window.maximize"] = HandKind.Adjust,
        ["clipboard.write"] = HandKind.WriteHers, ["note.file"] = HandKind.WriteHers,
        ["app.close"] = HandKind.CloseApp, ["text.type"] = HandKind.TypeInto, ["downloads.tidy"] = HandKind.MoveFiles,
        ["system.lock"] = HandKind.Power, ["system.sleep"] = HandKind.Power,
    };

    /// <summary>Spec §10.6: these need his own words (<c>Asked</c>) or his explicit yes, every time.</summary>
    public static IReadOnlySet<HandKind> AlwaysAsk { get; } = new HashSet<HandKind>
    {
        HandKind.CloseApp, HandKind.TypeInto, HandKind.MoveFiles, HandKind.Power, HandKind.RunProgram, HandKind.WriteOutside, HandKind.Send,
    };

    private static readonly HashSet<string> Names = new(All.Select(t => t.Name), StringComparer.Ordinal);

    public static bool IsHand(string tool) => Names.Contains(tool);

    /// <summary>The hand that reads text someone else may have written (his clipboard): untrusted for what follows (a
    /// later call in the same turn asks). File names from file.find are shown, not obeyed, and only open through their ids.</summary>
    public static bool ReadsUntrusted(string tool) => tool is "clipboard.read" or "page.read" or "screen.look";   // 2ج: a web page, his screen

    /// <summary>The work face a hand shows while it runs (spec §7): searching for the web, reading for his files.</summary>
    public static Sahar.Core.Expressions.WorkState Face(string tool) => tool switch
    {
        "web.search" or "web.open" => Sahar.Core.Expressions.WorkState.Searching,
        "file.find" or "file.open" or "clipboard.read" => Sahar.Core.Expressions.WorkState.Reading,
        "note.file" or "text.type" or "clipboard.write" => Sahar.Core.Expressions.WorkState.Wrote,
        _ => Sahar.Core.Expressions.WorkState.Running,
    };
}
