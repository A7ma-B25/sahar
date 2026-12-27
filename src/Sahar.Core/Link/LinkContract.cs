using System.Globalization;
using System.Text.Json;
using Sahar.Core.Settings;

namespace Sahar.Core.Link;

/// <summary>0.21 «باب Claude» (spec §3): off = no pipe; see = the read tools; try = read + try tools.</summary>
public enum LinkLevel { Off, See, Try }

public enum LinkKind { Read, Try }

/// <summary>One link tool: its MCP name (English), whether it needs «يشوف ويجرّب», its words for Claude and its input
/// JSON schema.</summary>
public sealed record LinkTool(string Name, LinkKind Kind, string Description, string Schema);

/// <summary>
/// The closed allow-list (spec §4). The link pipe dispatches only these names; anything else — and everything on the
/// «never» list (keys, servers, grants, «محلي فقط», update, the door's own level, deleting, her memory and «عنك», other
/// conversations, files, a shell or a process) — has no command at all.
/// </summary>
public static class LinkCatalog
{
    public const int ChatMax = 500, WaitMax = 120, LinesMax = 300, NameMax = 40;

    private const string NoArgs = """{"type":"object","properties":{},"additionalProperties":false}""";

    public static IReadOnlyList<LinkTool> Tools { get; } =
    [
        new("sahar_status", LinkKind.Read,
            "Sahar's state: version, her brain (active model, local/online, today's online quota), the picture/voice tools' last check codes, MCP servers by index and state, the door level, uptime.",
            NoArgs),
        new("sahar_perf", LinkKind.Read, "Her performance numbers (the same as perf.txt).", NoArgs),
        new("sahar_logs", LinkKind.Read,
            "The last lines of one of her own logs (engine, mind or settings). Logs never hold typed text, titles, file names or the user's name.",
            """{"type":"object","properties":{"source":{"type":"string","enum":["engine","mind","settings"]},"lines":{"type":"integer","minimum":1,"maximum":300}},"required":["source"],"additionalProperties":false}"""),
        new("sahar_screenshot", LinkKind.Read,
            "A PNG of one of her own windows only (body, menu, chat, settings) — never the desktop or other apps. Her private settings pages are never captured; chat only while the «تجربة Claude 🔗» conversation is open.",
            """{"type":"object","properties":{"surface":{"type":"string","enum":["body","menu","chat","settings"]}},"required":["surface"],"additionalProperties":false}"""),
        new("sahar_windows", LinkKind.Read,
            "Her own top-level windows only (overlay, input windows, menu, chat field, surfaces, settings, and their WebView2 host): role, screen rect, visible, layered alpha, the TRANSPARENT/LAYERED/TOPMOST/NOACTIVATE flags, and whether each takes the mouse now. Never another app's windows. For finding which of hers blocks clicks on other apps.",
            NoArgs),
        new("sahar_heart", LinkKind.Read,
            "Her heart (0.22): the dominant feeling and the face it suggests, mood (valence/energy), bond, the body tint and motion tempo, all 21 feelings, the four needs, the initiative topic, the sensitivities, and «why» — the last 20 events by name only (never titles, texts, file names or paths).",
            NoArgs),
        // 0.27 Jarvis (spec §15 «الباب»): the research jobs for the laptop trial — JobInfo only (LinkJobs), never his question.
        new("sahar_jobs", LinkKind.Read,
            "Her research jobs (0.27 Jarvis), newest first, as she last heard them from her mind: each job's id, state, brain, tool steps, requests used and reserved, minutes, confirmed/total options and an error code. Numbers and codes only — never the question, a URL, a title or a quote.",
            NoArgs),
        new("sahar_chat", LinkKind.Try,
            "Say something to her in the «تجربة Claude 🔗» conversation (he sees it). Returns her reply, its route (local/online/tool) and timing. A tool ask is answered by him on screen: then use sahar_chat_wait.",
            """{"type":"object","properties":{"text":{"type":"string","minLength":1,"maxLength":500}},"required":["text"],"additionalProperties":false}"""),
        new("sahar_chat_wait", LinkKind.Try, "Waits for her reply to the last sahar_chat (at most 25 s per call; call it again).",
            """{"type":"object","properties":{"seconds":{"type":"integer","minimum":1,"maximum":120}},"additionalProperties":false}"""),
        new("sahar_open", LinkKind.Try, "Opens one of her settings pages (not «عنك» or «شو عملت اليوم»).",
            """{"type":"object","properties":{"page":{"type":"string","enum":[""" + string.Join(",", LinkPages.Allowed.Select(p => "\"" + p + "\"")) + """]}},"required":["page"],"additionalProperties":false}"""),
        new("sahar_menu", LinkKind.Try, "Clicks one of her menu's current working items (opens the menu first).",
            """{"type":"object","properties":{"item":{"type":"string","minLength":1,"maxLength":40}},"required":["item"],"additionalProperties":false}"""),
        new("sahar_motion", LinkKind.Try, "Plays one of her motions (the «فرجيني حركاتك» list).",
            """{"type":"object","properties":{"name":{"type":"string","minLength":1,"maxLength":40}},"required":["name"],"additionalProperties":false}"""),
        new("sahar_expression", LinkKind.Try, "Shows one of her expressions.",
            """{"type":"object","properties":{"name":{"type":"string","minLength":1,"maxLength":40}},"required":["name"],"additionalProperties":false}"""),
        new("sahar_tool_check", LinkKind.Try, "The «الأدوات» page's «جرّب» for the picture or voice tool (a check draws no picture).",
            """{"type":"object","properties":{"kind":{"type":"string","enum":["image","voice"]}},"required":["kind"],"additionalProperties":false}"""),
        new("sahar_show", LinkKind.Try, "Shows her (her normal show).", NoArgs),
        new("sahar_hide", LinkKind.Try, "Hides her for an hour (her normal hide).", NoArgs),
    ];

    private static readonly Dictionary<string, LinkTool> ByName = Tools.ToDictionary(t => t.Name, StringComparer.Ordinal);

    /// <summary>Only exact names of the list (ordinal; no case folding, no prefixes).</summary>
    public static LinkTool? Find(string? name) => name is not null && ByName.TryGetValue(name, out var t) ? t : null;
}

public enum LinkVerdict { Ok, Unknown, Closed, NeedsTry }

/// <summary>Every link request passes here before any handler (spec §2, §3).</summary>
public static class LinkGate
{
    public static LinkVerdict Check(string? tool, LinkLevel level)
    {
        if (LinkCatalog.Find(tool) is not { } t) return LinkVerdict.Unknown;
        if (level == LinkLevel.Off) return LinkVerdict.Closed;
        if (t.Kind == LinkKind.Try && level != LinkLevel.Try) return LinkVerdict.NeedsTry;
        return LinkVerdict.Ok;
    }
}

/// <summary>«يشوف ويجرّب» lasts 2 hours, then she falls back to «بس يشوف» by herself (spec §3).</summary>
public static class LinkLevels
{
    public static readonly TimeSpan TryFor = TimeSpan.FromHours(2);

    /// <summary>Review M11: a deadline further than 2 hours away is not believed (it fails closed to «بس يشوف»).</summary>
    public static LinkLevel Effective(SaharSettings s, DateTimeOffset now) =>
        s.LinkLevel == LinkLevel.Try && !(s.LinkTryUntil is { } until && now < until && until <= now + TryFor + Slack) ? LinkLevel.See : s.LinkLevel;

    private static readonly TimeSpan Slack = TimeSpan.FromMinutes(1);

    /// <summary>Review I8: the stricter of two levels (her memory and the file on disk): closing always closes.</summary>
    public static LinkLevel Strictest(LinkLevel a, LinkLevel b) => (LinkLevel)Math.Min((int)a, (int)b);

    /// <summary>The settings as he chose: try gets its deadline now; see/off carry none.</summary>
    public static SaharSettings Choose(SaharSettings s, LinkLevel level, DateTimeOffset now) =>
        s with { LinkLevel = level, LinkTryUntil = level == LinkLevel.Try ? now + TryFor : null };

    /// <summary>The try deadline passed: the settings to save (see, no deadline), or null when nothing changes.</summary>
    public static SaharSettings? FallBack(SaharSettings s, DateTimeOffset now) =>
        s.LinkLevel == LinkLevel.Try && Effective(s, now) == LinkLevel.See ? s with { LinkLevel = LinkLevel.See, LinkTryUntil = null } : null;

    public static LinkLevel? Parse(string? v) => v switch { "off" => LinkLevel.Off, "see" => LinkLevel.See, "try" => LinkLevel.Try, _ => null };
}

/// <summary>Settings pages Claude may open or photograph: all shown pages except «عنك» and «شو عملت اليوم» (personal).</summary>
public static class LinkPages
{
    /// <summary>Review I6: «سحورة» (his name), «الأدوات» (his servers' links and programs, which may hold tokens or his
    /// user name) and «الصلاة» (his city) too.</summary>
    /// <summary>0.26: «دفتري» too — her diary is hers (owner 30/11); Claude neither opens nor photographs it.</summary>
    /// <summary>0.27: «شغلي» too — it lists his research questions. 0.31: «استقلاليتي» — her words to him.</summary>
    /// <summary>2ب: «الصندوق» too — her questions to him, and the answers only his click gives. «المقر» too: it shows his question.</summary>
    public static IReadOnlyList<string> Private { get; } = ["you", "today", "sahar", "tools", "prayer", "journal", "jobs", "skills", "freedom", "approvals", "hq"];
    public static IReadOnlyList<string> Allowed { get; } = SettingsBridge.Pages.Where(p => !Private.Contains(p)).ToList();
    public static bool IsAllowed(string? page) => page is not null && Allowed.Contains(page, StringComparer.Ordinal);
}

/// <summary>Arguments checked in Core before a handler sees them (sizes and enums of the schemas).</summary>
public static class LinkArgs
{
    public static readonly string[] Sources = ["engine", "mind", "settings"];
    public static readonly string[] Surfaces = ["body", "menu", "chat", "settings"];
    public static readonly string[] Kinds = ["image", "voice"];

    /// <summary>Null when the arguments fit the tool; else a short reason (English, for Claude).</summary>
    public static string? Check(string tool, JsonElement args)
    {
        if (args.ValueKind is not (JsonValueKind.Object or JsonValueKind.Undefined or JsonValueKind.Null)) return "arguments must be an object";
        string? S(string k) => args.ValueKind == JsonValueKind.Object && args.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
        int? I(string k) => args.ValueKind == JsonValueKind.Object && args.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number && v.TryGetInt32(out int n) ? n : null;
        bool Has(string k) => args.ValueKind == JsonValueKind.Object && args.TryGetProperty(k, out _);
        return tool switch
        {
            "sahar_logs" => !Sources.Contains(S("source")) ? "source: engine | mind | settings"
                : Has("lines") && I("lines") is not (>= 1 and <= LinkCatalog.LinesMax) ? "lines: 1..300" : null,
            "sahar_screenshot" => !Surfaces.Contains(S("surface")) ? "surface: body | menu | chat | settings" : null,
            "sahar_chat" => S("text") is not { } t || t.Trim().Length == 0 || t.Length > LinkCatalog.ChatMax ? "text: 1..500 characters" : null,
            "sahar_chat_wait" => Has("seconds") && I("seconds") is not (>= 1 and <= LinkCatalog.WaitMax) ? "seconds: 1..120" : null,
            "sahar_open" => !LinkPages.IsAllowed(S("page")) ? "page: one of " + string.Join(", ", LinkPages.Allowed) : null,
            "sahar_menu" => LinkMenu.IsAllowed(S("item")) ? null : "item: one of " + string.Join(", ", LinkMenu.Allowed),
            "sahar_motion" => LinkNames.Motion(S("name")) is not null ? null : "name: one of " + string.Join(", ", LinkNames.Motions),
            "sahar_expression" => LinkNames.IsExpression(S("name")) ? null : "name: one of " + string.Join(", ", LinkNames.Expressions),
            "sahar_tool_check" => !Kinds.Contains(S("kind")) ? "kind: image | voice" : null,
            _ => null,
        };
    }

}

/// <summary>The block he pastes into Claude's settings (spec §6; Sahar never edits Claude's config).</summary>
public static class LinkConfig
{
    public const string ExeName = "Sahar.Link.exe";
    /// <summary>0.21.1: the MCP Bundle (Claude extension) the setup and the zip put beside her.</summary>
    public const string McpbName = "Sahar.mcpb";

    public static string Json(string exePath)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();
            w.WriteStartObject("mcpServers");
            w.WriteStartObject("sahar");
            w.WriteString("command", exePath);
            w.WriteEndObject();
            w.WriteEndObject();
            w.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(ms.ToArray());
    }
}

/// <summary>Spec §7: <c>link: &lt;tool&gt; &lt;ok|refused|error&gt; &lt;ms&gt;</c> — never an argument, a text or a picture.</summary>
public static class LinkLog
{
    public static string Line(string? tool, string code, long ms) =>
        "link: " + (LinkCatalog.Find(tool)?.Name ?? "unknown") + " " + (code is "ok" or "refused" ? code : "error") + " "
        + Math.Max(0, ms).ToString(CultureInfo.InvariantCulture) + "ms";
}

/// <summary>The engine's link pipe: one per Windows user, only while the door is open.</summary>
public static class LinkPipe
{
    public const string Prefix = "sahar-link-";
    public static string Name(string sid) => Prefix + sid;
    /// <summary>A request line is small; a reply may carry a PNG.</summary>
    public const int RequestMax = 8 * 1024, ReplyMax = 24 * 1024 * 1024;
}

/// <summary>Her words on the link (Arabic; Claude reads them as they are).</summary>
public static class LinkWords
{
    public const string Closed = $"الباب مسكّر — افتحو من إعدادات {HerName.Plain} ← باب Claude";
    public const string NeedsTry = "هالشي بدو «يشوف ويجرّب» من باب Claude";
    public const string Unknown = "ما في هيك أداة";
    public const string Waiting = "عم تستنى موافقتو عالشاشة";
    public const string NoReplyYet = "لسا ما ردّت";
    public const string NoChat = "ما في حكي من Claude لسا";
    public const string NotLinkChat = "المحادثة المفتوحة مو تبع التجربة";
    public const string Private = "هالصفحة خاصة، ما بصوّرها";
    public const string NotOpen = "هالشبّاك مو مفتوح هلق";
    public const string Busy = "عم ينحكى معي هلق، جرّب بعد شوي";
    public const string Asking = "في سؤال عم يستنى جوابو منو، ما بكبس شي هلق";
    public const string NoCapture = "التصوير مسكّر من الخصوصية";
    public const string TooSoon = "شوي شوي، جرّب كمان 3 ثواني";
    public const string HisOnly = "هالشي إلو هو، مو للتجربة";
    public const string Done = "تمام";
    public const string Tooltip = $"Claude متصل ب{HerName.Plain}";
    public const string Connected = "Claude فات من الباب، عم يجرّبني 🔗";
    public const string Disconnected = "Claude طلع.";
    public const string TryEnded = "خلصت الساعتين: Claude صار بس يشوف.";
    public const string ConversationTitle = "تجربة Claude 🔗";
    /// <summary>0.21.1: another connection holds the pipe (the engine gives it to the newest one: the next call gets it).</summary>
    public const string DoorBusy = "في اتصال تاني ماسك الباب، عم جرّب…";
    public const string Untrusted = $"اللي فاتح الباب مو {HerName.Plain}: البرنامج ورا الباب مو Sahar.Engine.exe من مجلّد تثبيتها، فما حكيت معو.";

    /// <summary>0.21.1: truthful words for a pipe that did not answer: «مسكّر» only when there is no pipe.</summary>
    public static string For(LinkDial d) => d switch { LinkDial.Busy => DoorBusy, LinkDial.Untrusted => Untrusted, _ => Closed };
    public static string Code(LinkDial d) => d switch { LinkDial.Busy => "busy", LinkDial.Untrusted => "untrusted", LinkDial.Ok => "ok", _ => "closed" };
}
