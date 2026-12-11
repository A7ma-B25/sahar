using System.Globalization;
using System.Text.Json;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Mind.Approvals;

/// <summary>2ب: which requests wait, what is pinned at ask time, and the re-check when his yes comes late. Pure.</summary>
public static class ApprovalRules
{
    /// <summary>A wait only for a waiting tool, asked by him, outside a link/Claude-door turn; everything else is a moment.</summary>
    public static ApprovalKind KindFor(ToolSpec spec, ActSource source, bool linkTurn) =>
        spec.Waits && source == ActSource.User && !linkTurn ? ApprovalKind.Wait : ApprovalKind.Moment;

    /// <summary>Fixes what "later" means at ask time: a reminder's clock time, the page a watch number points at.</summary>
    public static (ToolCall Call, DateTimeOffset? NotAfter, string? Target) Pin(ToolCall call, DateTimeOffset now, Func<int, string?> watchIdAt)
    {
        switch (call.Tool)
        {
            case "reminder.set" when Text(call, "text") is { } text:
                DateTimeOffset due;
                if (call.Args.TryGetProperty("inMinutes", out var m) && m.TryGetInt32(out var mins))
                {
                    due = now.AddMinutes(mins);
                    due = due.AddTicks(-(due.Ticks % TimeSpan.TicksPerMinute));   // the engine reads only HH:mm: NotAfter is that minute
                    return (Build(w => { w.WriteString("at", due.ToString("HH:mm", CultureInfo.InvariantCulture)); w.WriteString("text", text); }, call), due, null);
                }
                if (Text(call, "at") is { } at && TimeOnly.TryParseExact(at, "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var t))
                {
                    due = new DateTimeOffset(now.Date + t.ToTimeSpan(), now.Offset);
                    if (due <= now) due = due.AddDays(1);   // the engine moves a time already past today to tomorrow
                    return (call, due, null);
                }
                break;
            case "watch.stop" when call.Args.TryGetProperty("n", out var n) && n.TryGetInt32(out var idx):
                return (call, null, watchIdAt(idx));
        }
        return (call, null, null);
    }

    /// <summary>The call to run now, or null when it lost its meaning («ما عاد إلو معنى»): time passed or the page is gone.</summary>
    public static ToolCall? Unpin(Approval a, DateTimeOffset now, Func<string, int?> watchIndexOf)
    {
        var call = new ToolCall(a.Tool, JsonDocument.Parse(a.Args).RootElement.Clone());
        if (a.NotAfter is { } na && now >= na) return null;
        if (a.Tool == "watch.stop")   // no page pinned at ask time (n pointed at nothing) is stale too: a later watch must not take its number
            return a.Target is { } id && watchIndexOf(id) is { } i ? Build(w => w.WriteNumber("n", i), call) : null;
        return call;
    }

    /// <summary>The guard again with the turn as it was asked and today's senses: Ask still passes (he said yes), only Refuse blocks.</summary>
    public static bool LateOk(IToolRegistry registry, IAutonomyPolicy policy, Approval a, ToolCall call, AutonomyContext now, bool hisTimerRunning) =>
        Guard.Check(registry, policy, call, new GuardInput(a.Turn.TurnKind, a.Turn.Source, a.Turn.Tainted, LinkTurn: false, a.Turn.Line,
            now, hisTimerRunning, MusicPauseForCall: false, GateClosedBy: () => null, LinkFromHim: _ => a.Turn.LinkFromHim)).Verdict != Verdict.Refuse;

    private static string? Text(ToolCall c, string key) =>
        c.Args.ValueKind == JsonValueKind.Object && c.Args.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static ToolCall Build(Action<Utf8JsonWriter> fill, ToolCall src)
    {
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms)) { w.WriteStartObject(); fill(w); w.WriteEndObject(); }
        return src with { Args = JsonDocument.Parse(ms.ToArray()).RootElement.Clone() };
    }
}
