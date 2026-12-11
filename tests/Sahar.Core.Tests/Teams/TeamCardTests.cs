using System.Text.Json;
using Sahar.Core.Surfaces;
using Sahar.Core.Teams;

namespace Sahar.Core.Tests.Teams;

/// <summary>2د Task 9: the department's summary as a card in his chat — kept with the chat, drawn as plain text.</summary>
public sealed class TeamCardTests
{
    private static TeamCardData Card() => new("abc123abc123", ["السعر ٥٠ <b>دولار</b>", "الشحن ببلاش"], "2026-12-11 1030.html");

    [Fact]
    public void TeamCard_RoundTrip_AndView()
    {
        var c = Card() with { Wrong = true, WhySent = true };
        var back = TeamWire.CardFrom(TeamWire.Card(c))!;
        Assert.Equal(c.RunId, back.RunId);
        Assert.Equal(c.Summary, back.Summary);
        Assert.Equal((c.File, c.Wrong, c.WhySent), (back.File, back.Wrong, back.WhySent));
        Assert.Null(TeamWire.CardFrom("{not json"));
        Assert.Null(TeamWire.CardFrom(null));

        var t = JsonDocument.Parse(TeamCardView.Write(JModel.Of("team"), Card(), "m3").ToString()).RootElement.GetProperty("team");
        Assert.Equal("m3", t.GetProperty("msg").GetString());
        Assert.Equal(["السعر ٥٠ <b>دولار</b>", "الشحن ببلاش"], t.GetProperty("summary").EnumerateArray().Select(x => x.GetString()).ToArray());
        var l = t.GetProperty("labels");
        Assert.Equal(["افتح التقرير", "في غلط", "شو الغلط؟", "ابعت"],
            new[] { "open", "wrong", "why", "send" }.Select(k => l.GetProperty(k).GetString()).ToArray());
        Assert.False(t.TryGetProperty("wrong", out _));
        Assert.DoesNotContain("2026-12-11", t.ToString());   // the file name stays in the engine
        var w = JsonDocument.Parse(TeamCardView.Write(new JModel(), Card() with { Wrong = true }, "m3").ToString()).RootElement.GetProperty("team");
        Assert.True(w.GetProperty("wrong").GetBoolean());
        Assert.False(t.TryGetProperty("nofile", out _));
    }

    [Fact]
    public void TeamCard_NoFile_SaysSo_SoThePageHasNoOpen()   // final fix wave F5: the report could not be written, the summary stays
    {
        var t = JsonDocument.Parse(TeamCardView.Write(new JModel(), Card() with { File = "" }, "m3").ToString()).RootElement.GetProperty("team");
        Assert.True(t.GetProperty("nofile").GetBoolean());
        Assert.Equal(2, t.GetProperty("summary").GetArrayLength());
    }
}
