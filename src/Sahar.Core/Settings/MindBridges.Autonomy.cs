using System.Text;
using System.Text.Json;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Log;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Settings;

// STREAM C owns this file (feat/0.14-autonomy): «شو عملت اليوم» — mind-log, mind-undo, mind-feedback.
public static partial class MindBridges
{
    /// <summary>The log when she is not running: read from the encrypted box (nothing can be undone then).</summary>
    public static Func<IActionLog> AutonomyOfflineLog { get; set; } = () =>
        MindParts.ActionLog(MindParts.SecretBox(MindPaths.Personal), _ => null, () => DateTimeOffset.Now);

    /// <summary>0.31: where his «لا» to her suggestions is kept.</summary>
    public static Func<ISecretBox> AutonomyBox { get; set; } = () => MindParts.SecretBox(MindPaths.Personal);

    static partial void AddAutonomy(Dictionary<string, Handler> t, MindBridgeContext ctx)
    {
        // {day: today|yesterday|all|own|own-today|own-yesterday} → {engine, log:{entries, counts}}. She answers (she knows what can still be undone).
        t["mind-log"] = async req =>
        {
            var day = AutStr(req, "day") is "yesterday" or "all" or "own" or "own-today" or "own-yesterday" ? AutStr(req, "day")! : "today";
            var kv = await ctx.Engine.CommandAsync("mind-log", new() { ["day"] = day });
            string? json = kv is not null && kv.TryGetValue("json64", out var b64) ? AutDecode(b64) : null;
            bool engine = json is not null;
            if (json is null)
            {
                var log = AutonomyOfflineLog();
                json = ActionLogView.Json(ActionLogView.Pick(log, day, ctx.Now()), _ => false);
            }
            return new MindBridgeReply(true, w =>
            {
                w.WriteBoolean("engine", engine);
                w.WritePropertyName("log");
                w.WriteRawValue(json);
            });
        };
        // {entry} → ok when the inverse ran (a timer still running, a note still there, the old setting back).
        t["mind-undo"] = async req =>
        {
            if (AutStr(req, "entry") is not { Length: > 0 } id) return MindBridgeReply.Fail("bad-request");
            var kv = await ctx.Engine.CommandAsync("mind-undo", new() { ["id"] = id });
            if (kv is null) return MindBridgeReply.Fail("engine-off");
            return kv.GetValueOrDefault("ok") == "true" ? new MindBridgeReply(true, _ => { }) : MindBridgeReply.Fail("too-late");
        };
        // {entry, value: 1 | -1 | 0} → 👍 / 👎 / none.
        t["mind-feedback"] = async req =>
        {
            if (AutStr(req, "entry") is not { Length: > 0 } id || !req.TryGetProperty("value", out var v) || v.ValueKind != JsonValueKind.Number
                || !v.TryGetInt32(out int value) || value is < -1 or > 1)
                return MindBridgeReply.Fail("bad-request");
            var kv = await ctx.Engine.CommandAsync("mind-feedback", new() { ["id"] = id, ["value"] = value.ToString(System.Globalization.CultureInfo.InvariantCulture) });
            if (kv is null) AutonomyOfflineLog().Feedback(id, value);   // she is off: nobody else writes the log now
            return new MindBridgeReply(true, _ => { });
        };
        // 0.31 «استقلاليتي»: {} → {hints:[{kind, to, count}]}: levels his answers earned. He changes the level (mindTrust…), never she.
        t["mind-trust"] = _ =>
        {
            IReadOnlyList<TrustHint> hints = [];   // his levels or his «لا» cannot be read now: nothing is suggested
            if (SettingsStore.Readable(ctx.SettingsPath) && TrustNo.Load(AutonomyBox()) is { } no)
            {
                var s = SettingsStore.Load(ctx.SettingsPath);
                hints = TrustHints.For(AutonomyOfflineLog().All(), k => Trust.Of(s, k), no, ctx.Now());
            }
            return Task.FromResult(new MindBridgeReply(true, w =>
            {
                w.WriteStartArray("hints");
                foreach (var h in hints)
                {
                    w.WriteStartObject();
                    w.WriteString("kind", h.Kind.ToString().ToLowerInvariant());
                    w.WriteString("to", h.To.ToString().ToLowerInvariant());
                    w.WriteNumber("count", h.Count);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
            }));
        };
        // {kind} → his «لا»: not suggested again for a while.
        t["mind-trust-decline"] = req =>
        {
            TrustKind? kind = AutStr(req, "kind") switch
            {
                "time" => TrustKind.Time, "music" => TrustKind.Music, "play" => TrustKind.Play, "notes" => TrustKind.Notes, _ => null,
            };
            return Task.FromResult(kind is not { } k ? MindBridgeReply.Fail("bad-request")
                : TrustNo.Add(AutonomyBox(), k, ctx.Now()) ? new MindBridgeReply(true, _ => { }) : MindBridgeReply.Fail("busy"));
        };
    }

    private static string? AutStr(JsonElement req, string name) =>
        req.ValueKind == JsonValueKind.Object && req.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string? AutDecode(string b64)
    {
        try { return Encoding.UTF8.GetString(Convert.FromBase64String(b64)); }
        catch (FormatException) { return null; }
    }
}
