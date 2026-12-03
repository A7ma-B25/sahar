using System.Globalization;
using System.Net;
using System.Text;

namespace Sahar.Core.Mind.Learn.Readers;

/// <summary>Subtitles (WebVTT) to text: no timing, no tags, a rolling caption's repeats once; about a minute a piece, each
/// with the time it starts.</summary>
public static class VttText
{
    private const int EverySeconds = 60;

    public static ReadResult Read(string vtt, string? title = null)
    {
        var pieces = new List<Piece>();
        var now = new StringBuilder();
        double start = -1;
        bool cue = false;
        string last = "";
        void Flush()
        {
            if (now.Length > 0) pieces.Add(new Piece(now.ToString(), Clock(start)));
            now.Clear();
        }
        foreach (var raw in vtt.Replace("\r\n", "\n").Split('\n'))
        {
            var l = raw.Trim();
            int arrow = l.IndexOf("-->", StringComparison.Ordinal);
            if (arrow > 0 && Seconds(l[..arrow].Trim()) is { } at)
            {
                cue = true;
                if (start < 0 || at - start >= EverySeconds)
                {
                    Flush();
                    start = at;
                }
                continue;
            }
            if (l.Length == 0) { cue = false; continue; }
            if (!cue) continue;   // the header, notes, cue names
            var text = Skill.Line(WebUtility.HtmlDecode(NoTags(l)));
            if (text.Length == 0 || text == last) continue;
            last = text;
            if (now.Length > 0) now.Append('\n');
            now.Append(text);
        }
        Flush();
        return ReadResult.Of(pieces, title);
    }

    public static string Clock(double seconds)
    {
        var t = TimeSpan.FromSeconds(Math.Max(0, seconds));
        return t.TotalHours >= 1 ? FormattableString.Invariant($"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}") : FormattableString.Invariant($"{t.Minutes:00}:{t.Seconds:00}");
    }

    private static double? Seconds(string t)
    {
        double sum = 0;
        foreach (var part in t.Split(':'))
        {
            if (!double.TryParse(part, NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var v)) return null;
            sum = sum * 60 + v;
        }
        return sum;
    }

    private static string NoTags(string s)
    {
        var b = new StringBuilder(s.Length);
        bool tag = false;
        foreach (var c in s)
        {
            if (c == '<') tag = true;
            else if (c == '>' && tag) tag = false;
            else if (!tag) b.Append(c);
        }
        return b.ToString();
    }
}
