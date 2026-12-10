using System.Text.Json;
using Sahar.Core.Jobs;
using Sahar.Core.Teams;

namespace Sahar.Core.Tests.Teams;

/// <summary>2د spec §4.3 step 7 / §4.5: the RTL HTML report (no script, nothing fetched, web text stays text) and its files.</summary>
public sealed class TeamHtmlTests : IDisposable
{
    private const string Question = "شو أحسن لابتوب للدراسة بالجامعة؟";
    private static readonly DateTime At = new(2026, 12, 11, 10, 30, 0);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "sahar-teamhtml-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    private static TeamReport Report(string title = "عنوان القسم", string quote = "اقتباس حرفي طويل من الصفحة نفسها تماماً",
        string url = "https://www.example.com/a?b=1", string uncheckedUrl = "https://other.example/x") =>
        new([new TeamSentence("سطر الملخص", [1])],
            [new TeamSectionOut(2, title, "جملة ربط", [new TeamSentence("جملة القسم", [1])])],
            new TeamSentence("الخلاصة", []),
            ["ناقص شغلة"],
            [new TeamSourceOut(1, url, quote)],
            [new TeamUnchecked(uncheckedUrl, SourceCheck.NotFound)],
            true);

    [Fact]
    public void Html_RtlCspNoScriptNoNetwork()
    {
        var html = TeamHtml.Report(Report(), Question, At);
        Assert.Contains("<html lang=\"ar\" dir=\"rtl\">", html);
        Assert.Contains("<meta charset=\"utf-8\">", html);
        Assert.Contains("<meta http-equiv=\"Content-Security-Policy\" content=\"default-src 'none'; style-src 'unsafe-inline'\">", html);
        foreach (var bad in new[] { "<script", "src=", "<link", "url(" }) Assert.DoesNotContain(bad, html, StringComparison.OrdinalIgnoreCase);
        foreach (var h in new[] { "الملخص", "الخلاصة", "الناقص", "المصادر", "مصادر ما قدرت اتأكد منها" }) Assert.Contains(h, html);
        Assert.Contains("<a href=\"#s1\">[1]</a>", html);
        Assert.Contains("id=\"s1\"", html);
        Assert.Contains(Question, html);
        Assert.Contains(ReportMarkdown.Badge(SourceCheck.NotFound), html);
    }

    [Fact]
    public void Html_WebTextEscaped()
    {
        var html = TeamHtml.Report(Report(title: "<img src=x onerror=1>", quote: "<script>alert(1)</script> كلام طويل"), "<b>سؤال</b>", At);
        Assert.DoesNotContain("<img", html);
        Assert.DoesNotContain("<script", html);
        Assert.DoesNotContain("<b>سؤال", html);
        Assert.Contains("&lt;b&gt;سؤال", html);
        Assert.Contains("&lt;img src=x onerror=1&gt;", html);
        Assert.Contains("&lt;script&gt;", html);
    }

    [Fact]
    public void Html_LinkOnlyHttps()
    {
        var html = TeamHtml.Report(Report(url: "https://www.example.com/a?b=1&c=\"2\""), Question, At);
        Assert.Contains("<a href=\"https://www.example.com/a?b=1&amp;c=%222%22\" rel=\"noreferrer\">example.com</a>", html);

        foreach (var bad in new[] { "javascript:alert(1)", "http://example.com/a", "/local/file" })
        {
            var page = TeamHtml.Report(Report(url: bad, uncheckedUrl: bad), Question, At);
            Assert.DoesNotContain("href=\"" + bad, page);
            Assert.DoesNotContain("href=\"javascript", page, StringComparison.OrdinalIgnoreCase);
            Assert.Contains(System.Net.WebUtility.HtmlEncode(bad), page);
        }
    }

    [Fact]
    public void Files_NameIsDateTimeOnly_NeverOverwrites()
    {
        Assert.Equal("2026-12-11 1030.html", TeamHtml.FileName(At));
        var first = ReportFiles.Write(_root, TeamHtml.Folder, At, "<p>أول</p>", "research", "research");
        var second = ReportFiles.Write(_root, TeamHtml.Folder, At, "<p>تاني</p>", "research", "research");
        Assert.Equal("2026-12-11 1030.html", first);
        Assert.Equal("2026-12-11 1030 (2).html", second);
        Assert.Equal("<p>أول</p>", File.ReadAllText(Path.Combine(_root, TeamHtml.Folder, first!)));
        Assert.Equal("<p>تاني</p>", File.ReadAllText(Path.Combine(_root, TeamHtml.Folder, second!)));
        Assert.True(TeamHtml.SafeName(first) && TeamHtml.SafeName(second));
    }

    [Fact]
    public void Files_UnwritableRoot_Null()
    {
        var blocker = _root + "-file";   // the root is a file: the folder cannot be made
        File.WriteAllText(blocker, "x");
        try { Assert.Null(ReportFiles.Write(blocker, TeamHtml.Folder, At, "<p/>", "research", "research")); }
        finally { File.Delete(blocker); }
    }

    [Fact]
    public void Index_LineHasNoQuestion()
    {
        var html = TeamHtml.Report(Report(), Question, At);
        var name = ReportFiles.Write(_root, TeamHtml.Folder, At, html, "research", "research");
        Assert.Contains(Question, File.ReadAllText(Path.Combine(_root, TeamHtml.Folder, name!)));   // the question stays in the file

        var lines = File.ReadAllLines(Path.Combine(_root, ReportFiles.Index));
        var line = Assert.Single(lines);
        Assert.DoesNotContain("لابتوب", line);
        Assert.DoesNotContain(Question, System.Text.RegularExpressions.Regex.Unescape(line));
        using var doc = JsonDocument.Parse(line);
        Assert.Equal(["type", "date", "file", "dept"], doc.RootElement.EnumerateObject().Select(p => p.Name));
        Assert.Equal("research", doc.RootElement.GetProperty("type").GetString());
        Assert.Equal(name, doc.RootElement.GetProperty("file").GetString());
        Assert.StartsWith("2026-12-11T10:30:00", doc.RootElement.GetProperty("date").GetString());

        ReportFiles.Write(_root, TeamHtml.MeetingFolder, At, "<p/>", "meeting", "leaders");
        Assert.Equal(2, File.ReadAllLines(Path.Combine(_root, ReportFiles.Index)).Length);   // appended, never rewritten
    }

    [Fact]
    public void Index_AppendFails_FileKept_CodeLogged()
    {
        Directory.CreateDirectory(Path.Combine(_root, ReportFiles.Index));   // the index cannot be appended to
        var logs = new List<string>();
        var name = ReportFiles.Write(_root, TeamHtml.Folder, At, "<p/>", "research", "research", logs.Add);
        Assert.Equal("2026-12-11 1030.html", name);
        Assert.True(File.Exists(Path.Combine(_root, TeamHtml.Folder, name!)));
        Assert.Equal(["team: index failed"], logs);
        Assert.Matches("^(team|exam|meet|approval|mind|jobs|tool): [a-z0-9=/ :.-]*$", logs[0]);
    }

    [Fact]
    public void Index_AppendOk_NothingLogged()
    {
        var logs = new List<string>();
        ReportFiles.Write(_root, TeamHtml.Folder, At, "<p/>", "research", "research", logs.Add);
        Assert.Empty(logs);
    }

    [Theory]
    [InlineData("2026-12-11 1030.html", true)]
    [InlineData("2026-12-11 1030 (2).html", true)]
    [InlineData("2026-12-11 1030 (12).html", true)]
    [InlineData("..\\x.html", false)]
    [InlineData("a.html", false)]
    [InlineData("2026-12-11 1030.html\\..", false)]
    [InlineData("..\\2026-12-11 1030.html", false)]
    [InlineData("2026-12-11 1030 (123).html", false)]
    [InlineData("2026-12-11 1030.md", false)]
    [InlineData("2026-12-11 1030.html\n", false)]
    [InlineData("٢٠٢٦-١٢-١١ ١٠٣٠.html", false)]
    [InlineData(null, false)]
    public void SafeName_RefusesPaths(string? name, bool ok) => Assert.Equal(ok, TeamHtml.SafeName(name));

    [Fact]
    public void ReportPath_OnlyUnderTheResearchFolder()
    {
        var root = Path.Combine(Path.GetTempPath(), "sahar-root");
        Assert.Equal(Path.Combine(root, TeamHtml.Folder, "2026-12-11 1030.html"), TeamHtml.ReportPath(root, "2026-12-11 1030.html"));
        Assert.Null(TeamHtml.ReportPath(root, "..\\x.html"));
        Assert.Null(TeamHtml.ReportPath(root, "2026-12-11 1030.html\n"));
        Assert.Null(TeamHtml.ReportPath(root, null));
    }
}
