using System.Text;
using System.Text.Json;
using Sahar.Core.Heart;

namespace Sahar.Core.Settings;

// 0.22 «قلبها» (spec 2026-11-30 heart §8): mind-heart (her heart now), mind-heart-calm («روقي»), mind-heart-sensitivity.
public static partial class MindBridges
{
    /// <summary>heart.json beside settings.json (her running engine owns it; this side reads/writes it only while she is off).</summary>
    private static string HeartPath(MindBridgeContext ctx) => Path.Combine(Path.GetDirectoryName(Path.GetFullPath(ctx.SettingsPath))!, HeartStore.FileName);

    static partial void AddHeart(Dictionary<string, Handler> t, MindBridgeContext ctx)
    {
        // {} → {engine, heart:{feelings[], valence, energy, needs[], bond, dominant, face, reasons[], sensitivity{}}}
        t["mind-heart"] = async _ =>
        {
            var kv = await ctx.Engine.CommandAsync("mind-heart", null);
            string? json = null;
            if (kv is not null && kv.TryGetValue("json64", out var b64))
            {
                try { json = Encoding.UTF8.GetString(Convert.FromBase64String(b64)); JsonDocument.Parse(json).Dispose(); }
                catch (Exception e) when (e is FormatException or JsonException) { json = null; }
            }
            bool engine = json is not null;
            json ??= HeartReport.Json(HeartStore.Load(HeartPath(ctx), ctx.Now()));   // she is off: her saved heart
            return new MindBridgeReply(true, w =>
            {
                w.WriteBoolean("engine", engine);
                w.WritePropertyName("heart");
                w.WriteRawValue(json);
            });
        };
        // {} → ok («روقي»: back to calm).
        t["mind-heart-calm"] = async _ =>
        {
            var kv = await ctx.Engine.CommandAsync("mind-heart-calm", null);
            if (kv is null)
            {
                var h = HeartStore.Load(HeartPath(ctx), ctx.Now(), out bool unread);
                if (unread) return MindBridgeReply.Fail("unreadable");
                h.Calm(ctx.Now());
                if (!HeartStore.Save(HeartPath(ctx), h, ctx.Now())) return MindBridgeReply.Fail("unreadable");
            }
            return new MindBridgeReply(true, _ => { });
        };
        // {family: warm|curious|quiet|worry|hurt|heat, value: 0|1|2} → ok.
        t["mind-heart-sensitivity"] = async req =>
        {
            var family = req.ValueKind == JsonValueKind.Object && req.TryGetProperty("family", out var f) && f.ValueKind == JsonValueKind.String ? Feelings.ParseFamily(f.GetString()) : null;
            if (family is not { } fam || !req.TryGetProperty("value", out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out int value) || value is < 0 or > 2)
                return MindBridgeReply.Fail("bad-request");
            var kv = await ctx.Engine.CommandAsync("mind-heart-sensitivity", new()
            {
                ["family"] = Feelings.FamilyWires[(int)fam], ["value"] = value.ToString(System.Globalization.CultureInfo.InvariantCulture),
            });
            if (kv is null)
            {
                var h = HeartStore.Load(HeartPath(ctx), ctx.Now(), out bool unread);
                if (unread) return MindBridgeReply.Fail("unreadable");
                h.SetSensitivity(fam, value);
                if (!HeartStore.Save(HeartPath(ctx), h, ctx.Now())) return MindBridgeReply.Fail("unreadable");
            }
            return new MindBridgeReply(true, _ => { });
        };
    }
}
