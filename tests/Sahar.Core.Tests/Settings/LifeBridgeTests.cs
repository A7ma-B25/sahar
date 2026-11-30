using System.Text.Json;
using Sahar.Core.Mind.Life;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Settings;

/// <summary>0.26 «دفتري»: the page reads her diary straight from its box — days, one day, today's thinking minutes. It
/// can never change a word of it (no edit or delete request exists).</summary>
public sealed class LifeBridgeTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-lifebridge-").FullName;
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.FromHours(3));
    private string Life => Path.Combine(_dir, "life");
    private string SettingsPath => Path.Combine(_dir, "settings.json");

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private Dictionary<string, MindBridges.Handler> Table()
    {
        var t = new Dictionary<string, MindBridges.Handler>(StringComparer.Ordinal);
        new LifeBridge(Life, new MindBridgeContext(SettingsPath, null!, () => Now)).Register(t);
        return t;
    }

    private async Task<(bool Ok, JsonElement Body)> Ask(string type, string json = "{}")
    {
        var reply = await Table()[type](JsonDocument.Parse(json).RootElement.Clone());
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms)) { w.WriteStartObject(); reply.Body(w); w.WriteEndObject(); }
        return (reply.Ok, JsonDocument.Parse(ms.ToArray()).RootElement.Clone());
    }

    private void Fill()
    {
        var j = JournalStore.Open(Life, KeyWrap.Default);
        j.Write(new DateOnly(2026, 12, 9), new JournalOut("سطر أول\n\nسطر تاني", "ملخّص", []), Now.AddDays(-2), false);
        j.Write(new DateOnly(2026, 12, 10), new JournalOut("صفحة امبارح", "", []), Now.AddHours(-1), true);
        j.AddNote(new DateOnly(2026, 12, 10), Now.AddHours(-20), "ملاحظة");
        j.AddNote(new DateOnly(2026, 12, 11), Now, "الصبح");
        j.AddUsed(new DateOnly(2026, 12, 11), 420);
    }

    [Fact]
    public async Task LifeBridge_DaysAndDay()
    {
        Fill();
        var (ok, days) = await Ask("mind-journal-days");
        Assert.True(ok);
        var list = days.GetProperty("days").EnumerateArray().ToList();
        Assert.Equal(["2026-12-09", "2026-12-10", "2026-12-11"], list.Select(d => d.GetProperty("day").GetString()));
        Assert.True(list[0].GetProperty("entry").GetBoolean());
        Assert.False(list[2].GetProperty("entry").GetBoolean());
        Assert.Equal(1, list[1].GetProperty("notes").GetInt32());
        Assert.True(list[1].GetProperty("catchUp").GetBoolean());

        var (ok2, day) = await Ask("mind-journal-day", """{"day":"2026-12-10"}""");
        Assert.True(ok2);
        Assert.Equal("2026-12-10", day.GetProperty("day").GetString());
        Assert.Equal("صفحة امبارح", day.GetProperty("entry").GetString());
        Assert.True(day.GetProperty("catchUp").GetBoolean());
        Assert.Equal(JsonValueKind.String, day.GetProperty("writtenAt").ValueKind);
        Assert.Equal("ملاحظة", day.GetProperty("notes")[0].GetProperty("text").GetString());
        Assert.Equal(JsonValueKind.Null, day.GetProperty("opening").ValueKind);
        Assert.DoesNotContain("summary", day.GetRawText());   // the page shows her page and notes, not the review

        var (ok3, life) = await Ask("mind-life");
        Assert.True(ok3);
        Assert.Equal(420, life.GetProperty("usedSeconds").GetInt32());
        Assert.Equal(20, life.GetProperty("limitMinutes").GetInt32());
        Assert.Equal(0, life.GetProperty("changes").GetArrayLength());
    }

    [Fact]
    public async Task LifeBridge_UnknownDay_NotFound()
    {
        Fill();
        var (ok, body) = await Ask("mind-journal-day", """{"day":"2026-01-01"}""");
        Assert.False(ok);
        Assert.Equal("not-found", body.GetProperty("error").GetString());
        var (ok2, bad) = await Ask("mind-journal-day", """{"day":"../../x"}""");
        Assert.False(ok2);
        Assert.Equal("bad-request", bad.GetProperty("error").GetString());
    }

    [Fact]
    public async Task LifeBridge_EmptyDiary_AndNoWriteRequests()
    {
        var (ok, days) = await Ask("mind-journal-days");
        Assert.True(ok);
        Assert.Equal(0, days.GetProperty("days").GetArrayLength());
        Assert.All(Table().Keys, k => Assert.DoesNotMatch("(?i)edit|delete|remove|clear|write|set", k));
        Assert.Contains("mind-life", MindBridges.Table(new MindBridgeContext(SettingsPath, null!, () => Now)).Keys);
    }
}
