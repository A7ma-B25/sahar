using Sahar.Core.Mind.Learn;
using Sahar.Core.Mind.Learn.Readers;

namespace Sahar.Core.Tests.Mind.Learn;

public class LearnTextTests
{
    private static readonly string[] Codes =
    [
        ReadCode.Empty, ReadCode.TooBig, ReadCode.Unreadable, ReadCode.Scanned, ReadCode.Reversed, ReadCode.Unreachable,
        ReadCode.NoSubtitles, ReadCode.NoHelper, ReadCode.NoEyes, ReadCode.NoEar, ReadCode.Missing, "bad-output",
    ];

    [Fact]
    public void Failed_EveryCodeHasItsOwnArabicLine()
    {
        var lines = Codes.Select(c => LearnText.Failed("كتاب", c)).ToList();
        Assert.Equal(lines.Count, lines.Distinct().Count());
        Assert.All(lines, l => { Assert.Contains("«كتاب»", l); Assert.DoesNotContain(l, c => char.IsAsciiLetter(c)); });
    }

    [Fact]
    public void Failed_UnknownCode_StillSaysSo() => Assert.Contains("«كتاب»", LearnText.Failed("كتاب", "whatever"));

    [Fact]
    public void Announce_SaysTheSizeInMegabytes()
    {
        Assert.Contains("639", LearnText.Announce(HelperPin.Embedding));
        Assert.Contains("24", LearnText.Announce(HelperPin.YtDlp));
        Assert.NotEqual(LearnText.Announce(HelperPin.Embedding), LearnText.Announce(HelperPin.YtDlp));
    }

    [Fact]
    public void Done_SaysTheScore() => Assert.Contains("4/5", LearnText.Done("كتاب", 4));

    // ---- a long recording is cut where he is quiet, never past what one request takes ----

    private static short[] Tone(int seconds, int rate, params (double From, double To)[] quiet)
    {
        var s = new short[seconds * rate];
        for (int i = 0; i < s.Length; i++)
        {
            double t = i / (double)rate;
            s[i] = quiet.Any(q => t >= q.From && t < q.To) ? (short)0 : (short)(8000 * Math.Sin(i * 0.2));
        }
        return s;
    }

    [Fact]
    public void Cuts_AtTheQuietMoment_AndCoversEverything()
    {
        var cuts = WavCuts.Of(Tone(60, 16000, (22.0, 22.6), (47.0, 47.6)), 16000);
        Assert.Equal(0, cuts[0].From);
        Assert.Equal(60 * 16000, cuts[^1].To);
        for (int i = 1; i < cuts.Count; i++) Assert.Equal(cuts[i - 1].To, cuts[i].From);
        Assert.InRange(cuts[0].To / 16000.0, 21.9, 22.7);
        Assert.All(cuts, c => Assert.True(c.To - c.From <= WavCuts.MaxSeconds * 16000));
    }

    [Fact]
    public void Cuts_NoQuiet_StillUnderTheLimit() => Assert.All(WavCuts.Of(Tone(70, 16000), 16000), c => Assert.InRange(c.To - c.From, 1, WavCuts.MaxSeconds * 16000));

    [Fact]
    public void Cuts_Short_OnePiece() => Assert.Equal([(0, 5 * 16000)], WavCuts.Of(Tone(5, 16000), 16000));

    [Fact]
    public void Cuts_Nothing() => Assert.Empty(WavCuts.Of([], 16000));
}
