using System.Text;
using System.Text.Json;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Settings;

/// <summary>2ب «الصندوق»: the page asks her over the pipe; the settings app never reads or writes the box itself.</summary>
public sealed class MindApprovalsBridgeTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-ab-").FullName;
    private readonly Engine _engine = new();

    public void Dispose() => Directory.Delete(_dir, true);

    private async Task<JsonElement> Ask(string json) =>
        JsonDocument.Parse(await new SettingsBridge(Path.Combine(_dir, "settings.json"), _engine, new NoLocator(), () => DateTimeOffset.UnixEpoch, _dir).HandleAsync(json)).RootElement.Clone();

    [Fact]
    public async Task Bridge_EngineOff_EmptyAndSaysSo()
    {
        _engine.Running = false;
        var r = await Ask("""{"id":1,"type":"approvals"}""");
        Assert.True(r.GetProperty("ok").GetBoolean());
        Assert.False(r.GetProperty("engine").GetBoolean());
        Assert.Empty(r.GetProperty("pending").EnumerateArray());
        Assert.Empty(r.GetProperty("recent").EnumerateArray());
        Assert.Equal(0, r.GetProperty("count").GetInt32());

        var a = await Ask("""{"id":2,"type":"approvals-answer","approval":"a1","yes":true,"token":"t"}""");
        Assert.False(a.GetProperty("ok").GetBoolean());
        Assert.Equal("engine-off", a.GetProperty("error").GetString());
        Assert.Empty(Directory.EnumerateFiles(_dir, "*", SearchOption.AllDirectories));   // nothing written here
    }

    [Fact]
    public async Task List_RelaysHerList()
    {
        _engine.List = """{"pending":[{"id":"a1","tool":"notes.add","question":"؟","askedAt":"x","expiresAt":"y","token":"t1"}],"recent":[],"count":1}""";
        var r = await Ask("""{"id":1,"type":"approvals"}""");
        Assert.True(r.GetProperty("engine").GetBoolean());
        Assert.Equal(1, r.GetProperty("count").GetInt32());
        Assert.Equal("t1", r.GetProperty("pending")[0].GetProperty("token").GetString());
        Assert.Equal("approvals-list", _engine.Calls.Single().Name);
    }

    [Fact]
    public async Task Answer_PassesIdYesToken_AndHerRefusal()
    {
        var r = await Ask("""{"id":1,"type":"approvals-answer","approval":"a1","yes":true,"token":"t1"}""");
        Assert.True(r.GetProperty("ok").GetBoolean());
        var (name, args) = _engine.Calls.Single();
        Assert.Equal("approvals-answer", name);
        Assert.Equal(("a1", "true", "t1"), (args!["id"], args["yes"], args["token"]));

        _engine.Why = "front";
        r = await Ask("""{"id":2,"type":"approvals-answer","approval":"a1","yes":false,"token":"t1"}""");
        Assert.False(r.GetProperty("ok").GetBoolean());
        Assert.Equal("front", r.GetProperty("error").GetString());
        Assert.Equal("false", _engine.Calls[1].Args!["yes"]);
    }

    [Fact]
    public async Task Answer_Pick_PassesIndexNotYes()
    {
        var r = await Ask("""{"id":1,"type":"approvals-answer","approval":"a1","pick":2,"token":"t1"}""");
        Assert.True(r.GetProperty("ok").GetBoolean());
        var (name, args) = _engine.Calls.Single();
        Assert.Equal("approvals-answer", name);
        Assert.Equal(("a1", "2", "t1"), (args!["id"], args["pick"], args["token"]));
        Assert.False(args.ContainsKey("yes"));
    }

    [Theory]
    [InlineData("""{"id":1,"type":"approvals-answer","approval":"a1","pick":-1,"token":"t"}""")]
    [InlineData("""{"id":1,"type":"approvals-answer","approval":"a1","pick":"1","token":"t"}""")]
    [InlineData("""{"id":1,"type":"approvals-answer","approval":"a1","pick":1.5,"token":"t"}""")]
    [InlineData("""{"id":1,"type":"approvals-answer","approval":"a1","pick":0,"yes":true,"token":"t"}""")]
    [InlineData("""{"id":1,"type":"approvals-answer","approval":"a1","token":"t"}""")]
    public async Task Answer_BadPick_NotSent(string json)
    {
        var r = await Ask(json);
        Assert.False(r.GetProperty("ok").GetBoolean());
        Assert.Equal("bad-request", r.GetProperty("error").GetString());
        Assert.Empty(_engine.Calls);
    }

    [Theory]
    [InlineData("""{"id":1,"type":"approvals-answer","yes":true,"token":"t"}""")]
    [InlineData("""{"id":1,"type":"approvals-answer","approval":"a1","yes":"true","token":"t"}""")]
    [InlineData("""{"id":1,"type":"approvals-answer","approval":"a1","yes":true}""")]
    public async Task Answer_BadRequest_NotSent(string json)
    {
        var r = await Ask(json);
        Assert.False(r.GetProperty("ok").GetBoolean());
        Assert.Equal("bad-request", r.GetProperty("error").GetString());
        Assert.Empty(_engine.Calls);
    }

    private sealed class Engine : IEngineLink
    {
        public bool Running { get; set; } = true;
        public string List = """{"pending":[],"recent":[],"count":0}""";
        public string? Why;
        public readonly List<(string Name, Dictionary<string, string>? Args)> Calls = [];
        public Task<bool> ReloadAsync(bool askHello = false) => Task.FromResult(true);
        public Task<(bool Ok, string? Reason)> TryShortcutAsync(string value) => Task.FromResult((true, (string?)null));
        public Task<CityResult> FindCityAsync(string text) => Task.FromResult(new CityResult(null, null));
        public Task<bool> ClearClipboardAsync() => Task.FromResult(true);
        public Task<EraseOutcome?> EraseAllAsync() => Task.FromResult<EraseOutcome?>(new EraseOutcome([], true));
        public Task<IReadOnlyDictionary<string, string>?> CommandAsync(string name, Dictionary<string, string>? args)
        {
            if (!Running) return Task.FromResult<IReadOnlyDictionary<string, string>?>(null);
            Calls.Add((name, args));
            IReadOnlyDictionary<string, string> r = name == "approvals-list"
                ? new Dictionary<string, string> { ["json64"] = Convert.ToBase64String(Encoding.UTF8.GetBytes(List)) }
                : Why is null ? new Dictionary<string, string> { ["ok"] = "true" } : new Dictionary<string, string> { ["ok"] = "false", ["why"] = Why };
            return Task.FromResult<IReadOnlyDictionary<string, string>?>(r);
        }
    }

    private sealed class NoLocator : ILocator
    {
        public Task<(double Lat, double Lon)?> LocateAsync() => Task.FromResult<(double Lat, double Lon)?>(null);
    }
}
