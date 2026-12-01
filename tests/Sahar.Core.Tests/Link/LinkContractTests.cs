using System.Text.Json;
using Sahar.Core.Jobs;
using Sahar.Core.Link;
using Sahar.Core.Mind.Protocol;

namespace Sahar.Core.Tests.Link;

/// <summary>0.27 Task 20 (spec §15 «الباب»): <c>sahar_jobs</c> — a read tool that gives Claude her research jobs as
/// <see cref="JobInfo"/> only (states, counts, codes) so he can follow the laptop trial; never his question, a URL, a title or
/// a quote.</summary>
public sealed class LinkContractTests
{
    [Fact]
    public void SaharJobs_IsAReadTool_WithNoArguments()
    {
        var t = LinkCatalog.Find("sahar_jobs");
        Assert.NotNull(t);
        Assert.Equal(LinkKind.Read, t!.Kind);
        using var schema = JsonDocument.Parse(t.Schema);
        Assert.Empty(schema.RootElement.GetProperty("properties").EnumerateObject());
        Assert.False(schema.RootElement.GetProperty("additionalProperties").GetBoolean());
        Assert.Equal(LinkVerdict.Ok, LinkGate.Check("sahar_jobs", LinkLevel.See));
        Assert.Equal(LinkVerdict.Closed, LinkGate.Check("sahar_jobs", LinkLevel.Off));
    }

    /// <summary>JobInfo — what the door returns — has no text fields: its strings are the id, the state, the brain and an error
    /// code; everything else is a number. A field added later (a question, a title…) fails here first.</summary>
    [Fact]
    public void JobInfo_HasNoTextFields()
    {
        var props = typeof(JobInfo).GetProperties().Where(p => p.DeclaringType == typeof(JobInfo) && p.Name != "EqualityContract").ToList();
        Assert.Equal(["Brain", "Error", "Id", "State"], props.Where(p => p.PropertyType == typeof(string)).Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal));
        Assert.All(props.Where(p => p.PropertyType != typeof(string)), p => Assert.Equal(typeof(int), p.PropertyType));
        foreach (var banned in new[] { "Question", "Goal", "Text", "Url", "Title", "Quote", "Raw", "Report", "Summary" })
            Assert.DoesNotContain(props, p => p.Name.Contains(banned, StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void Text_HasTheNumbersAndCodes_NeverHisQuestion()
    {
        var b = new JobBoard();
        b.Seen(new MindMsg { T = "job", Id = "aaaaaaaaaaaa", JobInfo = new("aaaaaaaaaaaa", "ready", "online", 3, 4, 0, 10, 2, 3, null), Text = "SENTINELQ أحسن مايك؟" });
        b.Seen(new MindMsg { T = "job", Id = "bbbbbbbbbbbb", JobInfo = new("bbbbbbbbbbbb", "failed", "local", 5, 6, 0, 40, 0, 0, "loop"), Text = "https://example.com/x" });
        var text = LinkJobs.Text(b.Infos(), mindUp: true, listed: true);
        Assert.DoesNotContain("SENTINELQ", text);
        Assert.DoesNotContain("مايك", text);
        Assert.DoesNotContain("example.com", text);
        var lines = text.Split('\n');
        Assert.Equal("jobs: 2 (mind=up listed=true)", lines[0]);
        Assert.Equal("bbbbbbbbbbbb state=failed brain=local steps=5 used=6 reserved=0 minutes=40 confirmed=0/0 error=loop", lines[1]);   // newest first
        Assert.Equal("aaaaaaaaaaaa state=ready brain=online steps=3 used=4 reserved=0 minutes=10 confirmed=2/3 error=-", lines[2]);
    }

    [Fact]
    public void Text_Empty_SaysWhetherItIsKnown()
    {
        Assert.Equal("jobs: 0 (mind=asleep listed=false)", LinkJobs.Text([], mindUp: false, listed: false));
    }

    /// <summary>Defence in depth: whatever a field holds, only a code-shaped value passes (a state, a brain, an error code);
    /// anything else is «other» — no free text can ride a JobInfo out of the door.</summary>
    [Fact]
    public void Text_OnlyCodeShapedValues()
    {
        var odd = new JobInfo("not an id!", "عم يبحث", "https://x.test", 1, 1, 1, 1, 0, 0, "Hermes said: go to https://x.test");
        var text = LinkJobs.Text([odd], mindUp: true, listed: true);
        Assert.DoesNotContain("x.test", text);
        Assert.DoesNotContain("عم يبحث", text);
        Assert.DoesNotContain("Hermes said", text);
        Assert.Equal("other state=other brain=other steps=1 used=1 reserved=1 minutes=1 confirmed=0/0 error=other", text.Split('\n')[1]);
    }

    [Fact]
    public void Board_Infos_NewestFirst_AtMostMax()
    {
        var b = new JobBoard();
        for (var i = 0; i < JobBoard.Max + 3; i++)
        {
            var id = i.ToString("x12", System.Globalization.CultureInfo.InvariantCulture);
            b.Seen(new MindMsg { T = "job", Id = id, JobInfo = new(id, "queued", null, 0, 0, 0, 10, 0, 0, null) });
        }
        var infos = b.Infos();
        Assert.Equal(JobBoard.Max, infos.Count);
        Assert.Equal((JobBoard.Max + 2).ToString("x12", System.Globalization.CultureInfo.InvariantCulture), infos[0].Id);
    }
}
