using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Sahar.Core.Jobs;

namespace Sahar.Core.Settings;

// 0.27 «شغلي» and «هيرمز» (spec §10, §11): the jobs page's ops (a job by its id only; the engine and her Mind do the work) and the
// Hermes settings. «هيرمز: شغّال / موقّف» (<c>hermes.enabled</c>) is the ONLY writer of <see cref="SaharSettings.HermesEnabled"/> in
// the product — not her brain, not the chat, not the door, not the generic «set» (a grep test holds this). A key passes here once,
// base64, to the engine and on to her Mind, which seals it; this process never stores it, never echoes it and no log names it.
public static partial class MindBridges
{
    private static readonly Regex JobId = new("^[0-9a-f]{12}$", RegexOptions.CultureInvariant);
    public const int MinBudget = 5, MaxBudget = 50, MaxKey = 512;

    static partial void AddJobs(Dictionary<string, Handler> t, MindBridgeContext ctx)
    {
        // {refresh?: "true"} → {engine, jobs:[{id, state, brain, steps, used, reserved, minutes, confirmed, options, error, question}]}.
        // refresh asks her Mind to send every job again (the page does it once when it opens; its polls read what she holds).
        t["jobs.list"] = async req =>
        {
            var kv = await ctx.Engine.CommandAsync("jobs-list", new() { ["refresh"] = Str(req, "refresh") == "true" ? "true" : "false" });
            string json = Json64(kv) is { } j && IsArray(j) ? j : "[]";
            return new MindBridgeReply(true, w =>
            {
                w.WriteBoolean("engine", kv is not null);
                w.WritePropertyName("jobs");
                w.WriteRawValue(json);
            });
        };
        // {job} → the engine tells the Mind (stop / finish), or brings the result card to the front (open)
        foreach (var op in new[] { "stop", "finish", "open" })
            t["jobs." + op] = async req =>
            {
                if (Str(req, "job") is not { } id || !JobId.IsMatch(id)) return MindBridgeReply.Fail("bad-request");
                var kv = await ctx.Engine.CommandAsync("jobs-op", new() { ["op"] = op, ["job"] = id });
                if (kv is null) return MindBridgeReply.Fail(EngineOff);
                return op == "open" && kv.GetValueOrDefault("ok") != "true" ? MindBridgeReply.Fail("no-card") : new MindBridgeReply(true, _ => { });
            };
        // {} → {engine, enabled, budget, used, check, keys:{online, local}}: the settings, and the Mind's last facts (codes, numbers, yes/no)
        t["hermes.status"] = async _ =>
        {
            var s = SettingsStore.Readable(ctx.SettingsPath) ? SettingsStore.Load(ctx.SettingsPath) : new SaharSettings();
            var kv = await ctx.Engine.CommandAsync("hermes-status", new() { ["refresh"] = "true" });
            string? check = null;
            int used = 0;
            bool online = false, local = false;
            if (Json64(kv) is { } json)
                try
                {
                    using var d = JsonDocument.Parse(json);
                    var r = d.RootElement;
                    if (r.ValueKind == JsonValueKind.Object)
                    {
                        if (r.TryGetProperty("check", out var c) && c.ValueKind == JsonValueKind.String) check = HermesStatus.CheckCode(c.GetString());
                        if (r.TryGetProperty("used", out var u) && u.ValueKind == JsonValueKind.Number && u.TryGetInt32(out var n)) used = Math.Max(0, n);
                        if (r.TryGetProperty("keys", out var k) && k.ValueKind == JsonValueKind.Object)
                        {
                            online = k.TryGetProperty("online", out var o) && o.ValueKind == JsonValueKind.True;
                            local = k.TryGetProperty("local", out var l) && l.ValueKind == JsonValueKind.True;
                        }
                    }
                }
                catch (JsonException) { }
            return new MindBridgeReply(true, w =>
            {
                w.WriteBoolean("engine", kv is not null);
                w.WriteBoolean("enabled", s.HermesEnabled);
                w.WriteNumber("budget", s.HermesDailyBudget);
                w.WriteNumber("used", used);
                w.WriteString("check", check);
                w.WriteStartObject("keys");
                w.WriteBoolean("online", online);
                w.WriteBoolean("local", local);
                w.WriteEndObject();
            });
        };
        // {value: bool} → the kill switch. The only place HermesEnabled is written; her runner reads it every second.
        t["hermes.enabled"] = req =>
        {
            if (!req.TryGetProperty("value", out var v) || v.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return Task.FromResult(MindBridgeReply.Fail(SettingsPatch.BadValue));
            bool on = v.GetBoolean();
            return Write(ctx, s => s with { HermesEnabled = on });
        };
        // {value: 5..50} → today's request budget
        t["hermes.budget.set"] = req =>
        {
            if (!req.TryGetProperty("value", out var v) || v.ValueKind != JsonValueKind.Number || !v.TryGetInt32(out var n) || n < MinBudget || n > MaxBudget)
                return Task.FromResult(MindBridgeReply.Fail(SettingsPatch.BadValue));
            return Write(ctx, s => s with { HermesDailyBudget = n });
        };
        // {profile: online|local, key} → her Mind seals it in its box; nothing comes back but ok
        t["hermes.key.set"] = async req =>
        {
            var profile = Str(req, "profile");
            if (profile is not ("online" or "local")) return MindBridgeReply.Fail("bad-profile");
            var key = Str(req, "key")?.Trim();
            if (string.IsNullOrEmpty(key) || key.Length > MaxKey || key.Any(c => char.IsControl(c) || char.IsWhiteSpace(c))) return MindBridgeReply.Fail("bad-key");
            var kv = await ctx.Engine.CommandAsync("hermes-op", new() { ["op"] = "key", ["profile"] = profile, ["key64"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(key)) });
            return kv is null ? MindBridgeReply.Fail(EngineOff) : new MindBridgeReply(true, _ => { });
        };
    }

    /// <summary>Writes the change to settings.json and tells her; the reply carries the settings so the page follows.</summary>
    private static async Task<MindBridgeReply> Write(MindBridgeContext ctx, Func<SaharSettings, SaharSettings> change)
    {
        if (!SettingsStore.TryUpdate(ctx.SettingsPath, change, out var saved)) return MindBridgeReply.Fail(SettingsBridge.Unreadable);
        await ctx.Engine.ReloadAsync();
        return new MindBridgeReply(true, w =>
        {
            w.WritePropertyName("value");
            w.WriteRawValue(SettingsStore.ToJson(saved!));
        });
    }

    private static string? Json64(IReadOnlyDictionary<string, string>? kv)
    {
        if (kv is null || !kv.TryGetValue("json64", out var b64)) return null;
        try { return Encoding.UTF8.GetString(Convert.FromBase64String(b64)); }
        catch (FormatException) { return null; }
    }

    private static bool IsArray(string json)
    {
        try { using var d = JsonDocument.Parse(json); return d.RootElement.ValueKind == JsonValueKind.Array; }
        catch (JsonException) { return false; }
    }
}
