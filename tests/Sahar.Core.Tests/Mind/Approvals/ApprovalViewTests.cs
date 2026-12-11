using System.Text.Json;
using Sahar.Core.Link;
using Sahar.Core.Mind.Approvals;
using Sahar.Core.Mind.Autonomy;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Mind.Approvals;

/// <summary>2ب (spec §8.5): the «الصندوق» page's list. Its args never leave the engine.</summary>
public sealed class ApprovalViewTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 10, 9, 0, 0, TimeSpan.Zero);

    private static Approval A(string id, ApprovalState state, DateTimeOffset asked, bool inBox = false, string args = """{"text":"x"}""",
        DateTimeOffset? answered = null, string? reason = null) =>
        new(id, "print-" + id, ApprovalKind.Wait, state, "notes.add", args,
            new ApprovalTurn("t1", "chat", ActSource.User, false, "his line", false), "بحفظ هالملاحظة؟", asked, asked.AddHours(24),
            AnsweredAt: answered, InBox: inBox, Reason: reason);

    [Fact]
    public void ApprovalView_Json_HasNoArgs()
    {
        const string planted = "PLANTED-SECRET-ARG";
        var p = A("p1", ApprovalState.Pending, T0, inBox: true, args: $$"""{"text":"{{planted}}"}""");
        var r = A("r1", ApprovalState.Done, T0.AddMinutes(-5), args: $$"""{"text":"{{planted}}"}""", answered: T0);
        var json = ApprovalView.Json(ApprovalView.Box([p]), [r, p], new Dictionary<string, string> { ["p1"] = "tok" });

        Assert.DoesNotContain(planted, json);
        Assert.DoesNotContain("\"args\"", json);
        Assert.DoesNotContain("print-", json);   // the seal stays in the engine too
        using var doc = JsonDocument.Parse(json);
        var pending = doc.RootElement.GetProperty("pending")[0];
        Assert.Equal(["id", "tool", "question", "askedAt", "expiresAt", "token"], pending.EnumerateObject().Select(o => o.Name));
        Assert.Equal("tok", pending.GetProperty("token").GetString());
        Assert.Equal(["tool", "question", "state", "at"], doc.RootElement.GetProperty("recent")[0].EnumerateObject().Select(o => o.Name));
    }

    [Fact]
    public void View_FixHasKindAndLabelsOnly()
    {
        var fix = A("f1", ApprovalState.Pending, T0, inBox: true, args: """{"options":[]}""") with
        {
            Kind = ApprovalKind.MemoryFix,
            Options = [new("خلّي الأولى", ["secret-id-1"], [], new Dictionary<string, string> { ["secret-id-1"] = "secret-hash" }), new("خلّي التانية", ["secret-id-2"], [], new Dictionary<string, string> { ["secret-id-2"] = "secret-hash" }), new("خلّين التنتين", [], [])],
        };
        var json = ApprovalView.Json([fix], [], new Dictionary<string, string> { ["f1"] = "tok" });
        Assert.DoesNotContain("secret", json);   // ids and hashes stay in the engine
        using var doc = JsonDocument.Parse(json);
        var p = doc.RootElement.GetProperty("pending")[0];
        Assert.Equal("fix", p.GetProperty("kind").GetString());
        Assert.Equal(["خلّي الأولى", "خلّي التانية", "خلّين التنتين"], p.GetProperty("options").EnumerateArray().Select(x => x.GetString()));
        var done = fix with { State = ApprovalState.Done, Reason = "pick=0", AnsweredAt = T0 };
        using var d2 = JsonDocument.Parse(ApprovalView.Json([], [done], new Dictionary<string, string>()));
        var e = d2.RootElement.GetProperty("recent")[0];
        Assert.Equal("fix", e.GetProperty("kind").GetString());
        Assert.False(e.TryGetProperty("options", out _));
    }

    [Fact]
    public void View_QuestionHasKind()
    {
        var q = A("q1", ApprovalState.Pending, T0, inBox: true) with { Kind = ApprovalKind.Question };
        var w = A("w1", ApprovalState.Pending, T0, inBox: true);
        var done = A("q2", ApprovalState.Done, T0, answered: T0, reason: "yes") with { Kind = ApprovalKind.Question };
        using var doc = JsonDocument.Parse(ApprovalView.Json([q, w], [done, q, w], new Dictionary<string, string>()));
        var pending = doc.RootElement.GetProperty("pending");
        Assert.Equal("question", pending[0].GetProperty("kind").GetString());
        Assert.False(pending[1].TryGetProperty("kind", out _));
        var recent = doc.RootElement.GetProperty("recent");
        Assert.Equal("question", recent[0].GetProperty("kind").GetString());
    }

    [Fact]
    public void ApprovalView_PendingFirst_RecentNewestFirst()
    {
        var older = A("old", ApprovalState.Pending, T0.AddHours(-2), inBox: true);
        var newer = A("new", ApprovalState.Pending, T0.AddMinutes(-10), inBox: true);
        var onCard = A("card", ApprovalState.Pending, T0.AddMinutes(-1));   // still on its card: the card's, not the box's
        var expired = A("e", ApprovalState.Expired, T0.AddDays(-1), answered: T0.AddDays(-1).AddMinutes(2));
        var refused = A("g", ApprovalState.Refused, T0.AddHours(-5), answered: T0.AddHours(-1), reason: "guard");
        var box = ApprovalView.Box([newer, onCard, older]);
        var json = ApprovalView.Json(box, [newer, onCard, older, expired, refused], box.ToDictionary(a => a.Id, a => "t-" + a.Id));

        using var doc = JsonDocument.Parse(json);
        var root = doc.RootElement;
        Assert.Equal(["pending", "recent", "count"], root.EnumerateObject().Select(o => o.Name));
        // the box: oldest first (the one that runs out first on top)
        Assert.Equal(["old", "new"], root.GetProperty("pending").EnumerateArray().Select(e => e.GetProperty("id").GetString()));
        Assert.Equal(2, root.GetProperty("count").GetInt32());
        // the record: settled ones only, newest answer first, with the reason when there is one
        var recent = root.GetProperty("recent").EnumerateArray().ToList();
        Assert.Equal(["refused", "expired"], recent.Select(e => e.GetProperty("state").GetString()));
        Assert.Equal("guard", recent[0].GetProperty("reason").GetString());
        Assert.False(recent[1].TryGetProperty("reason", out _));
        Assert.Equal(T0.AddHours(-1), recent[0].GetProperty("at").GetDateTimeOffset());
    }

    [Fact]
    public void LinkPages_ApprovalsIsPrivate()
    {
        var pages = SettingsBridge.Pages.ToList();
        Assert.Equal(pages.IndexOf("today") + 1, pages.IndexOf("approvals"));
        Assert.Contains("approvals", LinkPages.Private);
        Assert.False(LinkPages.IsAllowed("approvals"));   // her questions to him: Claude neither opens nor photographs it
    }
}
