using Sahar.Core.Chat;
using Sahar.Core.Jobs;
using Sahar.Core.Open;
using Sahar.Core.Settings;

namespace Sahar.Core.Find;

/// <summary>0.32.1 E2: one find of his and what its window was asked for so far.</summary>
public sealed record FindUse(FindRequest R, int Searches = 0, int Renders = 0, int Reads = 0);

/// <summary>0.32.1 E1, E2: where his line goes, who may start a find, and what the Mind may ask the window for. Pure.</summary>
public static class FindGateRules
{
    /// <summary>ok, or why not. Order: Claude's door → «محلي فقط» (not for the page in front of him: nothing is opened or
    /// sent) → the window → her brain → the 2 s gap, taken last so a refused start never uses it.</summary>
    public static string Start(SaharSettings s, FindKind kind, bool link, bool mindReady, bool windowReady, Func<string> take)
    {
        if (link) return FindCode.Refused;
        if (kind != FindKind.ThisPage && !WebRule.Ok(s)) return FindCode.LocalOnly;
        if (!windowReady) return FindCode.NoWindow;
        if (!mindReady) return FindCode.NoBrain;
        return kind == FindKind.ThisPage ? FindCode.Ok : take();
    }

    /// <summary>Review I6: «ادخلي أعمق» digs beside his chat (spec: «بتكمّل بالخلفية»): it is not his chat turn in the
    /// engine and has its own slot in the Mind, so his next line neither ends it nor waits for it.</summary>
    public static bool Beside(FindKind kind) => kind == FindKind.Deeper;

    /// <summary>The engine log at a find's start. A refused start is also its end, so it reads as one («find: &lt;code&gt;
    /// kind=&lt;kind&gt;»); an ok start never does: only <see cref="EndLine"/> says how a find ended.</summary>
    public static string StartLine(string code, string kind) => code == FindCode.Ok ? $"find: start ({kind})" : $"find: {code} kind={kind}";

    /// <summary>Plan E2: the engine log when a find ends: its code (the Mind's cancel, or none, is «stopped»), what its
    /// window was asked for and how long it took. Codes and counts only.</summary>
    public static string EndLine(string? code, string kind, FindUse u, long ms) => FormattableString.Invariant(
        $"find: {(code is null or "cancelled" ? FindCode.Stopped : code)} kind={kind} q={u.Searches} read={u.Renders + u.Reads} total={ms}");

    /// <summary>Review I6: the error for a Mind turn cut short. A find has its own time caps, so its cut is always a stop
    /// («cancelled»); only a plain turn past its 3 min net is a «timeout» (whose line follows).</summary>
    public static string CancelCode(bool find, bool quitting, TimeSpan took, TimeSpan? net = null) =>
        find || quitting || took < (net ?? TimeSpan.FromMinutes(3)) ? "cancelled" : "timeout";

    /// <summary>Review I4a: after «بدك ابحث بكرومك؟» (a blocked search), his next line within 2 minutes. A plain yes (every
    /// word one of Teach's yes words, or «ماشي») searches his Chrome with the same question; null for anything else.</summary>
    public static FindRequest? ChromeYes(string line, (string Question, DateTimeOffset At)? offer, DateTimeOffset now) =>
        offer is { } o && now - o.At <= TimeSpan.FromMinutes(2)
        && Mind.Safety.Phrases.Fold(line).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries) is { Length: > 0 and <= 3 } words
        && words.All(w => YesWords.Contains(w.Trim('،', ',', '.', '!', '؟', '?')))
            ? new FindRequest(FindKind.Chrome, o.Question) : null;

    private static readonly HashSet<string> YesWords =
        [.. Mind.Safety.Phrases.FoldAll(["إي", "ايوه", "ايه", "اي", "صح", "تمام", "مزبوط", "مظبوط", "هيك", "نعم", "yes", "right", "ماشي"])];

    /// <summary>A <c>browse</c> op of the Mind for this find, counted; null = over its caps or not its kind (refused).</summary>
    public static FindUse? Serve(FindUse u, string op)
    {
        int searches = u.R.Kind == FindKind.Deeper ? 4 : u.R.Kind == FindKind.Hers ? FindLimits.Queries : 0;
        return (op, u.R.Kind) switch
        {
            ("stop", _) => u,
            ("search", _) when u.Searches < searches => u with { Searches = u.Searches + 1 },
            ("render", _) when u.Renders < searches => u with { Renders = u.Renders + 1 },
            ("chrome-search", FindKind.Chrome) when u.Searches < 1 => u with { Searches = 1 },
            ("chrome-read", FindKind.Chrome) when u.Reads < 1 + FindLimits.ChromePages => u with { Reads = u.Reads + 1 },
            ("chrome-read", FindKind.ThisPage) when u.Reads < 1 => u with { Reads = 1 },
            _ => null,
        };
    }

    /// <summary>A search's answer on the Mind pipe (the <c>browse</c> reply's Data): {"code":…,"hits":[{"u","t","e"}]}.</summary>
    public static string HitsJson(SearchReply r)
    {
        var buffer = new System.Buffers.ArrayBufferWriter<byte>();
        using (var w = new System.Text.Json.Utf8JsonWriter(buffer))
        {
            w.WriteStartObject();
            w.WriteString("code", r.Code);
            w.WriteStartArray("hits");
            foreach (var h in r.Hits)
            {
                w.WriteStartObject();
                w.WriteString("u", h.Url);
                w.WriteString("t", h.Title);
                w.WriteString("e", h.Excerpt);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return System.Text.Encoding.UTF8.GetString(buffer.WrittenSpan);
    }

    /// <summary><see cref="HitsJson"/> read back; anything unreadable is «none».</summary>
    public static SearchReply ReadHits(string json)
    {
        try
        {
            using var doc = System.Text.Json.JsonDocument.Parse(json);
            var root = doc.RootElement;
            var hits = root.GetProperty("hits").EnumerateArray()
                .Select(h => new SearchHit(h.GetProperty("u").GetString() ?? "", h.GetProperty("t").GetString() ?? "", h.GetProperty("e").GetString() ?? ""))
                .ToList();
            return new(root.GetProperty("code").GetString() ?? FindCode.None, hits);
        }
        catch (Exception e) when (e is System.Text.Json.JsonException or KeyNotFoundException or InvalidOperationException) { return new(FindCode.None, []); }
    }

    /// <summary>His whole line, after <see cref="ChatCommands.Parse"/>: «افتحي …», a find, or «وقّفي» while a find runs.
    /// Only a line the parser left free (or a greeting with more in it) changes; an old command keeps its kind.
    /// <paramref name="find"/> and <paramref name="stop"/> are FindAsk's answers (lane B3).</summary>
    public static ChatCommand Route(ChatCommand c, string line, FindRequest? find, bool stop)
    {
        if (c.Kind is not (ChatKind.Unknown or ChatKind.Greeting)) return c;
        if (stop) return c with { Kind = ChatKind.FindStop };
        if (OpenAsk.Parse(line) is { } open) return c with { Kind = ChatKind.Open, Open = open };
        return find is null ? c : c with { Kind = ChatKind.Find, Find = find };
    }
}
