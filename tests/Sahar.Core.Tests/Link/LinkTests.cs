using System.Text.Json;
using Sahar.Core.Imaging;
using Sahar.Core.Link;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Link;

/// <summary>0.21 «باب Claude» (spec §3, §4, §6, §7): the closed allow-list, the levels and their 2-hour fall-back, the
/// pages, the arguments, the copied JSON, the log line, the wire and the PNG of her windows.</summary>
public sealed class LinkTests
{
    private static JsonElement J(string s) => JsonDocument.Parse(s).RootElement.Clone();
    private static readonly DateTimeOffset Now = new(2026, 11, 29, 12, 0, 0, TimeSpan.FromHours(3));

    [Fact]
    public void Catalog_IsExactlyTheSpecList()
    {
        Assert.Equal(["sahar_status", "sahar_perf", "sahar_logs", "sahar_screenshot", "sahar_windows", "sahar_heart", "sahar_jobs"],   // 0.27: + sahar_jobs
            LinkCatalog.Tools.Where(t => t.Kind == LinkKind.Read).Select(t => t.Name));
        Assert.Equal(["sahar_chat", "sahar_chat_wait", "sahar_open", "sahar_menu", "sahar_motion", "sahar_expression", "sahar_tool_check", "sahar_show", "sahar_hide"],
            LinkCatalog.Tools.Where(t => t.Kind == LinkKind.Try).Select(t => t.Name));
        foreach (var t in LinkCatalog.Tools)
        {
            using var schema = JsonDocument.Parse(t.Schema);
            Assert.Equal("object", schema.RootElement.GetProperty("type").GetString());
            Assert.False(schema.RootElement.GetProperty("additionalProperties").GetBoolean());
        }
    }

    // Spec §4 «never, at any level»: no command exists — every such name is unknown, at every level.
    [Theory]
    [InlineData("sahar_keys")] [InlineData("sahar_key")] [InlineData("sahar_secrets")] [InlineData("sahar_set_key")]
    [InlineData("sahar_settings")] [InlineData("sahar_set")] [InlineData("settings-reload")] [InlineData("set")]
    [InlineData("sahar_mcp_add")] [InlineData("sahar_mcp_remove")] [InlineData("sahar_mcp_approve")] [InlineData("sahar_grant")]
    [InlineData("mind-tools")] [InlineData("sahar_local_only")] [InlineData("sahar_update")] [InlineData("update-answer")]
    [InlineData("sahar_install")] [InlineData("sahar_uninstall")] [InlineData("sahar_level")] [InlineData("sahar_door")]
    [InlineData("sahar_link_level")] [InlineData("link-level")] [InlineData("sahar_delete")] [InlineData("erase-all")]
    [InlineData("sahar_memory")] [InlineData("sahar_about")] [InlineData("sahar_you")] [InlineData("sahar_conversations")]
    [InlineData("sahar_chats")] [InlineData("sahar_files")] [InlineData("sahar_read_file")] [InlineData("sahar_shell")]
    [InlineData("sahar_exec")] [InlineData("sahar_run")] [InlineData("sahar_process")] [InlineData("quit")] [InlineData("chat-type")]
    [InlineData("SAHAR_STATUS")] [InlineData("sahar_status ")] [InlineData("")] [InlineData(null)]
    public void NeverList_HasNoCommand(string? name)
    {
        Assert.Null(LinkCatalog.Find(name));
        foreach (var level in Enum.GetValues<LinkLevel>()) Assert.Equal(LinkVerdict.Unknown, LinkGate.Check(name, level));
    }

    [Fact]
    public void Gate_PerLevel()
    {
        foreach (var t in LinkCatalog.Tools)
        {
            Assert.Equal(LinkVerdict.Closed, LinkGate.Check(t.Name, LinkLevel.Off));
            Assert.Equal(t.Kind == LinkKind.Read ? LinkVerdict.Ok : LinkVerdict.NeedsTry, LinkGate.Check(t.Name, LinkLevel.See));
            Assert.Equal(LinkVerdict.Ok, LinkGate.Check(t.Name, LinkLevel.Try));
        }
    }

    [Fact]
    public void Try_FallsBackToSee_AfterTwoHours()
    {
        var s = LinkLevels.Choose(new SaharSettings(), LinkLevel.Try, Now);
        Assert.Equal(Now.AddHours(2), s.LinkTryUntil);
        Assert.Equal(LinkLevel.Try, LinkLevels.Effective(s, Now.AddMinutes(119)));
        Assert.Equal(LinkLevel.See, LinkLevels.Effective(s, Now.AddHours(2)));
        Assert.Null(LinkLevels.FallBack(s, Now.AddMinutes(119)));
        var back = LinkLevels.FallBack(s, Now.AddHours(2).AddSeconds(1))!;
        Assert.Equal((LinkLevel.See, (DateTimeOffset?)null), (back.LinkLevel, back.LinkTryUntil));
        Assert.Equal(LinkLevel.See, LinkLevels.Effective(new SaharSettings { LinkLevel = LinkLevel.Try }, Now));   // no deadline: see
        Assert.Null(LinkLevels.Choose(s, LinkLevel.See, Now).LinkTryUntil);
        Assert.Equal(LinkLevel.Off, new SaharSettings().LinkLevel);   // the door starts closed
    }

    [Fact]
    public void Level_IsNotASettingsKey_NorHerSettingTool()
    {
        foreach (var key in new[] { "linkLevel", "linkTryUntil" })
        {
            Assert.DoesNotContain(key, SettingsPatch.Keys);
            var s = SettingsPatch.Apply(new SaharSettings(), key, J("\"Try\""), out var error);
            Assert.Equal(SettingsPatch.BadKey, error);
            Assert.Equal(LinkLevel.Off, s.LinkLevel);
            Assert.DoesNotContain(key, ToolCatalog.SettingsA.Concat(ToolCatalog.SettingsB));
        }
    }

    [Fact]
    public void Pages_AllButThePersonalOnes()
    {
        Assert.Contains("claude", SettingsBridge.Pages);
        Assert.DoesNotContain("you", LinkPages.Allowed);
        Assert.DoesNotContain("today", LinkPages.Allowed);
        Assert.False(LinkPages.IsAllowed("tools"));   // 0.21 review I6: his servers, grants and the action log
        Assert.True(LinkPages.IsAllowed("general"));
        Assert.False(LinkPages.IsAllowed("you"));
        Assert.False(LinkPages.IsAllowed("../you"));
        Assert.Equal(SettingsBridge.Pages.Count - LinkPages.Private.Count, LinkPages.Allowed.Count);   // every private name is a real page. Private: 2أ: «المقر»; 2ب: «الصندوق»; 0.31: «استقلاليتي» (her words to him); 0.26: «دفتري» is private too; 0.27: «شغلي» (his questions); 0.28: «مهاراتي» (his files' names)
    }

    [Theory]
    [InlineData("sahar_logs", """{"source":"engine","lines":300}""", true)]
    [InlineData("sahar_logs", """{"source":"engine","lines":301}""", false)]
    [InlineData("sahar_logs", """{"source":"C:\\Windows"}""", false)]
    [InlineData("sahar_screenshot", """{"surface":"desktop"}""", false)]
    [InlineData("sahar_screenshot", """{"surface":"chat"}""", true)]
    [InlineData("sahar_chat", """{"text":"أهلين"}""", true)]
    [InlineData("sahar_chat", """{"text":"   "}""", false)]
    [InlineData("sahar_chat_wait", """{"seconds":121}""", false)]
    [InlineData("sahar_chat_wait", """{}""", true)]
    [InlineData("sahar_open", """{"page":"today"}""", false)]
    [InlineData("sahar_open", """{"page":"claude"}""", true)]
    [InlineData("sahar_motion", """{"name":"Dance"}""", true)]
    [InlineData("sahar_motion", """{"name":"..\\x"}""", false)]
    [InlineData("sahar_tool_check", """{"kind":"video"}""", false)]
    [InlineData("sahar_status", """[1]""", false)]
    public void Args_AreCheckedInCore(string tool, string args, bool ok) => Assert.Equal(ok, LinkArgs.Check(tool, J(args)) is null);

    [Fact]
    public void Args_ChatAt500()
    {
        Assert.Null(LinkArgs.Check("sahar_chat", J(JsonSerializer.Serialize(new Dictionary<string, string> { ["text"] = new string('a', 500) }))));
        Assert.NotNull(LinkArgs.Check("sahar_chat", J(JsonSerializer.Serialize(new Dictionary<string, string> { ["text"] = new string('a', 501) }))));
    }

    [Fact]
    public void Config_IsTheJsonBlockWithHisPath()
    {
        var json = LinkConfig.Json(@"C:\Users\سامر\AppData\Local\Programs\Sahar\Sahar.Link.exe");
        using var doc = JsonDocument.Parse(json);
        Assert.Equal(@"C:\Users\سامر\AppData\Local\Programs\Sahar\Sahar.Link.exe",
            doc.RootElement.GetProperty("mcpServers").GetProperty("sahar").GetProperty("command").GetString());
        Assert.Contains(@"C:\\Users\\سامر\\AppData", json);   // backslashes escaped, his folder name readable
        Assert.Single(doc.RootElement.EnumerateObject());
    }

    [Fact]
    public void LogLine_HasNoArguments()
    {
        Assert.Equal("link: sahar_chat ok 12ms", LinkLog.Line("sahar_chat", "ok", 12));
        Assert.Equal("link: sahar_open refused 3ms", LinkLog.Line("sahar_open", "refused", 3));
        Assert.Equal("link: unknown refused 0ms", LinkLog.Line("rm -rf C:\\ SECRET", "refused", 0));
        Assert.Equal("link: sahar_logs error 5ms", LinkLog.Line("sahar_logs", "C:\\path\\file.txt", 5));
    }

    [Fact]
    public void Wire_RoundTripsAndRefusesJunk()
    {
        var line = LinkWire.Encode(new LinkRequest(3, "sahar_chat", J("""{"text":"أهلين"}""")));
        Assert.Contains("أهلين", line);
        var r = LinkWire.DecodeRequest(line)!;
        Assert.Equal((3, "sahar_chat", "أهلين"), (r.Id, r.Tool, r.Args!.Value.GetProperty("text").GetString()));
        Assert.Null(LinkWire.DecodeRequest("not json"));
        Assert.Null(LinkWire.DecodeRequest("""{"id":1}"""));
        Assert.Null(LinkWire.DecodeRequest(new string('x', LinkPipe.RequestMax + 1)));
        var reply = LinkWire.DecodeReply(LinkWire.Encode(new LinkReply(3, false, LinkWords.Closed, Code: "closed")))!;
        Assert.Equal((false, "closed", LinkWords.Closed), (reply.Ok, reply.Code, reply.Text));
        Assert.Equal("sahar-link-S-1-5-21-1", LinkPipe.Name("S-1-5-21-1"));
    }

    [Fact]
    public void Png_FromBgra_IsAValidImage()
    {
        var bgra = new byte[3 * 2 * 4];
        for (int i = 0; i < bgra.Length; i += 4) { bgra[i] = 255; bgra[i + 3] = 255; }   // blue, opaque
        var png = Png.FromBgra(3, 2, bgra);
        Assert.Equal((3, 2), Png.Size(png));
        Assert.Equal([0x49, 0x45, 0x4E, 0x44], png[^8..^4]);   // IEND last
        Assert.Null(Png.Size([1, 2, 3]));
        Assert.Throws<ArgumentException>(() => Png.FromBgra(3, 2, new byte[4]));
    }
}
