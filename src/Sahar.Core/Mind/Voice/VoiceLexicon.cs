using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Text;

namespace Sahar.Core.Mind.Voice;

/// <summary>A word he corrected: what she heard, what he meant, how often.</summary>
public sealed record Correction(string Heard, string Meant, int Count);

/// <summary>The learning file's content (spec §10.4): his words with counts, the names he uses, his corrections.</summary>
public sealed record LexiconData
{
    public int Version { get; set; } = 1;
    public Dictionary<string, int> Words { get; set; } = [];
    public List<string> Names { get; set; } = [];
    public List<Correction> Corrections { get; set; } = [];
}

/// <summary>
/// 0.23 «التعلّم» (spec §10.4): what she learns from his recordings' transcripts and his corrections — his vocabulary and
/// dialect forms (word counts), the names he uses, the words she got wrong and what he meant. It is a separate file:
/// «امسح التسجيلات» deletes the audio only and leaves this. It becomes the whisper prompt (<see cref="Prompt"/>): her
/// name first, then his names, his corrected words, his most used words. Never logged. Pure.
/// </summary>
public sealed class VoiceLexicon(LexiconData? data = null)
{
    public const int MaxWords = 2000, MaxNames = 50, MaxCorrections = 200, PromptMax = 350;   // 25/12: whisper reads the last 224 tokens of it, about this much Arabic; it was 600, and its head was lost
    public LexiconData Data { get; } = data ?? new LexiconData();

    private static readonly HashSet<string> Stop = new(StringComparer.Ordinal)
    {
        "في", "من", "على", "عن", "الى", "الي", "انا", "انت", "هو", "هي", "يا", "و", "او", "ما", "لا", "هاد", "هيك", "شو", "كيف", "ليش",
        "متل", "بس", "كمان", "هلق", "عم", "رح", "يلي", "اللي", "مع", "بدي", "بدك", "ان", "انو", "اذا", "the", "a", "an", "to", "of",
        "and", "or", "is", "it", "in", "on", "for",
    };

    /// <summary>His words from one transcript (Arabic and Latin words of 2+ letters, not the small common ones).</summary>
    public void LearnTranscript(string? text)
    {
        foreach (var w in Words(text))
        {
            if (Stop.Contains(ArabicFold.Fold(w))) continue;
            Data.Words[w] = Data.Words.GetValueOrDefault(w) + 1;
        }
        Prune();
    }

    /// <summary>He typed the line again right after she heard it: the words that differ are her mistakes.</summary>
    public int LearnCorrection(string heard, string typed)
    {
        var pairs = Voice.Corrections.Diff(heard, typed);
        foreach (var (h, m) in pairs)
        {
            int i = Data.Corrections.FindIndex(c => c.Heard == h && c.Meant == m);
            if (i >= 0) Data.Corrections[i] = Data.Corrections[i] with { Count = Data.Corrections[i].Count + 1 };
            else Data.Corrections.Add(new Correction(h, m, 1));
            Data.Words[m] = Data.Words.GetValueOrDefault(m) + 2;
        }
        if (Data.Corrections.Count > MaxCorrections)
            Data.Corrections = Data.Corrections.OrderByDescending(c => c.Count).Take(MaxCorrections).ToList();
        Prune();
        return pairs.Count;
    }

    public void AddName(string? name)
    {
        var n = name?.Trim();
        if (string.IsNullOrEmpty(n) || n.Length > 40 || Data.Names.Contains(n, StringComparer.Ordinal)) return;
        Data.Names.Insert(0, n);
        if (Data.Names.Count > MaxNames) Data.Names.RemoveRange(MaxNames, Data.Names.Count - MaxNames);
    }

    /// <summary>25/12: words of his dialect, so whisper writes what he says and not the standard language. Measured on his 60 recordings with the larger model:
    /// words wrong 0.59 → 0.47, letters 0.30 → 0.23.</summary>
    public const string Syrian = "شو، هلق، بدي، هيك، لسا، كتير، منيح، ليش، رح، عم، مو، هاد، هي، إنو، يلي، شوي، هون، وين، قديش، إيمت، بكرا، مبارح، افتحيلي، سكري، ذكريني، حطيلي، دوريلي، وقفي، شغليلي، احكيلي";

    /// <summary>Whisper's prompt: «سحر»، his names، what he meant when she misheard، his most used words — at most
    /// <see cref="PromptMax"/> characters.</summary>
    public string Prompt()
    {
        var parts = new List<string> { HerName.Plain };
        void Add(string w)
        {
            if (w.Length == 0 || parts.Contains(w, StringComparer.Ordinal)) return;
            parts.Add(w);
        }
        foreach (var n in Data.Names) Add(n);
        foreach (var c in Data.Corrections.OrderByDescending(c => c.Count)) Add(c.Meant);
        foreach (var (w, _) in Data.Words.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal)) Add(w);
        var b = new System.Text.StringBuilder();
        foreach (var p in parts)
        {
            var next = b.Length == 0 ? p : "، " + p;
            if (b.Length + next.Length > PromptMax - Syrian.Length - 2) break;
            b.Append(next);
        }
        return b.Append("، ").Append(Syrian).ToString();
    }

    /// <summary>Her text corrected by what she learned (whole words only).</summary>
    public string Fix(string text)
    {
        if (Data.Corrections.Count == 0) return text;
        var map = Data.Corrections.GroupBy(c => c.Heard).ToDictionary(g => g.Key, g => g.OrderByDescending(c => c.Count).First().Meant, StringComparer.Ordinal);
        return string.Join(' ', text.Split(' ').Select(w => map.TryGetValue(w, out var m) ? m : w));
    }

    private void Prune()
    {
        if (Data.Words.Count <= MaxWords) return;
        Data.Words = Data.Words.OrderByDescending(kv => kv.Value).ThenBy(kv => kv.Key, StringComparer.Ordinal).Take(MaxWords)
            .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
    }

    internal static IEnumerable<string> Words(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) yield break;
        foreach (var raw in text.Split((char[])[' ', '\n', '\t', '،', ',', '.', '!', '?', '؟', '؛', ';', ':', '"', '«', '»', '(', ')'], StringSplitOptions.RemoveEmptyEntries))
        {
            var w = new string(raw.Where(c => char.IsLetter(c) || c is >= 'ً' and <= 'ْ').ToArray());
            if (w.Count(char.IsLetter) >= 2 && w.Length <= 30) yield return w;
        }
    }

    public string Serialize() => JsonSerializer.Serialize(Data, LexiconJson.Default.LexiconData);

    public static VoiceLexicon Parse(string? json, Action? bad = null)
    {
        if (string.IsNullOrWhiteSpace(json)) return new();
        try
        {
            var d = JsonSerializer.Deserialize(json, LexiconJson.Default.LexiconData);
            if (d is null) return new();
            d.Words = (d.Words ?? []).Where(kv => kv.Key.Length is > 0 and <= 30 && kv.Value > 0).ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
            d.Names = (d.Names ?? []).Where(n => n is { Length: > 0 and <= 40 }).Take(MaxNames).ToList();
            d.Corrections = (d.Corrections ?? []).Where(c => c is { Heard.Length: > 0 and <= 30, Meant.Length: > 0 and <= 30, Count: > 0 }).Take(MaxCorrections).ToList();
            return new(d);
        }
        catch (JsonException) { bad?.Invoke(); return new(); }
    }
}

/// <summary>0.23: a line he typed right after a voice line, when it is that line set right.</summary>
public static class Corrections
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(2);

    /// <summary>Is <paramref name="typed"/> his correction of <paramref name="heard"/>? Within <see cref="Window"/>, not the
    /// same line, and at least half of the words the same.</summary>
    public static bool IsCorrection(string heard, string typed, TimeSpan since)
    {
        if (since > Window || since < TimeSpan.Zero) return false;
        var a = Tokens(heard);
        var b = Tokens(typed);
        if (a.Count == 0 || b.Count == 0 || a.SequenceEqual(b)) return false;
        int same = Lcs(a, b).Count;
        return same * 2 >= Math.Max(a.Count, b.Count);
    }

    /// <summary>The single-word swaps between the two lines (aligned by their common words): (heard, meant), at most 3.</summary>
    public static IReadOnlyList<(string Heard, string Meant)> Diff(string heard, string typed)
    {
        var a = Tokens(heard);
        var b = Tokens(typed);
        var common = Lcs(a, b);
        var pairs = new List<(string, string)>();
        int i = 0, j = 0;
        foreach (var (ci, cj) in common.Append((a.Count, b.Count)))
        {
            if (ci - i == 1 && cj - j == 1 && a[i] != b[j]) pairs.Add((a[i], b[j]));
            i = ci + 1;
            j = cj + 1;
        }
        return pairs.Count <= 3 ? pairs : [];
    }

    private static List<string> Tokens(string s) => VoiceLexicon.Words(s).ToList();

    private static List<(int, int)> Lcs(List<string> a, List<string> b)
    {
        var dp = new int[a.Count + 1, b.Count + 1];
        for (int x = a.Count - 1; x >= 0; x--)
            for (int y = b.Count - 1; y >= 0; y--)
                dp[x, y] = ArabicFold.Fold(a[x]) == ArabicFold.Fold(b[y]) ? dp[x + 1, y + 1] + 1 : Math.Max(dp[x + 1, y], dp[x, y + 1]);
        var list = new List<(int, int)>();
        int i = 0, j = 0;
        while (i < a.Count && j < b.Count)
        {
            if (ArabicFold.Fold(a[i]) == ArabicFold.Fold(b[j])) { list.Add((i, j)); i++; j++; }
            else if (dp[i + 1, j] >= dp[i, j + 1]) i++;
            else j++;
        }
        return list;
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(LexiconData))]
internal sealed partial class LexiconJson : JsonSerializerContext;
