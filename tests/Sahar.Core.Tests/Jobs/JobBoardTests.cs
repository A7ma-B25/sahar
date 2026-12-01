using System.Text.Json;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Jobs;

/// <summary>0.27 Task 19: what the engine keeps of the Mind's job messages for the «شغلي» page (numbers, states, codes and his
/// question — in memory only), and the «هيرمز» facts the Mind sends for its status.</summary>
public sealed class JobBoardTests
{
    private static JobInfo Info(string id, string state = "running", int steps = 3, string? error = null) =>
        new(id, state, "online", steps, steps + 1, 12, 10, 1, 3, error);

    private static JsonElement[] Jobs(JobBoard b) => JsonDocument.Parse(b.Json()).RootElement.EnumerateArray().Select(e => e.Clone()).ToArray();

    [Fact]
    public void Seen_KeepsTheJob_WithItsQuestion_AndTheNumbers()
    {
        var b = new JobBoard();
        b.Seen(new MindMsg { T = "job", Id = "aaaaaaaaaaaa", JobInfo = Info("aaaaaaaaaaaa"), Text = "أحسن لابتوب؟" });
        var j = Assert.Single(Jobs(b));
        Assert.Equal("aaaaaaaaaaaa", j.GetProperty("id").GetString());
        Assert.Equal("running", j.GetProperty("state").GetString());
        Assert.Equal("online", j.GetProperty("brain").GetString());
        Assert.Equal(3, j.GetProperty("steps").GetInt32());
        Assert.Equal(4, j.GetProperty("used").GetInt32());
        Assert.Equal(12, j.GetProperty("reserved").GetInt32());
        Assert.Equal(10, j.GetProperty("minutes").GetInt32());
        Assert.Equal(1, j.GetProperty("confirmed").GetInt32());
        Assert.Equal(3, j.GetProperty("options").GetInt32());
        Assert.Equal("أحسن لابتوب؟", j.GetProperty("question").GetString());
    }

    [Fact]
    public void ALaterStep_KeepsTheQuestion_TheMindSentOnlyOnce()
    {
        var b = new JobBoard();
        b.Seen(new MindMsg { T = "job", Id = "aaaaaaaaaaaa", JobInfo = Info("aaaaaaaaaaaa"), Text = "سؤالي" });
        b.Seen(new MindMsg { T = "job", Id = "aaaaaaaaaaaa", JobInfo = Info("aaaaaaaaaaaa", steps: 7) });
        var j = Assert.Single(Jobs(b));
        Assert.Equal(7, j.GetProperty("steps").GetInt32());
        Assert.Equal("سؤالي", j.GetProperty("question").GetString());
    }

    [Fact]
    public void AResult_UpdatesTheState_ButItsTextIsHerLine_NotTheQuestion()
    {
        var b = new JobBoard();
        b.Seen(new MindMsg { T = "job", Id = "aaaaaaaaaaaa", JobInfo = Info("aaaaaaaaaaaa"), Text = "سؤالي" });
        b.Seen(new MindMsg { T = "job-result", Id = "aaaaaaaaaaaa", JobInfo = Info("aaaaaaaaaaaa", "ready"), Text = "خلصت، لقيت ٣ خيارات" });
        var j = Assert.Single(Jobs(b));
        Assert.Equal("ready", j.GetProperty("state").GetString());
        Assert.Equal("سؤالي", j.GetProperty("question").GetString());
    }

    [Fact]
    public void AResend_CarriesTheQuestion_AndTheDeeperAckToo()
    {
        var b = new JobBoard();
        b.Seen(new MindMsg { T = "job-result", Op = "resend", Id = "aaaaaaaaaaaa", JobInfo = Info("aaaaaaaaaaaa", "ready"), Text = "سؤال قديم" });
        b.Seen(new MindMsg { T = "job", Op = "deeper", Id = "bbbbbbbbbbbb", JobInfo = Info("bbbbbbbbbbbb", "queued"), Text = "أعمق بهاد" });
        var jobs = Jobs(b);
        Assert.Equal("أعمق بهاد", jobs.Single(j => j.GetProperty("id").GetString() == "bbbbbbbbbbbb").GetProperty("question").GetString());
        Assert.Equal("سؤال قديم", jobs.Single(j => j.GetProperty("id").GetString() == "aaaaaaaaaaaa").GetProperty("question").GetString());
    }

    [Fact]
    public void ADeeperFailure_AddsNothing()
    {
        var b = new JobBoard();
        b.Seen(new MindMsg { T = "job", Op = "deeper", Id = "aaaaaaaaaaaa", Error = "not-queued" });
        Assert.Empty(Jobs(b));
    }

    [Fact]
    public void Newest_First_AndAtMostFifty()
    {
        var b = new JobBoard();
        for (int i = 0; i < 60; i++) b.Seen(new MindMsg { T = "job", Id = $"{i:x12}", JobInfo = Info($"{i:x12}"), Text = "q" });
        var jobs = Jobs(b);
        Assert.Equal(50, jobs.Length);
        Assert.Equal($"{59:x12}", jobs[0].GetProperty("id").GetString());
        Assert.Equal($"{10:x12}", jobs[^1].GetProperty("id").GetString());
    }

    [Fact]
    public void AnErrorCode_Travels_NeverText()
    {
        var b = new JobBoard();
        b.Seen(new MindMsg { T = "job-result", Id = "aaaaaaaaaaaa", JobInfo = Info("aaaaaaaaaaaa", "failed", error: "key-bad"), Text = "raw hermes text" });
        var j = Assert.Single(Jobs(b));
        Assert.Equal("key-bad", j.GetProperty("error").GetString());
        Assert.DoesNotContain("raw hermes text", b.Json());
    }

    [Fact]
    public void Empty_IsAnEmptyArray() => Assert.Equal("[]", new JobBoard().Json());

    [Fact]
    public void HermesStatus_Json_HasTheFactsOnly()
    {
        using var d = JsonDocument.Parse(HermesStatus.Json("tools-extra", 12, true, false));
        Assert.Equal("tools-extra", d.RootElement.GetProperty("check").GetString());
        Assert.Equal(12, d.RootElement.GetProperty("used").GetInt32());
        Assert.True(d.RootElement.GetProperty("keys").GetProperty("online").GetBoolean());
        Assert.False(d.RootElement.GetProperty("keys").GetProperty("local").GetBoolean());
        using var none = JsonDocument.Parse(HermesStatus.Json(null, 0, false, false));
        Assert.Equal(JsonValueKind.Null, none.RootElement.GetProperty("check").ValueKind);
        using var unknown = JsonDocument.Parse(HermesStatus.Json("ok", null, true, true));
        Assert.Equal(JsonValueKind.Null, unknown.RootElement.GetProperty("used").ValueKind);   // unknown is not 0
    }

    [Fact]
    public void HermesStatus_Check_Whitelist_OddBecomesOther()
    {
        foreach (var ok in new[] { "ok", "key-bad", "missing-profile", "tools-extra", "tools-empty", "no-runs", "down" })
            Assert.Equal(ok, HermesStatus.CheckCode(ok));
        Assert.Null(HermesStatus.CheckCode(null));
        Assert.Equal("other", HermesStatus.CheckCode("http-500"));
        Assert.Equal("other", HermesStatus.CheckCode("anything Hermes wrote"));
    }

    [Fact]
    public void SettingsChanges_NamesTheHermesGroup()
    {
        var a = new SaharSettings();
        Assert.Equal(["hermes"], SettingsChanges.Between(a, a with { HermesEnabled = false }));
        Assert.Equal(["hermes"], SettingsChanges.Between(a, a with { HermesDailyBudget = 30 }));
        Assert.Empty(SettingsChanges.Between(a, a with { }));
    }
}
