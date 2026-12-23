using System.Text;
using System.Text.Json;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Mind.Log;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Mind.Log;

/// <summary>C4: the settings page's «شو عملت اليوم» requests (mind-log, mind-undo, mind-feedback).</summary>
public sealed class AutonomyBridgeTests
{
    private sealed class Box : ISecretBox
    {
        public readonly Dictionary<string, byte[]> Files = [];
        public byte[]? Read(string name) => Files.TryGetValue(name, out var b) ? b : null;
        public void Write(string name, ReadOnlySpan<byte> data) => Files[name] = data.ToArray();
        public void Delete(string name) => Files.Remove(name);
    }

    private sealed class HeldBox : ISecretBox
    {
        public byte[]? Read(string name) => null;
        public bool TryRead(string name, out byte[]? data) { data = null; return false; }
        public void Write(string name, ReadOnlySpan<byte> data) => throw new IOException();
        public void Delete(string name) { }
    }

    private sealed class Engine(Func<string, Dictionary<string, string>?, IReadOnlyDictionary<string, string>?> answer) : IEngineLink
    {
        public readonly List<(string, Dictionary<string, string>?)> Calls = [];
        public bool Running => true;
        public Task<bool> ReloadAsync(bool askHello = false) => Task.FromResult(true);
        public Task<(bool Ok, string? Reason)> TryShortcutAsync(string value) => Task.FromResult((true, (string?)null));
        public Task<CityResult> FindCityAsync(string text) => Task.FromResult(new CityResult(null, null));
        public Task<bool> ClearClipboardAsync() => Task.FromResult(true);
        public Task<EraseOutcome?> EraseAllAsync() => Task.FromResult<EraseOutcome?>(new EraseOutcome([], true));
        public Task<IReadOnlyDictionary<string, string>?> CommandAsync(string name, Dictionary<string, string>? args)
        {
            Calls.Add((name, args));
            return Task.FromResult(answer(name, args));
        }
    }

    private static readonly DateTimeOffset Now = new(2026, 11, 13, 10, 12, 0, TimeSpan.FromHours(3));

    private static async Task<JsonElement> Ask(IEngineLink engine, string json, string? settings = null)
    {
        var bridge = new SettingsBridge(settings ?? Path.Combine(Path.GetTempPath(), "sahar-none-" + Guid.NewGuid().ToString("n") + ".json"), engine,
            new NoLocator(), () => Now, Path.GetTempPath());
        return JsonDocument.Parse(await bridge.HandleAsync(json)).RootElement.Clone();
    }

    private sealed class NoLocator : ILocator
    {
        public Task<(double Lat, double Lon)?> LocateAsync() => Task.FromResult<(double, double)?>(null);
    }

    [Fact]
    public async Task Log_FromTheEngine()
    {
        var body = ActionLogView.Json([new ActionEntry("a", Now, "timer.start", "شغّلت مؤقت ٢٥ دقيقة", ActSource.User, "ركّزني", ActionOutcome.Done, "t")], _ => true);
        var engine = new Engine((n, a) => n == "mind-log" && a!["day"] == "yesterday"
            ? new Dictionary<string, string> { ["json64"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(body)) } : null);
        var r = await Ask(engine, """{"id":1,"type":"mind-log","day":"yesterday"}""");
        Assert.True(r.GetProperty("ok").GetBoolean());
        Assert.True(r.GetProperty("engine").GetBoolean());
        var e = r.GetProperty("log").GetProperty("entries")[0];
        Assert.Equal("شغّلت مؤقت ٢٥ دقيقة", e.GetProperty("summary").GetString());
        Assert.True(e.GetProperty("undo").GetBoolean());
        Assert.Equal("ركّزني", e.GetProperty("why").GetString());
        Assert.Equal(1, r.GetProperty("log").GetProperty("counts").GetProperty("all").GetInt32());
    }

    [Fact]
    public async Task Log_SheIsOff_ReadsTheBox_NothingUndoable()
    {
        var box = new Box();
        var log = MindParts.ActionLog(box, _ => null, () => Now);
        log.Append("note.save", "حفظت ملاحظة", ActSource.User, null, ActionOutcome.Done, "n");
        log.Append("settings.set", "سألتك: شغّل الطقس؟", ActSource.Self, null, ActionOutcome.AskedNo, null);
        log.Append("claude.permission", "Claude بدّه إذنك", ActSource.Self, null, ActionOutcome.Refused, null);
        var keep = MindBridges.AutonomyOfflineLog;
        MindBridges.AutonomyOfflineLog = () => MindParts.ActionLog(box, _ => null, () => Now);   // the test's own day: the log keeps 30
        try
        {
            var r = await Ask(new Engine((_, _) => null), """{"id":2,"type":"mind-log","day":"all"}""");
            Assert.False(r.GetProperty("engine").GetBoolean());
            var entries = r.GetProperty("log").GetProperty("entries");
            Assert.Equal(3, entries.GetArrayLength());
            Assert.All(entries.EnumerateArray(), e => Assert.False(e.GetProperty("undo").GetBoolean()));
            var counts = r.GetProperty("log").GetProperty("counts");
            Assert.Equal((3, 1, 1), (counts.GetProperty("all").GetInt32(), counts.GetProperty("asked").GetInt32(), counts.GetProperty("refused").GetInt32()));
            // 👍 while she is off goes straight to the box
            var id = entries[0].GetProperty("id").GetString()!;
            var fb = await Ask(new Engine((_, _) => null), $$"""{"id":3,"type":"mind-feedback","entry":"{{id}}","value":1}""");
            Assert.True(fb.GetProperty("ok").GetBoolean());
            Assert.Equal(1, MindParts.ActionLog(box, _ => null, () => Now).All().First(e => e.Id == id).Feedback);
            Assert.False((await Ask(new Engine((_, _) => null), """{"id":6,"type":"mind-feedback","entry":"x","value":7}""")).GetProperty("ok").GetBoolean());
        }
        finally { MindBridges.AutonomyOfflineLog = keep; }
    }

    /// <summary>0.31 «استقلاليتي»: her suggestions come from his answers in the box, and his «لا» is kept there.</summary>
    [Fact]
    public async Task Trust_HintsFromTheBox_AndHisNo()
    {
        var box = new Box();
        var log = MindParts.ActionLog(box, _ => null, () => Now);
        for (int i = 0; i < TrustHints.Last; i++) log.Append("music.control", "سألتك", ActSource.Self, null, ActionOutcome.AskedYes, null);
        var path = Path.Combine(Path.GetTempPath(), "sahar-trust-" + Guid.NewGuid().ToString("n") + ".json");
        SettingsStore.Save(path, new SaharSettings { MindTrustMusic = TrustLevel.Ask });
        var (keepLog, keepBox) = (MindBridges.AutonomyOfflineLog, MindBridges.AutonomyBox);
        MindBridges.AutonomyOfflineLog = () => MindParts.ActionLog(box, _ => null, () => Now);
        MindBridges.AutonomyBox = () => box;
        try
        {
            var engine = new Engine((_, _) => null);
            var hint = Assert.Single((await Ask(engine, """{"id":1,"type":"mind-trust"}""", path)).GetProperty("hints").EnumerateArray());
            Assert.Equal(("music", "alone", 5), (hint.GetProperty("kind").GetString(), hint.GetProperty("to").GetString(), hint.GetProperty("count").GetInt32()));
            foreach (var bad in new[] { "\"money\"", "1", "\"7\"", "null" })
                Assert.Equal("bad-request", (await Ask(engine, $$"""{"id":2,"type":"mind-trust-decline","kind":{{bad}}}""", path)).GetProperty("error").GetString());
            Assert.True((await Ask(engine, """{"id":3,"type":"mind-trust-decline","kind":"music"}""", path)).GetProperty("ok").GetBoolean());
            Assert.Empty((await Ask(engine, """{"id":4,"type":"mind-trust"}""", path)).GetProperty("hints").EnumerateArray());
            Assert.Empty(engine.Calls);
            // review M1, M2: his «لا» or his levels cannot be read now → nothing is suggested
            MindBridges.AutonomyBox = () => new HeldBox();
            Assert.Empty((await Ask(engine, """{"id":5,"type":"mind-trust"}""", path)).GetProperty("hints").EnumerateArray());
            MindBridges.AutonomyBox = () => new Box();
            Assert.Single((await Ask(engine, """{"id":6,"type":"mind-trust"}""", path)).GetProperty("hints").EnumerateArray());
            File.WriteAllText(path, "{ not json");
            Assert.Empty((await Ask(engine, """{"id":7,"type":"mind-trust"}""", path)).GetProperty("hints").EnumerateArray());
        }
        finally
        {
            (MindBridges.AutonomyOfflineLog, MindBridges.AutonomyBox) = (keepLog, keepBox);
            File.Delete(path);
        }
    }

    [Fact]
    public async Task Log_Own_IsAskedForByName()
    {
        var engine = new Engine((_, _) => null);
        foreach (var day in new[] { "own", "own-today", "own-yesterday", "own-money" })
            await Ask(engine, $$"""{"id":1,"type":"mind-log","day":"{{day}}"}""");
        Assert.Equal(["own", "own-today", "own-yesterday", "today"], engine.Calls.Select(c => c.Item2!["day"]));
    }

    [Fact]
    public async Task Undo_GoesToTheEngine()
    {
        var engine = new Engine((n, a) => n == "mind-undo" ? new Dictionary<string, string> { ["ok"] = a!["id"] == "live" ? "true" : "false" } : null);
        Assert.True((await Ask(engine, """{"id":4,"type":"mind-undo","entry":"live"}""")).GetProperty("ok").GetBoolean());
        var late = await Ask(engine, """{"id":5,"type":"mind-undo","entry":"gone"}""");
        Assert.Equal("too-late", late.GetProperty("error").GetString());
        var off = await Ask(new Engine((_, _) => null), """{"id":6,"type":"mind-undo","entry":"live"}""");
        Assert.Equal("engine-off", off.GetProperty("error").GetString());
        Assert.Equal("bad-request", (await Ask(engine, """{"id":7,"type":"mind-undo"}""")).GetProperty("error").GetString());
    }

    [Fact]
    public async Task Feedback_SheIsOn_GoesToHer()
    {
        var engine = new Engine((n, _) => n == "mind-feedback" ? new Dictionary<string, string> { ["ok"] = "true" } : null);
        Assert.True((await Ask(engine, """{"id":8,"type":"mind-feedback","entry":"e1","value":-1}""")).GetProperty("ok").GetBoolean());
        Assert.Equal(("mind-feedback", "e1", "-1"), (engine.Calls[0].Item1, engine.Calls[0].Item2!["id"], engine.Calls[0].Item2!["value"]));
    }
}
