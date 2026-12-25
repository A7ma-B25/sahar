using System.Text.RegularExpressions;

namespace Sahar.Core.Mind.Voice;

/// <summary>
/// 25/12 «الإملاء بأي مكان» (idea 78): a press in any program, he speaks, a press, and his words are written where the caret is. Not a request
/// to her: her brain never sees it, nothing of it is kept, learned or logged. Pure: when a recording ends by itself, and his words as written.
/// </summary>
public static partial class Dictation
{
    /// <summary>He thinks while he dictates: only a long quiet ends it for him; and the longest one.</summary>
    public static readonly TimeSpan NothingSaid = TimeSpan.FromSeconds(8), Quiet = TimeSpan.FromSeconds(15), Longest = TimeSpan.FromMinutes(3);

    /// <summary>Words of his dialect, so whisper writes it and not the standard language. Measured on his 60 recordings: words wrong 0.65 → 0.58,
    /// from his bare microphone 0.68 → 0.55.</summary>
    public const string Prompt = "شو، هلق، بدي، هيك، لسا، كتير، منيح، ليش، رح، عم، مو، هاد، هي، إنو، يلي، شوي، هون، ذكريني، افتحيلي، حطيلي.";

    public enum Next { Go, Cancel, Write }

    /// <summary>What to do after <paramref name="taken"/> of recording, the last <paramref name="quiet"/> of it without his voice.</summary>
    public static Next After(TimeSpan taken, TimeSpan quiet, bool spoke) =>
        !spoke ? taken >= NothingSaid ? Next.Cancel : Next.Go : quiet >= Quiet || taken >= Longest ? Next.Write : Next.Go;

    /// <summary>His words as they are written: one line (a new line would press Enter and send his message), without the sounds of thinking
    /// («إممم», «آآآ»); null when nobody spoke (<see cref="TalkOn.Noise"/>).</summary>
    public static string? Written(string? heard)
    {
        if (string.IsNullOrWhiteSpace(heard) || TalkOn.Noise(heard)) return null;
        var s = Hesitation().Replace(heard, " ");
        s = Spaces().Replace(s, " ").Trim();
        s = BeforeMark().Replace(s, "$1").TrimStart('،', ',', '.', '…', ' ');
        return s.Any(char.IsLetterOrDigit) ? s : null;
    }

    // «إممم»، «هممم»، «آآآ»، «إيييه»، «umm»، «uhh»: whole words only. «أم», «أمم», «آه» and «إي» are words.
    [GeneratedRegex(@"(?<![\p{L}\p{M}])(?:[اإأه]?م{3,}|[اإ]مم|[اآأ]{3,}ه?|[إا]ي{3,}ه?|u+m{2,}|u+h{2,}|h+m{2,})(?![\p{L}\p{M}])[،,.…]*", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Hesitation();

    [GeneratedRegex(@"[\s\u200e\u200f\u202a-\u202e\u2066-\u2069]+")]
    private static partial Regex Spaces();

    [GeneratedRegex(@"\s+([،,.!؟?؛:…])")]
    private static partial Regex BeforeMark();
}
