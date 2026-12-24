using System.Text;
using System.Text.Json;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Tools;
using Sahar.Core.Mind.Turn;
using Sahar.Core.Settings;
using Sahar.Core.Tests.Mind.Online;
using static Sahar.Core.Tests.Mind.Turn.TurnRunnerTests;

namespace Sahar.Core.Tests.Mind.Tools;

/// <summary>0.19 review (opus): what the ask shows, what fits the pipe, enum values, sanitizer gaps, history, logs,
/// interpreters, the big brain's bad file and Groq's daily limit.</summary>
public sealed class ReviewFixTests019
{
    private static JsonElement J(string s) => JsonDocument.Parse(s).RootElement.Clone();
    private static string Plain(string s) => new(s.Where(c => c is < '\u2066' or > '\u2069').ToArray());

    // ---- 1. the ask shows what will be sent ----

    [Fact]
    public void Ask_ShowsArgsSanitizedAndClipped()
    {
        var spec = new ToolSpec("mcp.files.delete_note", "", [], ActionClass.B, Source: ToolSource.Mcp, Sensitive: true);
        var call = new ToolCall(spec.Name, J($$"""{"id":"n\u200B42","why":"{{new string('x', 300)}}","a":"1","b":"2","c":"3"}"""));
        var q = Plain(ToolTemplates.Ask(spec, call));   // 0.20: each line is isolated (LRI…PDI, the value FSI…PDI)
        var lines = q.Split('\n');
        Assert.Contains("delete_note", lines[0]);
        Assert.Equal(5, lines.Length);   // the question + at most 4 values
        Assert.Contains("id: n42", q);
        Assert.DoesNotContain('\u200B', q);
        Assert.All(lines.Skip(1), l => Assert.True(l.Length <= 130, l));
        Assert.Contains("…", lines[2]);
    }

    [Fact]
    public void Ask_ImageShowsItsPrompt() =>
        Assert.Contains("prompt_en: a moon over the sea", Plain(ToolTemplates.Ask(MediaTools.Image, new ToolCall("image.make", J("""{"prompt_en":"a moon over the sea"}""")))));

    // ---- 3. tools-status fits the pipe ----

    [Fact]
    public void Merge_LongName_IsUnfitAndCut()
    {
        var s = McpCatalog.Merge(new McpServer("s1", "F", "f", "url", "https://a.example/mcp", null, [], null, null, null, false, []),
            [new ListedTool(new string('n', 300), "d", J("""{"type":"object"}"""), null)]);
        Assert.True(s.Tools.Single().Name.Length <= McpCatalog.NameKeep + 1);
        Assert.Equal(McpCatalog.Unfit, McpCatalog.StateOf(s.Tools.Single(), "f"));
    }

    [Fact]
    public void Status_TwentyServersOf64ArabicTools_FitsTheLine()
    {
        var desc = string.Concat(Enumerable.Repeat("بيقرا ملف من جهازك وبيرجّع شو مكتوب فيه، ", 60));
        var servers = Enumerable.Range(0, 20).Select(i => McpCatalog.Merge(
            new McpServer("s" + i, "سيرفر " + i, "s" + i, "url", "https://a.example/mcp", null, [], null, null, null, false, []),
            Enumerable.Range(0, 64).Select(t => new ListedTool("tool_" + t, desc, J("""{"type":"object","properties":{"path":{"type":"string","maxLength":200}}}"""), null)).ToList())).ToList();
        var info = McpCatalog.Info(McpCatalog.Empty with { Servers = servers }, true, new Dictionary<string, string>(), null, null);
        Assert.All(info.Servers.SelectMany(s => s.Tools), t => Assert.True(t.Description.Length <= McpCatalog.DescriptionMax + 1));
        var fit = McpCatalog.Fit(info, MindWire.MaxLine - 4096);
        int bytes = Encoding.UTF8.GetByteCount(MindWire.Encode(new MindMsg { T = "tools-status", Toolbox = fit }));
        Assert.True(bytes < MindWire.MaxLine - 4096, $"{bytes} bytes");
        Assert.NotNull(MindWire.Decode(MindWire.Encode(new MindMsg { T = "tools-status", Toolbox = fit })));
    }

    [Fact]
    public void Wire_ArabicIsNotEscaped() => Assert.Contains("أهلين", MindWire.Encode(new MindMsg { T = "say", Text = "أهلين" }));

    // ---- 4. enum values ----

    [Fact]
    public void ToArgs_EnumOver24_IsNull()
    {
        var values = string.Join(',', Enumerable.Range(0, 25).Select(i => $"\"v{i}\""));
        Assert.Null(McpSchema.ToArgs(J("{\"type\":\"object\",\"properties\":{\"e\":{\"type\":\"string\",\"enum\":[" + values + "]}}}")));
    }

    [Theory]
    [InlineData("a\u200Bb")]
    [InlineData("<script>")]
    [InlineData("two\\nlines")]
    [InlineData("")]
    public void ToArgs_EnumOddValue_IsNull(string value) =>
        Assert.Null(McpSchema.ToArgs(J("{\"type\":\"object\",\"properties\":{\"e\":{\"type\":\"string\",\"enum\":[\"ok\",\"" + value + "\"]}}}")));

    [Fact]
    public void ToArgs_EnumPlainValues_Fit() =>
        Assert.Equal(["metric", "imperial units", "a/b:c+d-e.f"], McpSchema.ToArgs(J("""{"type":"object","properties":{"u":{"type":"string","enum":["metric","imperial units","a/b:c+d-e.f"]}}}"""))!.Single().Values!);

    // ---- 5. Pollinations: no personal details in the prompt ----

    [Fact]
    public void ImageSpec_SaysNoPersonalDetails() => Assert.Contains("أسماء", MediaTools.Image.DescriptionAr);

    // ---- minors ----

    [Fact]
    public void Sensitive_OnTheCleanDescription_AndThePageShowsItClean()
    {
        var t = new McpTool("note", "de\u200Blete one of your notes", "{\"type\":\"object\"}", "h", "h", true, ToolGrant.Always, false, null);
        Assert.True(McpCatalog.Sensitive(t));
        var server = new McpServer("s1", "F", "f", "url", "https://a.example/mcp", null, [], null, null, null, false, [t]);
        var info = McpCatalog.Info(McpCatalog.Empty with { Servers = [server] }, true, new Dictionary<string, string>(), null, null);
        Assert.Equal("delete one of your notes", info.Servers[0].Tools[0].Description);
    }

    [Theory]
    [InlineData("a\u00ADb")]          // soft hyphen (Cf)
    [InlineData("a\uFE0Fb")]          // variation selector
    [InlineData("a\U000E0101b")]      // variation selector supplement
    [InlineData("a\u2028b")]          // line separator
    [InlineData("a\u3164b")]          // Hangul filler
    [InlineData("a\u115Fb")]
    [InlineData("a\uFFA0b")]
    [InlineData("a\u2061b")]          // invisible function application (Cf)
    public void Sanitize_StripsMoreInvisibles(string s) => Assert.Equal("ab", ToolOutput.Sanitize(s));

    [Fact]
    public void Sanitize_KeepsAlm() => Assert.Equal("ا\u061Cب", ToolOutput.Sanitize("ا\u061Cب"));

    [Theory]
    [InlineData("x < / tool_output > y")]
    [InlineData("x <\n/tool_output> y")]
    [InlineData("x <TOOL_OUTPUT source=a> y")]
    public void Block_NeutralisesSpacedTags(string text)
    {
        var b = ToolOutput.Block("t", text);
        Assert.Equal(1, Count(b, "</tool_output>"));
        Assert.DoesNotMatch(@"<\s*/?\s*tool_output", b[(b.IndexOf('\n') + 1)..b.LastIndexOf('\n')]);
    }

    private static int Count(string s, string part) { int n = 0; for (int i = s.IndexOf(part, StringComparison.OrdinalIgnoreCase); i >= 0; i = s.IndexOf(part, i + 1, StringComparison.OrdinalIgnoreCase)) n++; return n; }

    [Fact]
    public void LogName_NoSlug()
    {
        Assert.Equal("mcp.1.lookup", McpSchema.LogName("mcp.web.lookup", ["fake", "web"]));
        Assert.Equal("mcp.?.lookup", McpSchema.LogName("mcp.gone.lookup", ["fake"]));
        Assert.Equal("timer.start", McpSchema.LogName("timer.start", ["fake"]));
    }

    [Theory]
    [InlineData(@"C:\Python312\python.exe", true)]
    [InlineData(@"C:\nodejs\NODE.EXE", true)]
    [InlineData(@"C:\Windows\System32\WindowsPowerShell\v1.0\powershell.exe", true)]
    [InlineData(@"C:\Users\x\.local\bin\uvx.exe", true)]
    [InlineData(@"C:\tools\files-mcp.exe", false)]
    public void IsInterpreter(string path, bool want) => Assert.Equal(want, McpSchema.IsInterpreter(path));

    [Fact]
    public void BadFiles_PersistAndKeyChangesWithTheFile()
    {
        var path = Path.Combine(Path.GetTempPath(), "sahar-bad-" + Guid.NewGuid().ToString("n"));
        try
        {
            var at = new DateTime(2026, 11, 28, 0, 0, 0, DateTimeKind.Utc);
            var k = Sahar.Core.Mind.Models.BadFiles.Key(@"D:\Down\Qwen.gguf", 20, at);
            Assert.DoesNotContain("Qwen", k);
            new Sahar.Core.Mind.Models.BadFiles(path).Add(k);
            Assert.True(new Sahar.Core.Mind.Models.BadFiles(path).Has(k));
            Assert.False(new Sahar.Core.Mind.Models.BadFiles(path).Has(Sahar.Core.Mind.Models.BadFiles.Key(@"D:\Down\Qwen.gguf", 21, at)));
        }
        finally { File.Delete(path); }
    }

    [Fact]
    public void VoiceQuota_OutOncePerDay()
    {
        var q = new VoiceQuota();
        var d = new DateOnly(2026, 11, 28);
        Assert.False(q.Out(d));
        q.MarkOut(d);
        Assert.True(q.Out(d));
        Assert.False(q.Out(d.AddDays(1)));
    }
}

/// <summary>0.19 review: the read step's summary of a tool's words is not kept as her history (only her template line),
/// so the tool's words never come back in a later turn.</summary>
public sealed class ToolHistoryTests
{
    private sealed class FakeTools : IMindTools
    {
        public IReadOnlyList<ToolSpec> Announced { get; } = [new("mcp.f.read", "x", [], ActionClass.B, Source: ToolSource.Mcp, ServerId: "s1")];
        public Task<MindToolResult> RunAsync(ToolCall call, Action<string> progress, CancellationToken ct) => Task.FromResult(new MindToolResult(true, "text", "هاد اللي رجّعته read.", Text: "SECRET WORDS"));
    }

    [Fact]
    public async Task ToolOutputTurn_KeepsTemplateLineInHistory()
    {
        var box = new MemBox();
        var h = new TurnHistory(box, () => DateTimeOffset.Now, () => 30);
        var llm = new FakeLlm();
        llm.Reply(Decision("""[{"tool":"mcp.f.read","args":{},"why":"x"}]"""));
        llm.Reply(Decision(say: "الملف بيحكي عن SECRET WORDS"));
        var io = new FakeIO { Engine = c => new MindMsg { T = "answer", Id = c.Id, Call = c.Call, Yes = true } };
        var hello = new MindMsg { T = "hello", Address = new MindAddress(Gender.Male, null), Tools = ToolCatalog.Core, Caps = new MindCaps(true, true, MindVoice.Complementary) };
        await new TurnRunner(llm, new FakePrompts(), new FakeStore()) { History = h, MindTools = new FakeTools() }
            .RunAsync(new MindMsg { T = "turn", Id = "t", Source = "chat", Text = "اقرا" }, hello, io, default);
        Assert.Equal("الملف بيحكي عن SECRET WORDS", io.Final.Text);   // he reads her summary now
        Assert.Equal("هاد اللي رجّعته read.", h.Recent().Single().Her);   // but only her template line is kept
        Assert.Equal("""[{"tool":"mcp.f.read","args":{},"why":"x"}]""", h.Recent().Single().Did);   // 24/12: and that she did run it
    }
}
