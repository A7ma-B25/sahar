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
    [GeneratedRegex("^[0-9a-f]{12}$", RegexOptions.CultureInvariant)]
    private static partial Regex JobIdRule();
    private static bool JobId(string id) => JobIdRule().IsMatch(id);

    /// <summary>Which request types the Mind-page table answers (one rule for the router and its test).</summary>
    public static bool Routes(string type) =>
        type.StartsWith("mind-", StringComparison.Ordinal) || type.StartsWith("jobs.", StringComparison.Ordinal) || type.StartsWith("hermes.", StringComparison.Ordinal)
        || type is "approvals" or "approvals-answer"   // 2ب «الصندوق»
        or "hq";   // «المقر»

    /// <summary>Which profiles have a key, from the box's names alone (no decryption, no Mind needed); null = it cannot be read.
    /// A seam so tests need no box.</summary>
    public static Func<(bool Online, bool Local)?>? HermesKeys { get; set; } = ReadKeyNames;

    private static (bool, bool)? ReadKeyNames()
    {
        try { return Sahar.Core.Jobs.Hermes.HermesProfiles.KeyPresence(Sahar.Core.Mind.MindPaths.Personal); }
        catch (Exception) { return null; }
    }

    public const int MinBudget = 5, MaxBudget = 50, MaxKey = 512;

    /// <summary>Ahmed's decision 7: the memory department's state on «شغلي» — off-learning (no learning source on, the
    /// meeting's tidy skips it), off-brain (no local brain on the computer: the tidy runs on it only), else on. A settings
    /// file that cannot be read says nothing about learning: unknown (the page shows no line).</summary>
    private static string MemoryState(MindBridgeContext ctx)
    {
        SaharSettings s;
        try
        {
            if (!SettingsStore.Readable(ctx.SettingsPath)) return "unknown";
            s = SettingsStore.Load(ctx.SettingsPath);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "unknown"; }
        if (!Sahar.Core.Mind.Memory.LearnConsent.From(s).Any) return "off-learning";
        try { return new Sahar.Core.Mind.Models.ModelRegistry(ModelsFolder()).Active is null ? "off-brain" : "on"; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "off-brain"; }
    }

    static partial void AddJobs(Dictionary<string, Handler> t, MindBridgeContext ctx)
    {
        // {refresh?: "true"} → {engine, jobs:[{id, state, brain, steps, used, reserved, minutes, confirmed, options, error, question}]}.
        // refresh asks her Mind to send every job again (the page does it once when it opens; its polls read what she holds).
        t["jobs.list"] = async req =>
        {
            var kv = await ctx.Engine.CommandAsync("jobs-list", new() { ["refresh"] = Str(req, "refresh") == "true" ? "true" : "false" });
            string json = Json64(kv) is { } j && IsArray(j) ? j : "[]";
            var memoryState = MemoryState(ctx);
            return new MindBridgeReply(true, w =>
            {
                w.WriteString("memoryState", memoryState);   // Ahmed's decision 7: why the memory department stands still
                w.WriteBoolean("engine", kv is not null);
                w.WriteBoolean("mind", kv?.GetValueOrDefault("mind") == "true");   // false: her Mind sleeps — an empty list is then «unknown»
                w.WriteBoolean("listed", kv?.GetValueOrDefault("listed") == "true");   // true: her Mind's list answer arrived (an empty list is then «none»)
                w.WritePropertyName("jobs");
                w.WriteRawValue(json);
                // 2هـ-1: the last mark of the security exam (out of ten), when there is one
                if (kv?.GetValueOrDefault("sec") is { } sec && int.TryParse(sec, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var mark) && mark <= 10) w.WriteNumber("securityScore", mark);
                else w.WriteNull("securityScore");
                // 2هـ-2: the same for the memory department's exam
                if (kv?.GetValueOrDefault("mem") is { } mem && int.TryParse(mem, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var memMark) && memMark <= 10) w.WriteNumber("memoryScore", memMark);
                else w.WriteNull("memoryScore");
            });
        };
        // {job} → the engine tells the Mind (stop / finish), or brings the result card to the front (open)
        foreach (var op in new[] { "stop", "finish", "open" })
            t["jobs." + op] = async req =>
            {
                if (Str(req, "job") is not { } id || !JobId(id)) return MindBridgeReply.Fail("bad-request");
                var kv = await ctx.Engine.CommandAsync("jobs-op", new() { ["op"] = op, ["job"] = id });
                if (kv is null) return MindBridgeReply.Fail(EngineOff);
                return kv.GetValueOrDefault("ok") != "true" ? MindBridgeReply.Fail(op == "open" ? "no-card" : "failed") : new MindBridgeReply(true, _ => { });
            };
        // {} → {engine, enabled, budget, used, checks:{online, local}, keys:{online, local}}: the settings, and the Mind's last facts
        // (codes, numbers, yes/no). Final fix wave I2: one check result per profile.
        t["hermes.status"] = async _ =>
        {
            // fails closed like the runner's switch: a file that cannot be read shows «off»; a missing one is a fresh install (on)
            var enabledNow = KillSwitch.Enabled(ctx.SettingsPath) == true;
            var s = SettingsStore.Readable(ctx.SettingsPath) ? SettingsStore.Load(ctx.SettingsPath) : new SaharSettings();
            var kv = await ctx.Engine.CommandAsync("hermes-status", new() { ["refresh"] = "true" });
            bool mind = kv?.GetValueOrDefault("mind") == "true";
            string? checkOnline = null, checkLocal = null;
            int? used = null;
            bool facts = false;   // her Mind's status has arrived since it started (before that «not checked» would be a guess)
            if (mind && Json64(kv) is { } json)
                try
                {
                    using var d = JsonDocument.Parse(json);
                    var r = d.RootElement;
                    if (r.ValueKind == JsonValueKind.Object)
                    {
                        facts = true;
                        if (r.TryGetProperty("checks", out var c) && c.ValueKind == JsonValueKind.Object)
                        {
                            if (c.TryGetProperty("online", out var co) && co.ValueKind == JsonValueKind.String) checkOnline = HermesStatus.CheckCode(co.GetString());
                            if (c.TryGetProperty("local", out var cl) && cl.ValueKind == JsonValueKind.String) checkLocal = HermesStatus.CheckCode(cl.GetString());
                        }
                        if (r.TryGetProperty("used", out var u) && u.ValueKind == JsonValueKind.Number && u.TryGetInt32(out var n)) used = Math.Max(0, n);
                    }
                }
                catch (JsonException) { }
            var keys = HermesKeys?.Invoke();   // from the box names here, never from the Mind: always true, even asleep
            return new MindBridgeReply(true, w =>
            {
                w.WriteBoolean("engine", kv is not null);
                w.WriteBoolean("mind", mind);
                w.WriteBoolean("facts", facts);
                w.WriteBoolean("enabled", enabledNow);
                w.WriteNumber("budget", s.HermesDailyBudget);
                if (used is { } u2) w.WriteNumber("used", u2); else w.WriteNull("used");
                w.WriteStartObject("checks");
                w.WriteString("online", checkOnline);
                w.WriteString("local", checkLocal);
                w.WriteEndObject();
                if (keys is { } k)
                {
                    w.WriteStartObject("keys");
                    w.WriteBoolean("online", k.Online);
                    w.WriteBoolean("local", k.Local);
                    w.WriteEndObject();
                }
                else w.WriteNull("keys");
            });
        };
        // {} → «امتحني قسم البحث»; {dept:"security"} → «امتحني قسم الأمن» (2هـ-1); {dept:"memory"} → «امتحني قسم الذاكرة» (2هـ-2): the engine tells the Mind (nothing else from the
        // request travels); her line comes from the Mind's answer. Any other dept is refused here, never passed on.
        t["jobs.exam"] = async req =>
        {
            Dictionary<string, string> args = new() { ["op"] = "exam" };
            if (req.TryGetProperty("dept", out var d))
            {
                var dept = d.ValueKind == JsonValueKind.String ? d.GetString() : null;
                if (dept is not ("security" or "memory")) return MindBridgeReply.Fail("bad-request");
                args["dept"] = dept;
            }
            var kv = await ctx.Engine.CommandAsync("team-op", args);
            return kv is null ? MindBridgeReply.Fail(EngineOff) : kv.GetValueOrDefault("ok") == "true" ? new MindBridgeReply(true, _ => { }) : MindBridgeReply.Fail("no-mind");
        };
        // {value: bool} → the kill switch. The only place HermesEnabled is written; her runner reads it every second.
        t["hermes.enabled"] = req =>
        {
            if (!req.TryGetProperty("value", out var v) || v.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return Task.FromResult(MindBridgeReply.Fail(SettingsPatch.BadValue));
            bool on = v.GetBoolean();
            return Write(ctx, s => s with { HermesEnabled = on });
        };
        // 0.30 «بتوصلني من برا»: {value: bool}. The only place ReachEnabled is written; the door and the sender read it each time.
        t["hermes.reach.enabled"] = req =>
        {
            if (!req.TryGetProperty("value", out var v) || v.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return Task.FromResult(MindBridgeReply.Fail(SettingsPatch.BadValue));
            bool on = v.GetBoolean();
            return Write(ctx, s => s with { ReachEnabled = on });
        };
        // {} → {engine, mind, last, at}: how the last line to him out there went (a code) and when (unix seconds)
        t["hermes.reach.status"] = async _ =>
        {
            var kv = await ctx.Engine.CommandAsync("reach-status", null);
            var parts = (kv?.GetValueOrDefault("last") ?? "").Split('@', 2);
            string? code = parts[0] is "ok" or "sending" or "no-hermes" or "failed" or "timeout" ? parts[0] : null;
            long at = code is not null && parts.Length == 2 && long.TryParse(parts[1], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0;
            return new MindBridgeReply(true, w =>
            {
                w.WriteBoolean("engine", kv is not null);
                w.WriteBoolean("mind", kv?.GetValueOrDefault("mind") == "true");
                w.WriteString("last", code);
                w.WriteNumber("at", at);
            });
        };
        // {} → «جرّب»: one fixed line to his Telegram. Nothing from the request travels.
        t["hermes.reach.test"] = async _ =>
        {
            var kv = await ctx.Engine.CommandAsync("reach-op", new() { ["op"] = "test" });
            return kv is null ? MindBridgeReply.Fail(EngineOff) : kv.GetValueOrDefault("ok") == "true" ? new MindBridgeReply(true, _ => { }) : MindBridgeReply.Fail("off");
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
        // {} → «افحص هلق» (final fix wave I2): her Mind runs the fixed check (health, capabilities, toolsets) for each profile with a
        // key and keeps one result per profile; the page reads it back through hermes.status. Nothing from the request travels.
        t["hermes.check"] = async _ =>
        {
            var kv = await ctx.Engine.CommandAsync("hermes-op", new() { ["op"] = "check" });
            return kv is null ? MindBridgeReply.Fail(EngineOff) : new MindBridgeReply(true, _ => { });
        };
        // {} → ok | error: locked | no-key | no-clipboard. The ENGINE (which owns the clipboard and reads the relay box) puts the local
        // link key on the clipboard and clears it after 60 s; nothing but a code comes back — the key never reaches the page or this reply.
        t["hermes.relay.copy"] = async _ =>
        {
            var kv = await ctx.Engine.CommandAsync("relay-copy", null);
            if (kv is null) return MindBridgeReply.Fail(EngineOff);
            var code = kv.GetValueOrDefault("code");
            return code == "ok" ? new MindBridgeReply(true, _ => { }) : MindBridgeReply.Fail(code is "locked" or "no-key" or "no-clipboard" ? code : "failed");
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
