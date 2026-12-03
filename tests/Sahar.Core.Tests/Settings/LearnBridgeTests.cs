using System.Text.Json;
using Sahar.Core.Mind.Learn;
using Sahar.Core.Mind.Learn.Readers;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Settings;

/// <summary>0.28 «مهاراتي» (spec §4.3, owner 30/11): the page shows her skills and sources, gives her a link or a file, deletes
/// a source, asks again, and forgets a skill. A file's path never reaches the page.</summary>
public sealed class LearnBridgeTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-learnbridge-").FullName;
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 10, 0, 0, TimeSpan.FromHours(3));
    private readonly List<string> _poked = [];
    private string? _pick;
    private string Learn => Path.Combine(_dir, "learn");

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private Library Lib() => Library.Open(Learn, KeyWrap.Default);
    private SkillStore Skills() => SkillStore.Open(Learn, KeyWrap.Default, () => Now, null);

    private Dictionary<string, MindBridges.Handler> Table()
    {
        var t = new Dictionary<string, MindBridges.Handler>(StringComparer.Ordinal);
        new LearnBridge(Learn, () => Task.FromResult(_pick), c => { _poked.Add(c); return Task.CompletedTask; }, () => Now) { DeleteAgain = TimeSpan.Zero }.Register(t);
        return t;
    }

    private async Task<(bool Ok, JsonElement Body)> Ask(string type, string json = "{}")
    {
        var reply = await Table()[type](JsonDocument.Parse(json).RootElement.Clone());
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms)) { w.WriteStartObject(); reply.Body(w); w.WriteEndObject(); }
        return (reply.Ok, JsonDocument.Parse(ms.ToArray()).RootElement.Clone());
    }

    private static string Error(JsonElement b) => b.GetProperty("error").GetString()!;

    [Fact]
    public async Task Learn_ShowsSkillsAndSources_NeverAPath()
    {
        var lib = Lib();
        var s = Source.New(SourceKind.Pdf, "كتاب.pdf", @"C:\Users\x\كتاب.pdf", his: true, Now);
        Assert.True(lib.Add(s));
        Assert.True(lib.SetPieces(s.Id, [new Piece("أ", null), new Piece("ب", null)]));
        Assert.True(lib.SetNote(s.Id, 0, "ملاحظة", null));
        Assert.True(lib.Update(s.Id, x => x with { State = SourceState.Failed, Problem = ReadCode.Scanned, Summary = "سطر" }));
        var sk = Skill.Start("القصيدة العربية", "شرح", SkillOrigin.Source, [], [], his: true) with { Stage = SkillStage.Understood, QuizScore = 5, Works = ["زبط"], Fails = ["ما زبط"], FailsInARow = 3 };
        Assert.True(Skills().Save(sk));

        var (ok, b) = await Ask("mind-learn");
        Assert.True(ok);
        var src = b.GetProperty("sources")[0];
        Assert.Equal("كتاب.pdf", src.GetProperty("label").GetString());
        Assert.Equal("pdf", src.GetProperty("kind").GetString());
        Assert.True(src.GetProperty("his").GetBoolean());
        Assert.Equal(1, src.GetProperty("done").GetInt32());
        Assert.Equal(2, src.GetProperty("total").GetInt32());
        Assert.Equal("failed", src.GetProperty("state").GetString());
        Assert.Equal("scanned", src.GetProperty("problem").GetString());
        Assert.Equal("سطر", src.GetProperty("summary").GetString());
        var skill = b.GetProperty("skills")[0];
        Assert.Equal("understood", skill.GetProperty("stage").GetString());
        Assert.Equal(5, skill.GetProperty("quiz").GetInt32());
        Assert.True(skill.GetProperty("help").GetBoolean());
        Assert.Equal("زبط", skill.GetProperty("works")[0].GetString());
        Assert.DoesNotContain("Users", b.GetRawText());
        Assert.DoesNotContain("ref", b.GetRawText());
    }

    [Fact]
    public async Task Learn_AddsALink_OnceAndOnlyHttps()
    {
        Assert.True((await Ask("mind-learn-link", """{"link":" https://example.com/a "}""")).Ok);
        Assert.Equal("already", Error((await Ask("mind-learn-link", """{"link":"https://example.com/a"}""")).Body));
        Assert.Equal("bad-link", Error((await Ask("mind-learn-link", """{"link":"file:///c:/x"}""")).Body));
        Assert.Equal("bad-link", Error((await Ask("mind-learn-link", """{"link":"مرحبا"}""")).Body));
        var s = Assert.Single(Lib().All());
        Assert.Equal(("example.com", "https://example.com/a", false, SourceState.Queued), (s.Label, s.Ref, s.His, s.State));
        Assert.Equal(["learn-poke"], _poked);
    }

    [Fact]
    public async Task Learn_AddsAFile_FromHisPicker()
    {
        Assert.Equal("cancelled", Error((await Ask("mind-learn-file")).Body));
        _pick = Path.Combine(_dir, "برنامج.exe");
        Assert.Equal("kind", Error((await Ask("mind-learn-file")).Body));
        _pick = Path.Combine(_dir, "ملاحظاتي.pdf");
        var (ok, b) = await Ask("mind-learn-file");
        Assert.True(ok);
        Assert.Equal("{}", b.GetRawText());
        Assert.Equal("already", Error((await Ask("mind-learn-file")).Body));
        var s = Assert.Single(Lib().All());
        Assert.Equal(("ملاحظاتي.pdf", _pick, true, "pdf"), (s.Label, s.Ref, s.His, s.Kind));
        Assert.Equal(["learn-poke"], _poked);
    }

    [Fact]
    public async Task Learn_AFailedLink_IsAskedAgain()
    {
        await Ask("mind-learn-link", """{"link":"https://example.com/a"}""");
        var id = Lib().All()[0].Id;
        Assert.Equal("not-failed", Error((await Ask("mind-learn-retry", $$"""{"source":"{{id}}"}""")).Body));
        Lib().Update(id, s => s with { State = SourceState.Failed, Problem = "unreachable" });
        Assert.True((await Ask("mind-learn-retry", $$"""{"source":"{{id}}"}""")).Ok);
        Assert.Equal((SourceState.Queued, (string?)null), (Lib().Find(id)!.State, Lib().Find(id)!.Problem));
        Lib().Update(id, s => s with { State = SourceState.Failed });
        Assert.True((await Ask("mind-learn-link", """{"link":"https://example.com/a"}""")).Ok);   // giving it again is asking again
        Assert.Equal(SourceState.Queued, Lib().Find(id)!.State);
        Assert.Equal("not-found", Error((await Ask("mind-learn-retry", """{"source":"../x"}""")).Body));
    }

    [Fact]
    public async Task Learn_DeletesASource_AndForgetsASkill()
    {
        await Ask("mind-learn-link", """{"link":"https://example.com/a"}""");
        var id = Lib().All()[0].Id;
        Assert.True((await Ask("mind-learn-delete", $$"""{"source":"{{id}}"}""")).Ok);
        Assert.Empty(Lib().All());
        Assert.Equal("not-found", Error((await Ask("mind-learn-delete", $$"""{"source":"{{id}}"}""")).Body));

        var sk = Skill.Start("القصيدة", "", SkillOrigin.Taught, [], [], his: false);
        Skills().Save(sk);
        Assert.True((await Ask("mind-learn-forget", $$"""{"skill":"{{sk.Slug}}"}""")).Ok);
        Assert.Empty(Skills().All());
        Assert.Equal("not-found", Error((await Ask("mind-learn-forget", """{"skill":"..\\x"}""")).Body));
    }

    /// <summary>Her Mind was writing a piece at that moment and put the source back: it is deleted once more.</summary>
    [Fact]
    public async Task Learn_DeleteWins_OverAPieceBeingWritten()
    {
        await Ask("mind-learn-link", """{"link":"https://example.com/a"}""");
        var s = Lib().All()[0];
        bool back = false;
        var t = new Dictionary<string, MindBridges.Handler>(StringComparer.Ordinal);
        new LearnBridge(Learn, () => Task.FromResult<string?>(null), _ => { if (!back) { back = true; Lib().Add(s); } return Task.CompletedTask; }, () => Now) { DeleteAgain = TimeSpan.Zero }.Register(t);
        var r = await t["mind-learn-delete"](JsonDocument.Parse($$"""{"source":"{{s.Id}}"}""").RootElement.Clone());
        Assert.True(r.Ok);
        Assert.True(back);
        Assert.Empty(Lib().All());
    }

    /// <summary>Review I6: she wrote the notes of a source that had just gone: they go too.</summary>
    [Fact]
    public async Task Learn_Delete_LeavesNoNotesBehind()
    {
        await Ask("mind-learn-link", """{"link":"https://example.com/a"}""");
        var s = Lib().All()[0];
        var box = new SecretBox(Learn, KeyWrap.Default);
        var t = new Dictionary<string, MindBridges.Handler>(StringComparer.Ordinal);
        new LearnBridge(Learn, () => Task.FromResult<string?>(null), _ => { box.Write("lib-" + s.Id + "-notes", [1]); return Task.CompletedTask; }, () => Now) { DeleteAgain = TimeSpan.Zero }.Register(t);
        Assert.True((await t["mind-learn-delete"](JsonDocument.Parse($$"""{"source":"{{s.Id}}"}""").RootElement.Clone())).Ok);
        Assert.DoesNotContain(box.Names(), n => n.Contains(s.Id));
    }

    [Fact]
    public async Task Learn_ShowsHowFarSheRead()
    {
        await Ask("mind-learn-link", """{"link":"https://example.com/a"}""");
        var s = Lib().All()[0];
        Lib().SetReadSoFar(s.Id, new ReadParts(4, ["أول"]));
        var one = (await Ask("mind-learn")).Body.GetProperty("sources")[0];
        Assert.Equal((1, 4), (one.GetProperty("read").GetInt32(), one.GetProperty("readTotal").GetInt32()));
    }

    [Fact]
    public void Learn_IsInTheTable() =>
        Assert.Contains("mind-learn", MindBridges.Table(new MindBridgeContext(Path.Combine(_dir, "settings.json"), null!, () => Now)).Keys);
}
