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

    /// <summary>Final fix wave F1: an open department run is one row (its label, never his question; team=1 so the page shows only
    /// «وقّف»), gone once it ended; a new «list» asks the Mind for the open ones again, so a stale one never stays.</summary>
    [Fact]
    public void ATeamRun_IsOneRow_WithItsLabel_GoneWhenItEnds()
    {
        var b = new JobBoard();
        b.Seen(new MindMsg { T = "job", Id = "aaaaaaaaaaaa", JobInfo = Info("aaaaaaaaaaaa", "ready"), Text = "سؤالي" });
        b.Seen(Sahar.Core.Teams.TeamRow.Msg("abcdef012345", exam: false, open: true));
        var row = Jobs(b)[0];
        Assert.Equal(("abcdef012345", "running", 1, "قسم البحث — عم يشتغل"),
            (row.GetProperty("id").GetString(), row.GetProperty("state").GetString(), row.GetProperty("team").GetInt32(), row.GetProperty("question").GetString()));
        Assert.Equal(0, Jobs(b)[1].GetProperty("team").GetInt32());
        b.Seen(Sahar.Core.Teams.TeamRow.Msg("abcdef012345", exam: false, open: false));
        Assert.Equal(["aaaaaaaaaaaa"], Jobs(b).Select(j => j.GetProperty("id").GetString()));
        b.Seen(Sahar.Core.Teams.TeamRow.Msg("bbbbbbbbbbbb", exam: true, open: true) with { Op = "list" });
        Assert.Equal("امتحان القسم", Jobs(b)[0].GetProperty("question").GetString());
        b.ListRequested();
        Assert.Equal(["aaaaaaaaaaaa"], Jobs(b).Select(j => j.GetProperty("id").GetString()));   // his research stays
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
    public void Listed_OnlyAfterTheMindsListAnswerMarker_AndReset_ByANewRequest()
    {
        var b = new JobBoard();
        Assert.False(b.Listed);
        b.Seen(new MindMsg { T = "job", Op = "list", Id = "aaaaaaaaaaaa", JobInfo = Info("aaaaaaaaaaaa"), Text = "q" });
        Assert.False(b.Listed);   // one job of the answer is not the whole answer
        b.Seen(new MindMsg { T = "job", Op = "list" });   // the marker: the Mind has sent them all
        Assert.True(b.Listed);
        Assert.Single(Jobs(b));
        b.ListRequested();
        Assert.False(b.Listed);
        Assert.Single(Jobs(b));   // what it knows stays
    }

    [Fact]
    public void KeyPresence_ReadOk_NoSuchName_IsNo_ButUnreadableIsUnknown()
    {
        var dir = Directory.CreateTempSubdirectory("sahar-keys-").FullName;
        try
        {
            Assert.Equal((false, false), Sahar.Core.Jobs.Hermes.HermesProfiles.KeyPresence(Path.Combine(dir, "nothing-yet")));   // no folder: read fine, nothing saved
            File.WriteAllBytes(Path.Combine(dir, "hermes-key-local.enc"), [1]);
            File.WriteAllBytes(Path.Combine(dir, "tools.enc"), [1]);
            Assert.Equal((false, true), Sahar.Core.Jobs.Hermes.HermesProfiles.KeyPresence(dir));
            var asFile = Path.Combine(dir, "afile");
            File.WriteAllBytes(asFile, [1]);
            Assert.Null(Sahar.Core.Jobs.Hermes.HermesProfiles.KeyPresence(Path.Combine(asFile, "sub")));   // cannot be read: unknown, not «no»
        }
        finally { Directory.Delete(dir, true); }
    }

    [Fact]
    public void Clear_ForgetsTheQuestions()
    {
        var b = new JobBoard();
        b.Seen(new MindMsg { T = "job", Op = "list", Id = "aaaaaaaaaaaa", JobInfo = Info("aaaaaaaaaaaa"), Text = "سؤالي" });
        b.Seen(new MindMsg { T = "job", Op = "list" });
        Assert.True(b.Listed);
        b.Clear();
        Assert.Equal("[]", b.Json());
        Assert.Empty(b.Infos());
        Assert.False(b.Listed);
        b.Seen(new MindMsg { T = "job", Id = "aaaaaaaaaaaa", JobInfo = Info("aaaaaaaaaaaa") });   // a late message brings no question back
        Assert.DoesNotContain("سؤالي", b.Json());
    }

    [Fact]
    public void Empty_IsAnEmptyArray() => Assert.Equal("[]", new JobBoard().Json());

    [Fact]
    public void HermesStatus_Json_HasTheFactsOnly()
    {
        using var d = JsonDocument.Parse(HermesStatus.Json("tools-extra", "ok", 12, true, false));
        Assert.Equal("tools-extra", d.RootElement.GetProperty("checks").GetProperty("online").GetString());   // one per profile (I2)
        Assert.Equal("ok", d.RootElement.GetProperty("checks").GetProperty("local").GetString());
        Assert.Equal(12, d.RootElement.GetProperty("used").GetInt32());
        Assert.True(d.RootElement.GetProperty("keys").GetProperty("online").GetBoolean());
        Assert.False(d.RootElement.GetProperty("keys").GetProperty("local").GetBoolean());
        using var none = JsonDocument.Parse(HermesStatus.Json(null, null, 0, false, false));
        Assert.Equal(JsonValueKind.Null, none.RootElement.GetProperty("checks").GetProperty("online").ValueKind);
        Assert.Equal(JsonValueKind.Null, none.RootElement.GetProperty("checks").GetProperty("local").ValueKind);
        using var unknown = JsonDocument.Parse(HermesStatus.Json("ok", null, null, true, true));
        Assert.Equal(JsonValueKind.Null, unknown.RootElement.GetProperty("used").ValueKind);   // unknown is not 0
        using var odd = JsonDocument.Parse(HermesStatus.Json("Hermes said hi", "http-500", 0, true, true));
        Assert.Equal("other", odd.RootElement.GetProperty("checks").GetProperty("online").GetString());
        Assert.Equal("other", odd.RootElement.GetProperty("checks").GetProperty("local").GetString());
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
