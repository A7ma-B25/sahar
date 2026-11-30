using System.Text;
using System.Text.Json;

namespace Sahar.Core.Settings;

// 0.24 «عيوني» (Mark I-b): mind-eyes (her eyes' facts: on, the projector, glances, online ready; the engine's pause and
// counters — numbers and codes only), mind-eyes-pause (an hour, until tomorrow, or back now).
public static partial class MindBridges
{
    static partial void AddEyes(Dictionary<string, Handler> t, MindBridgeContext ctx)
    {
        // {} → {engine, paused, pausedUntil, eyes:{on, ready, fits, bytes, done, state, glances, same, deep, online, lastMs, lastKind, onlineReady} | null}
        t["mind-eyes"] = async _ =>
        {
            var kv = await ctx.Engine.CommandAsync("eyes-status", null);
            return new MindBridgeReply(true, w => EyesReply(w, kv));
        };
        // {minutes: 0 | 60 | 1440} → like mind-eyes
        t["mind-eyes-pause"] = async req =>
        {
            int minutes = req.ValueKind == JsonValueKind.Object && req.TryGetProperty("minutes", out var m) && m.ValueKind == JsonValueKind.Number
                && m.TryGetInt32(out var n) ? n : -1;
            if (minutes is not (0 or 60 or 1440)) return MindBridgeReply.Fail("bad-request");
            var kv = await ctx.Engine.CommandAsync("eyes-pause", new() { ["minutes"] = minutes.ToString(System.Globalization.CultureInfo.InvariantCulture) });
            return kv is null ? MindBridgeReply.Fail("engine") : new MindBridgeReply(true, w => EyesReply(w, kv));
        };
    }

    private static void EyesReply(Utf8JsonWriter w, IReadOnlyDictionary<string, string>? kv)
    {
        string json = "null";
        if (kv is not null && kv.TryGetValue("json64", out var b64))
        {
            try { json = Encoding.UTF8.GetString(Convert.FromBase64String(b64)); JsonDocument.Parse(json).Dispose(); }
            catch (Exception e) when (e is FormatException or JsonException) { json = "null"; }
        }
        w.WriteBoolean("engine", kv is not null);
        w.WriteBoolean("paused", kv?.GetValueOrDefault("paused") == "true");
        w.WriteNumber("pausedUntil", long.TryParse(kv?.GetValueOrDefault("pausedUntil"), out var until) ? until : 0);
        w.WritePropertyName("eyes");
        w.WriteRawValue(json);
    }
}
