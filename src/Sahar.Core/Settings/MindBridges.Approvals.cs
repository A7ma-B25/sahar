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
        // {approval, yes, token} → ok, or her reason (front | link | token | answered).
        t["approvals-answer"] = async req =>
        {
            if (AutStr(req, "approval") is not { Length: > 0 } id || AutStr(req, "token") is not { Length: > 0 } token
                || !req.TryGetProperty("yes", out var y) || y.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
                return MindBridgeReply.Fail("bad-request");
            var kv = await ctx.Engine.CommandAsync("approvals-answer", new() { ["id"] = id, ["yes"] = y.GetBoolean() ? "true" : "false", ["token"] = token });
            if (kv is null) return MindBridgeReply.Fail("engine-off");
            return kv.GetValueOrDefault("ok") == "true" ? new MindBridgeReply(true, _ => { }) : MindBridgeReply.Fail(kv.GetValueOrDefault("why") ?? "answered");
        };
    }
}
