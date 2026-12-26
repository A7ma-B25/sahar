using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Sahar.Core.Mind.Protocol;

/// <summary>
/// One line on the private Mind pipe (spec 0.14 §3.2; SEAM shared by all three streams): JSON lines, <c>{"v":1,"t":…}</c>.
/// One flat envelope keeps the AOT JSON simple; each type uses the fields its table row names, the rest stay null.
/// Text fields (<see cref="Text"/>) carry his words or hers and are NEVER logged (spec §3.10.9): log <see cref="T"/>,
/// <see cref="Id"/> and sizes only.
/// </summary>
public sealed record MindMsg
{
    public int V { get; init; } = 1;
    public string T { get; init; } = "";
    /// <summary>The turn id: ties the messages of one turn together.</summary>
    public string? Id { get; init; }

    // ---- engine → mind ----
    /// <summary>hello: the protocol version the engine speaks and her language (ar|en).</summary>
    public string? Version { get; init; }
    public string? Lang { get; init; }
    public MindAddress? Address { get; init; }
    /// <summary>hello: only the tools this engine has now (0.13 activities appear when they exist).</summary>
    public IReadOnlyList<Tools.ToolSpec>? Tools { get; init; }
    /// <summary>0.41.4 hello: her local model only talks (the bench marked it chat-only): her local brain is offered no
    /// tool, while the online brain still gets <see cref="Tools"/>.</summary>
    public bool? LocalTalkOnly { get; init; }
    /// <summary>1ب: the same hello for the model that runs now: a new mark (the bench) or another model changes what she may use on
    /// the next line, not at the Mind's next start. <paramref name="script"/>: CI's scripted brain always has its tools.</summary>
    public MindMsg ForModel(Runtime.ModelAbility? ability, bool script) =>
        this with { LocalTalkOnly = !script && ability == Runtime.ModelAbility.ChatOnly ? true : null };
    public MindCaps? Caps { get; init; }
    /// <summary>turn: chat | voice | initiative | routine | reflect | draft.</summary>
    public string? Source { get; init; }
    /// <summary>turn: his line; say/partial: hers; draft: the drafted text. Never logged.</summary>
    public string? Text { get; init; }
    public Situation? Situation { get; init; }
    /// <summary>tool-result / answer / call: which call of the turn.</summary>
    public int? Call { get; init; }
    public bool? Ok { get; init; }
    /// <summary>tool-result data (JSON text, already free of anything private) or call args (JSON object text).</summary>
    public string? Data { get; init; }
    /// <summary>tool-result error: refused | asked-no | invalid | unavailable; error: model-missing | load-failed | oom | timeout | bad-output | busy | blocked; a find's last say: how it ended (FindCode, «ok» too).</summary>
    public string? Error { get; init; }
    public bool? Yes { get; init; }
    /// <summary>download: start | pause | resume | cancel | check (reachability); model: use | add | remove | list.</summary>
    public string? Op { get; init; }
    /// <summary>download / model / bench: the model id (<see cref="Runtime.ModelEntry.Id"/>), or an "add" query (HF link, repo name or local path).</summary>
    public string? Model { get; init; }
    /// <summary>team-op meet: the memory tidy is on (his consent to learn, and the local brain ready); meet-done: the tidy's findings as
    /// <c>[{k,a,b,s}]</c> — ids and kinds only, never text (<see cref="Teams.TidyWire"/>).</summary>
    public bool? MemoryOn { get; init; }
    public string? Tidy { get; init; }

    // ---- mind → engine ----
    public string? Tool { get; init; }
    /// <summary>call: the model's reason (≤ 80 chars). Shown in «شو عملت اليوم»; never logged.</summary>
    public string? Why { get; init; }
    /// <summary>state: loading | thinking | speaking | idle | unloaded.</summary>
    public string? Phase { get; init; }
    public string? Mood { get; init; }
    /// <summary>say: the model's risk tag from the decision JSON (field <c>risk</c>: none | high; spec §7.4.2). "high"
    /// always becomes the fixed, reviewed distress reply (<see cref="SayGuard"/>), whatever the say was.</summary>
    public string? Risk { get; init; }
    public bool? Final { get; init; }
    /// <summary>propose: profile | routine | goal | lesson | memory.</summary>
    public string? Kind { get; init; }
    public Memory.ProfileItem? Item { get; init; }
    public Runtime.RuntimeReady? Ready { get; init; }
    public Runtime.DownloadProgress? Progress { get; init; }
    public Runtime.BenchResult? Bench { get; init; }
    public IReadOnlyList<Runtime.ModelEntry>? Models { get; init; }

    // ---- 0.17: the online brain ----
    /// <summary>turn: the chat window's toggle (online | local); say/partial: which brain wrote it (local | online).</summary>
    public string? Brain { get; init; }
    /// <summary>turn: he typed it in the chat window (only those may go online).</summary>
    public bool? Window { get; init; }
    /// <summary>0.21 turn: a line of the «تجربة Claude 🔗» conversation — never learned from (no proposals, no history in
    /// or out, no personal block): Claude's words are not his.</summary>
    public bool? Link { get; init; }
    /// <summary>0.30 turn: his line came from outside (Telegram, through Hermes): almost no tools, nothing that asks, no files,
    /// library or skills, and nothing of it drawn on the laptop.</summary>
    public bool? Outside { get; init; }
    /// <summary>online-status: the providers, keys present, today's quota, the last key test and bench.</summary>
    public OnlineInfo? Online { get; init; }

    // ---- 0.24: her eyes ----
    /// <summary>eyes look: the front window to capture (a window handle; the engine checked the rules for it).</summary>
    public long? Hwnd { get; init; }
    /// <summary>seen: the glance saw an error or a failing build.</summary>
    public bool? Stuck { get; init; }

    // ---- 0.19: tools and MCP ----
    /// <summary>tools-status: her servers, their tools (full descriptions, states) and what is announced. Never a secret.</summary>
    public ToolsInfo? Toolbox { get; init; }

    // ---- 0.27: Jarvis jobs ----
    /// <summary>job / job-result: a research job's numbers, states and codes (no text: may be logged and shown anywhere).</summary>
    public Sahar.Core.Jobs.JobInfo? JobInfo { get; init; }
}

/// <summary>0.19 tools-status (mind → engine → page). <see cref="Result"/>: the last op's code for <see cref="ResultServer"/>.</summary>
public sealed record ToolsInfo(IReadOnlyList<ToolsServerInfo> Servers, IReadOnlyList<Tools.ToolSpec> Announced, ToolsMediaInfo Media,
    string? Result = null, string? ResultServer = null);

/// <summary>A server as the page shows it. <see cref="State"/>: ok | paused | exe-changed | oauth | error | unknown.</summary>
public sealed record ToolsServerInfo(string Id, string Name, string Slug, string Kind, string Target, IReadOnlyList<string> Args, string State,
    bool HasSecret, IReadOnlyList<ToolsToolInfo> Tools);

/// <summary>A tool as the page shows it (<see cref="State"/>: ok | new | changed | unfit).</summary>
public sealed record ToolsToolInfo(string Name, string Qualified, string Description, IReadOnlyList<Tools.ArgSpec>? Args, bool Enabled,
    Tools.ToolGrant Grant, bool Sensitive, bool AutoSensitive, string State);

/// <summary>The media tools on the page: checked once, a Groq key, his grants, the last «جرّب» codes.</summary>
public sealed record ToolsMediaInfo(bool ImageChecked, bool VoiceChecked, bool GroqKey, Tools.ToolGrant ImageGrant, Tools.ToolGrant VoiceGrant,
    string? ImageTest, string? VoiceTest, string? TermsUrl = null);   // 0.20: Groq's terms page while its 400 says so

/// <summary>One provider as the page and the engine see it: never its key, only whether one is sealed.</summary>
public sealed record OnlineProvider(string Id, string Model, bool Key, int Used, int? Limit, bool Exhausted);

/// <summary>0.17 online-status (mind → engine). <see cref="Test"/>: the last «جرّب المفتاح» code for
/// <see cref="TestProvider"/>; <see cref="Bench"/>: «جرّب عقلي» (first word ms per request, a sample line).</summary>
public sealed record OnlineInfo(IReadOnlyList<OnlineProvider> Providers, string? Test = null, string? TestProvider = null, OnlineBench? Bench = null, bool LocalOnly = false);

public sealed record OnlineBench(string Provider, IReadOnlyList<int> FirstMs, int Ok, int Total, string? Sample, string? Error = null);

/// <summary>How she addresses him (from settings; the Mind never stores it).</summary>
public sealed record MindAddress(Settings.Gender Gender, string? Name);

/// <summary>What the Mind may do this session (settings, read by the engine).</summary>
public sealed record MindCaps(bool Initiative, bool Learn, Memory.MindVoice Voice);

/// <summary>The type names (spec §3.2 tables, plus 0.14's model and draft rows).</summary>
public static class MindTypes
{
    public static readonly IReadOnlySet<string> ToMind = new HashSet<string>
    {
        "hello", "turn", "tool-result", "answer", "cancel", "warm", "unload", "quit", "store-changed", "download", "bench", "model", "online", "tools",
        // 0.23 voice: the ear (on/off/wake/stop/clear/status/feed in test mode), a sentence to say, stop talking.
        "ear", "speak", "speak-end", "speak-stop",
        // 0.24 eyes: on/off/status/look (a window handle; the picture is taken and kept in the Mind, never on this pipe).
        "eyes",
        // 0.26 «دفتري»: a life job on her local brain — Op journal | note; Data {day, catchUp, heart:[{at,f,v,ev}], note:{f,ev}}.
        "life",
        // 0.27 Jarvis: a research job op — Op start (Text = his question, Data = minutes) | stop | finish | decide (Data = the
        // option id) | deeper (Data = the option id: «ابحثي أعمق بهاد», a new job in that job's Hermes session; acked with a "job"
        // Op deeper) | shown (its result card is in his chat: never re-sent) | list (every job
        // comes back as a "job") | resume (the network or Hermes is back); Id = the job id.
        // Task 19 (the «هيرمز» page): key (Id = online | local, Text = the key: sealed by the Mind, never logged) | status (answered by
        // "hermes-status") | refresh (the switch or budget changed: tools-status and hermes-status again).
        "job-op",
        // 0.28 learning: Op poke (his page changed her library or her skills).
        "learn",
        // 0.30 outside: her answer to his line from outside (Id, Text); reach: a line of hers to him out there (Text), or Op test.
        "outside-said", "reach",
        // 0.30 a page he watches: Id, Text = its link (never logged); the reply «watch»: Ok, Data = its lines' fingerprints.
        "watch",
        // 0.32.1 «دوّري»: a find is a "turn" with Op find, Kind hers | chrome | page | deeper, Text = his question.
        // 2د a department run — Op wrong (Id = the run, Text = his why or none: a correction) | exam (the ten questions; answered by
        // a "team" Op exam, Error = the code) | meet (the leaders' meeting).
        "team-op",
        // 26/12 «القلب»: his answer to the plan — Op go (Data = the print he saw) | no; Id = the run (Nucleus.CoreWire).
        "core-op",
    };
    public static readonly IReadOnlySet<string> ToEngine = new HashSet<string>
    {
        "ready", "state", "partial", "call", "say", "propose", "progress", "bench-result", "error", "models", "draft", "online-status", "tools-status", "tool-out",
        // 0.32.1 «دوّري»: a step of the find in her window or his Chrome — Op search | render | chrome-search | chrome-read | stop,
        // Id = the find's turn, Call, Text = the query or the link (never logged); answered by a "tool-result" (Data = the hits).
        // The answer card — Id, Data = FindCardView.Card (shown under her final say; a Chrome card is not learned from).
        "browse", "find-card",
        // 0.23 voice: where her ear is (phase), what he said after «سحر» (text only, never audio), her talking (phase), the page's facts.
        // 26/12 «القلب»: the seven — ask | now | ready | failed | stopped (Nucleus.CoreWire; the plan and the words never logged).
        "core",
        "ear-state", "heard", "speaking", "voice-status",
        // 26/12: once a minute while she waits for «سحر» and Windows has his microphone muted (Ok = true), and once when it is open again.
        "ear-mute",
        // 0.24 eyes: what a look understood (kind, stuck, the private note or the deep words), and the page's facts.
        "seen", "eyes-status",
        // 0.26: a life job's end — Ok; Error budget | busy | bad-output | model | cancelled; Text = the ideas (JSON array of
        // strings, journal only; shown only as her own lines later, never logged); Data = {"usedSeconds":n,"limit":m}.
        "life-done",
        // 0.26 (spec §4.7): a probe reached a provider after an outage — «رجع النت ✨», once per outage.
        "online-back",
        // 0.27 Jarvis (Task 19): a "job" with Op list is a reply to «list» — for the «شغلي» board only, never a live change.
        // 0.27 Jarvis: a job changed — JobInfo, Text = his question (for «شغلي»; never logged); a job ended — JobInfo, and
        // Data = the verified report (JobWire.Result, for the card) and Text = her one line above it (spec §11) when ready, or
        // Text = Hermes' raw text when the report was unreadable (shown marked «ما قدرت اتأكد»); Op resend = a Ready result never
        // shown, sent again at the Mind's start or «list» (Text = his question; shown quietly).
        "job", "job-result",
        // 0.27 Task 19: Data = {check, used, keys:{online, local}} (HermesStatus.Json: a code, a number, yes/no — never a key or Hermes' text).
        "hermes-status",
        // 0.28 learning: this turn read her library (a page or a file): whatever she does in it, he is asked first.
        "tainted",
        // 0.28 learning: Op say (Kind announce | started | done | failed; Text = her line, never logged) | progress (Phase, Data
        // {done, total}) | read (a source is read or added: ask for a study now).
        "learn",
        // 0.30 outside: his line from outside (Id; Text, never logged); Op gone = nobody waits for its answer any more.
        // reach-status: the last line sent to him out there (Data = a code: ok | no-hermes | not-set | failed | timeout).
        "outside", "reach-status",
        "watch",
        // 2د a department run — Id = the run; Op ready (Text = the summary lines, never logged; Data = the report's file name) |
        // failed (Error = the code) | stopped | exam (Error = the code: ok | running | local-only | hermes-off | not-set-up) |
        // exam-done (Data = the score, Text = the failed questions' codes). Exam runs send no ready.
        "team",
        // «المقر», the live island: what the department does now — Data = HqNews.Json (his question is in it: never logged), sent when it changed.
        "hq",
    };
}

/// <summary>Encodes and decodes pipe lines. Unknown <c>t</c>, a wrong <c>v</c>, bad JSON or a line over
/// <see cref="MaxLine"/> bytes decode to null (the reader drops it and logs the kind only).</summary>
public static class MindWire
{
    public const int MaxLine = 256 * 1024;

    /// <summary>0.19 review: Arabic and the other non-ASCII text stay as they are (escaped, a status line grew 3–6×); the
    /// line is only ever parsed as JSON, never put into HTML.</summary>
    private static readonly MindJson Relaxed = new(new JsonSerializerOptions(MindJson.Default.Options) { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping });

    public static string Encode(MindMsg m) => JsonSerializer.Serialize(m, Relaxed.MindMsg);

    public static MindMsg? Decode(string? line)
    {
        if (string.IsNullOrWhiteSpace(line) || Encoding.UTF8.GetByteCount(line) > MaxLine) return null;
        MindMsg? m;
        try { m = JsonSerializer.Deserialize(line, MindJson.Default.MindMsg); }
        catch (JsonException) { return null; }
        if (m is null || m.V != 1) return null;
        return MindTypes.ToMind.Contains(m.T) || MindTypes.ToEngine.Contains(m.T) ? m : null;
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(MindMsg))]
[JsonSerializable(typeof(Runtime.ModelManifest))]
[JsonSerializable(typeof(Runtime.DownloadState))]
[JsonSerializable(typeof(Memory.ProfileItem))]
[JsonSerializable(typeof(OnlineInfo))]
[JsonSerializable(typeof(ToolsInfo))]
public sealed partial class MindJson : JsonSerializerContext;
