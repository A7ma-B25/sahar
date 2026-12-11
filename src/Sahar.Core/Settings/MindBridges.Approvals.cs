using System.Text.Json;

namespace Sahar.Core.Settings;

// 2ب «الصندوق»: approvals, approvals-answer. The box belongs to her running engine (its lock is per process): this app
// never reads or writes it; when she is off the list is empty and says so.
public static partial class MindBridges
{
    static partial void AddApprovals(Dictionary<string, Handler> t, MindBridgeContext ctx)
    {
        // {} → {engine, pending, recent, count}.
        t["approvals"] = async _ =>
        {
            var kv = await ctx.Engine.CommandAsync("approvals-list", null);
            string? json = kv is not null && kv.TryGetValue("json64", out var b64) ? AutDecode(b64) : null;
            bool engine = json is not null;
            json ??= Sahar.Core.Mind.Approvals.ApprovalView.Json([], [], new Dictionary<string, string>());
            using var doc = JsonDocument.Parse(json);
            var list = doc.RootElement.Clone();
            return new MindBridgeReply(true, w =>
            {
                w.WriteBoolean("engine", engine);
                foreach (var p in list.EnumerateObject()) p.WriteTo(w);
            });
        };
        // {approval, yes | pick, token} → ok, or her reason (front | link | token | answered). pick (a whole number, 0 up) answers a memory fix.
        t["approvals-answer"] = async req =>
        {
            if (AutStr(req, "approval") is not { Length: > 0 } id || AutStr(req, "token") is not { Length: > 0 } token)
                return MindBridgeReply.Fail("bad-request");
            var args = new Dictionary<string, string> { ["id"] = id, ["token"] = token };
            bool hasPick = req.TryGetProperty("pick", out var pk), hasYes = req.TryGetProperty("yes", out var y);
            if (hasPick == hasYes) return MindBridgeReply.Fail("bad-request");   // exactly one
            if (hasPick)
            {
                if (pk.ValueKind != JsonValueKind.Number || !pk.TryGetInt32(out var n) || n < 0) return MindBridgeReply.Fail("bad-request");
                args["pick"] = n.ToString(System.Globalization.CultureInfo.InvariantCulture);
            }
            else
            {
                if (y.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return MindBridgeReply.Fail("bad-request");
                args["yes"] = y.GetBoolean() ? "true" : "false";
            }
            var kv = await ctx.Engine.CommandAsync("approvals-answer", args);
            if (kv is null) return MindBridgeReply.Fail("engine-off");
            return kv.GetValueOrDefault("ok") == "true" ? new MindBridgeReply(true, _ => { }) : MindBridgeReply.Fail(kv.GetValueOrDefault("why") ?? "answered");
        };
    }
}
