using System.Text;
using System.Text.RegularExpressions;

namespace Sahar.Core.Mind.Voice;

/// <summary>
/// 0.23 «الحكي بيلحق الحكي» (spec §4): her reply is spoken sentence by sentence as its words arrive — each complete new
/// sentence once, in order — up to <see cref="Cap"/> characters; then once «الباقي مكتوب» (the rest is in writing) and
/// nothing more. What is spoken is cleaned for the ear (no emoji, no markdown, a link is «الرابط مكتوب»). If her final
/// line is not what the words so far said (her truthful confirmation replaced them), nothing more is spoken unless
/// nothing was spoken yet. Pure; one feed per reply.
/// </summary>
public sealed partial class SentenceFeed
{
    public const int Cap = 300;
    public const string RestWritten = "الباقي مكتوب.";

    private string _seen = "";      // the reply text consumed so far (as written)
    private int _spokenChars;
    private bool _capped, _anySpoken;

    public bool Capped => _capped;
    public int SpokenChars => _spokenChars;

    /// <summary>The text so far (a partial): the complete sentences not spoken yet.</summary>
    public IReadOnlyList<string> Partial(string textSoFar) => Take(textSoFar, final: false);

    /// <summary>Her final line: whatever is left (the last sentence may have no full stop).</summary>
    public IReadOnlyList<string> Final(string text)
    {
        if (!text.StartsWith(_seen, StringComparison.Ordinal))
        {
            if (_anySpoken) return [];
            _seen = "";
        }
        return Take(text, final: true);
    }

    private IReadOnlyList<string> Take(string text, bool final)
    {
        if (_capped || !text.StartsWith(_seen, StringComparison.Ordinal)) return [];
        var rest = text[_seen.Length..];
        int end = final ? rest.Length : LastEnd(rest);
        if (end <= 0) return [];
        var chunk = rest[..end];
        _seen += chunk;
        var list = new List<string>();
        foreach (var sentence in Split(chunk))
        {
            var spoken = ForEar(sentence);
            if (spoken.Length == 0) continue;
            if (_spokenChars + spoken.Length > Cap)
            {
                int room = Cap - _spokenChars;
                if (room >= 40 && Cut(spoken, room) is { Length: > 0 } part) { list.Add(part); _spokenChars += part.Length; }
                list.Add(RestWritten);
                _capped = true;
                break;
            }
            list.Add(spoken);
            _spokenChars += spoken.Length;
        }
        if (list.Count > 0) _anySpoken = true;
        return list;
    }

    private static bool IsEnd(char c) => c is '.' or '!' or '?' or '؟' or '…' or '\n' or '؛';

    /// <summary>Just past the last sentence end that is followed by a space or the end (so «3.5» is not an end).</summary>
    private static int LastEnd(string s)
    {
        for (int i = s.Length - 1; i >= 0; i--)
            if (IsEnd(s[i]) && (i == s.Length - 1 ? false : char.IsWhiteSpace(s[i + 1]) || s[i] == '\n')) return i + 1;
        return 0;
    }

    private static IEnumerable<string> Split(string chunk)
    {
        var b = new StringBuilder();
        for (int i = 0; i < chunk.Length; i++)
        {
            b.Append(chunk[i]);
            if (IsEnd(chunk[i]) && (i == chunk.Length - 1 || char.IsWhiteSpace(chunk[i + 1])))
            {
                yield return b.ToString();
                b.Clear();
            }
        }
        if (b.Length > 0) yield return b.ToString();
    }

    private static string Cut(string s, int max)
    {
        if (s.Length <= max) return s;
        int at = s.LastIndexOf(' ', Math.Min(max, s.Length - 1));
        return (at > 0 ? s[..at] : s[..max]).TrimEnd('،', ',', ' ') + "…";
    }

    [GeneratedRegex(@"https?://\S+", RegexOptions.IgnoreCase)] private static partial Regex Url();
    [GeneratedRegex(@"```[\s\S]*?(```|$)")] private static partial Regex Code();

    /// <summary>A sentence as she says it: links become «الرابط مكتوب», code goes, markdown marks and emoji go, spaces
    /// collapse.</summary>
    public static string ForEar(string text)
    {
        var s = Code().Replace(text, " ");
        s = Url().Replace(s, "الرابط مكتوب");
        var b = new StringBuilder(s.Length);
        foreach (var r in s.EnumerateRunes())
        {
            int v = r.Value;
            if (v is '*' or '_' or '#' or '`' or '>' or '|' or '~') continue;
            if (v >= 0x1F000 || v is >= 0x2600 and <= 0x27BF || v is 0xFE0F or 0x200D || v is >= 0x2190 and <= 0x21FF || v is >= 0x2B00 and <= 0x2BFF) continue;
            if (Rune.IsControl(r) && v != '\n') continue;
            b.Append(v == '\n' ? " " : r.ToString());
        }
        return string.Join(' ', b.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries)).Trim();
    }
}

/// <summary>0.23 spec §10.2: when she talks aloud. He spoke → she answers aloud too; he typed → in writing only. Her own
/// lines (a reminder, a feeling) aloud only when nothing says quiet: never hushed, in fullscreen, while a video plays,
/// on a call, in his quiet hours or during the adhan. Pure.</summary>
public static class VoiceRoute
{
    public static bool ReplyAloud(bool heardByVoice) => heardByVoice;

    public static bool OwnLineAloud(bool hushed, bool fullscreen, bool videoPlaying, bool cameraMic, bool quietHours, bool adhan) =>
        !hushed && !fullscreen && !videoPlaying && !cameraMic && !quietHours && !adhan;
}
