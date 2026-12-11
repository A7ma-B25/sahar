using System.Globalization;
using Sahar.Core.Mind.Online;

namespace Sahar.Core.Mind.Memory;

/// <summary>2هـ-2 Task 3: «انسي إنو…» finds what he means, «شو بتعرفي عني عن…؟» says what, when and from where. Pure over the store.</summary>
public static class MemoryAbout
{
    public const int Most = 8;

    /// <summary>His live confirmed items (profile and memories) whose own words are at least half shared by <paramref name="text"/>, best
    /// first. Counted on the item's side, so the words of his ask («انسي إني…») never count against it; one shared small word («مع»)
    /// in a longer item is not what he meant. The caller strikes only a top that stands alone.</summary>
    public static IReadOnlyList<(string Id, double Score)> Match(IMindStore s, string text)
    {
        var want = MindStore.Words(text);
        return [.. s.Profile().Select(i => (i.Id, i.Text))
            .Concat(s.Memories().Select(m => (m.Id, m.Text)))
            .Select(x => (x.Id, Words: MindStore.Words(x.Text)))
            .Select(x => (x.Id, x.Words.Count, Score: (double)MindStore.Overlap(want, x.Words)))
            .Where(x => x.Score > 0 && x.Score * 2 >= x.Count).Select(x => (x.Id, x.Score)).OrderByDescending(x => x.Score)];
    }

    /// <summary>Up to <see cref="Most"/> live confirmed items, the topic's closest first, one per line with when and from where.
    /// <paramref name="online"/>: only what may leave the laptop (confirmed, not sensitive). Only items that share a word with the topic.</summary>
    public static string Answer(IMindStore s, string topic, bool online, Func<DateTimeOffset> now)
    {
        _ = now;
        IEnumerable<ProfileItem> profile = s.Profile().Where(i => i.ShapesHer);
        IEnumerable<MemoryItem> memories = s.Memories().Where(m => m.IsLive);
        if (online) { profile = OnlinePolicy.Profile(profile); memories = OnlinePolicy.Memories(memories); }
        var want = MindStore.Words(topic);
        var rows = profile.Select(i => (i.Text, At: i.ConfirmedAt ?? i.CreatedAt, Src: Word(i)))
            .Concat(memories.Select(m => (m.Text, At: m.ConfirmedAt ?? m.At, Src: Word(m.Source))))
            .Select(r => (r.Text, r.At, r.Src, Score: MindStore.Overlap(want, MindStore.Words(r.Text)))).Where(r => r.Score > 0)   // «يلي إلها علاقة» (spec §5.3)
            .OrderByDescending(r => r.Score).ThenByDescending(r => r.At).Take(Most).ToList();
        if (rows.Count == 0) return MemoryLines.AboutNone;
        var lines = rows.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.Text.Replace('\n', ' ')} (انحفظت {r.At.Day}/{r.At.Month}، من {r.Src})"));
        return string.Join('\n', lines) + "\n" + MemoryLines.AboutTail;
    }

    private static string Word(ProfileItem i) => i.Sources.Count == 0 ? Word((ItemSourceKind?)null)
        : i.Sources.MinBy(x => x.At)!.Kind switch
        {
            LearnSource.Chats => Word(ItemSourceKind.Chat), LearnSource.Imports => Word(ItemSourceKind.Import),
            LearnSource.Examples => Word(ItemSourceKind.Example), _ => Word((ItemSourceKind?)null),
        };

    private static string Word(ItemSourceKind? k) => k switch
    {
        ItemSourceKind.Chat => "محادثة", ItemSourceKind.Import => "استيراد", ItemSourceKind.Example => "مثال", ItemSourceKind.ByHand => "إيدك", _ => "ما معروف",
    };
}
