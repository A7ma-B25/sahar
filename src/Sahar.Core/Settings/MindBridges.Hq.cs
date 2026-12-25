using System.Text.Json;
using Sahar.Core.Hq;

namespace Sahar.Core.Settings;

// «المقر», the live island (spec 2026-12-24 «الأخبار»): hq. Her engine answers from its memory: asking never asks nor wakes her Mind.
// The number lives here, beside the page: whatever happened to her meanwhile (off, back, another run of hers), a change is a new number.
public static partial class MindBridges
{
    static partial void AddHq(Dictionary<string, Handler> t, MindBridgeContext ctx)
    {
        string? last = null;
        long rev = 0;
        // {since?: rev} → {rev, same:true} while nothing changed since; else {rev, mind, dept, staff, run, approvals} (HqBoard.Json).
        t["hq"] = async req =>
        {
            var kv = await ctx.Engine.CommandAsync("hq", null);
            var body = kv is null && !ctx.Engine.Running ? new HqBoard().Json(mind: false, approvals: 0, _ => false, ctx.Now()) : Json64(kv);
            if (body is null) return MindBridgeReply.Fail("failed");   // she is there and did not answer this once: the page keeps what it shows
            if (body != last) (last, rev) = (body, rev + 1);
            long now = rev;
            bool same = req.TryGetProperty("since", out var s) && s.ValueKind == JsonValueKind.Number && s.TryGetInt64(out var had) && had == now;
            using var doc = JsonDocument.Parse(body);
            var answer = doc.RootElement.Clone();
            return new MindBridgeReply(true, w =>
            {
                w.WriteNumber("rev", now);
                if (same) w.WriteBoolean("same", true);
                else foreach (var p in answer.EnumerateObject()) p.WriteTo(w);
            });
        };
    }
}
