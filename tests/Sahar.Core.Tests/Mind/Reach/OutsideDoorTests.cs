using System.Text;
using System.Text.Json;
using Sahar.Core.Mind.Reach;
using Sahar.Core.Mind.Tools;

namespace Sahar.Core.Tests.Mind.Reach;

/// <summary>0.30 Task 1: the words that pass between Hermes' Telegram profile and her own turn.</summary>
public class OutsideDoorTests
{
    private static OutsideAsk? Parse(string json) => OutsideDoor.Parse(Encoding.UTF8.GetBytes(json));

    private static string Body(string user, bool stream = false, string system = "You are. " + OutsideDoor.Marker) =>
        JsonSerializer.Serialize(new { model = "sahar", stream, messages = new object[] { new { role = "system", content = system }, new { role = "user", content = user } } });

    [Fact]
    public void His_last_line_is_the_ask()
    {
        var a = Parse("""{"stream":true,"messages":[{"role":"system","content":"x sahar-outside-door-v1 y"},{"role":"user","content":"أول"},{"role":"assistant","content":"إي"},{"role":"user","content":" كيفك؟ "}]}""");
        Assert.Equal(new OutsideAsk("كيفك؟", true), a);
    }

    [Fact]
    public void Text_parts_are_read_and_pictures_are_not()
    {
        var a = Parse("""{"messages":[{"role":"developer","content":[{"type":"text","text":"sahar-outside-door-v1"}]},{"role":"user","content":[{"type":"text","text":"شوفي"},{"type":"image_url","image_url":{"url":"data:x"}},{"type":"text","text":"هي"}]}]}""");
        Assert.Equal(new OutsideAsk("شوفي\nهي", false), a);
    }

    [Theory]
    [InlineData("a title for this chat")]           // Hermes' own side requests: no marker
    [InlineData("")]
    public void Without_the_marker_it_is_not_him(string system) => Assert.Null(Parse(Body("كيفك؟", system: system)));

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("""{"messages":"x"}""")]
    [InlineData("""{"messages":[1,null,{"role":5}]}""")]
    [InlineData("""{"messages":[{"role":"system","content":"sahar-outside-door-v1"}]}""")]
    [InlineData("""{"messages":[{"role":"system","content":"sahar-outside-door-v1"},{"role":"user","content":"  "}]}""")]
    [InlineData("""{"messages":[{"role":"system","content":"sahar-outside-door-v1"},{"role":"user","content":"hi"},{"role":"assistant","content":"x"}]}""")]
    [InlineData("""{"messages":[{"role":"user","content":"sahar-outside-door-v1"},{"role":"user","content":"hi"}]}""")]
    public void Anything_else_is_nothing(string json) => Assert.Null(Parse(json));

    [Theory]   // review I6, M1: what Hermes writes around his line is not his words
    [InlineData("[Context from the interrupted assistant response]\n[stopped]\n\nوشو الطقس؟\n\nوبكرا؟", "وشو الطقس؟\n\nوبكرا؟")]
    [InlineData("[Context from the interrupted assistant response]\n[stopped]\n\nVisible response before the interruption:\n\nكنت عم\n\nقول\n\nوشو الطقس؟", "وشو الطقس؟")]
    [InlineData("[System note: The previous turn was interrupted by a restart; the gateway is now back online. go on]\n\nكيفك؟", "كيفك؟")]
    [InlineData("[System note: one]\n\n[System note: two]\n\nكيفك؟", "كيفك؟")]
    [InlineData("شوفي [System note: x] هون", "شوفي [System note: x] هون")]
    public void Hermes_scaffold_is_cut(string sent, string his) => Assert.Equal(his, Parse(Body(sent))!.Text);

    [Theory]
    [InlineData("[System note: The previous turn was interrupted by a restart; the gateway is now back online. go on]")]
    [InlineData("[System note: no end")]
    [InlineData("[Context from the interrupted assistant response]\n[stopped]")]
    public void A_note_with_no_words_of_his_is_nothing(string sent) => Assert.Null(Parse(Body(sent)));

    [Fact]
    public void A_very_long_line_is_cut() => Assert.Equal(OutsideDoor.MaxText, Parse(Body(new string('a', 9000)))!.Text.Length);

    [Fact]
    public void Her_answer_is_one_openai_message()
    {
        var (type, body) = OutsideDoor.Reply("إي \"تمام\"\nيلا", stream: false);
        Assert.Equal("application/json", type);
        using var d = JsonDocument.Parse(body);
        var choice = d.RootElement.GetProperty("choices")[0];
        Assert.Equal("إي \"تمام\"\nيلا", choice.GetProperty("message").GetProperty("content").GetString());
        Assert.Equal("assistant", choice.GetProperty("message").GetProperty("role").GetString());
        Assert.Equal("stop", choice.GetProperty("finish_reason").GetString());
        Assert.Equal("chat.completion", d.RootElement.GetProperty("object").GetString());
        Assert.True(d.RootElement.GetProperty("usage").GetProperty("total_tokens").GetInt32() >= 0);
    }

    [Fact]
    public void Streamed_it_is_her_words_then_stop_then_done()
    {
        var (type, body) = OutsideDoor.Reply("أهلين", stream: true);
        Assert.Equal("text/event-stream", type);
        var events = Encoding.UTF8.GetString(body).Split("\n\n", StringSplitOptions.RemoveEmptyEntries);
        Assert.All(events, e => Assert.StartsWith("data: ", e));
        Assert.Equal("data: [DONE]", events[^1]);
        var said = string.Concat(events[..^1].Select(e => JsonDocument.Parse(e[6..]).RootElement.GetProperty("choices")[0].GetProperty("delta"))
            .Select(x => x.TryGetProperty("content", out var c) ? c.GetString() : ""));
        Assert.Equal("أهلين", said);
        Assert.Equal("stop", JsonDocument.Parse(events[^2][6..]).RootElement.GetProperty("choices")[0].GetProperty("finish_reason").GetString());
    }

    [Fact]
    public void From_outside_she_has_only_the_safe_tools()
    {
        Assert.Equal(["note.save", "prayer.next", "reminder.set", "research.start", "timer.cancel", "timer.start", "weather.now"], OutsideDoor.Tools.Order(StringComparer.Ordinal));
        Assert.All(OutsideDoor.Tools, n => Assert.True(n == ResearchTool.Name || ToolCatalog.Get(n) is not null, n));
        var kept = OutsideDoor.Only([.. ToolCatalog.All], outside: true).Select(t => t.Name).ToList();
        Assert.DoesNotContain("web.open", kept);
        Assert.DoesNotContain("settings.set", kept);
        Assert.Contains("reminder.set", kept);
        Assert.Equal(ToolCatalog.All.Count, OutsideDoor.Only([.. ToolCatalog.All], outside: false).Count);
    }
}
