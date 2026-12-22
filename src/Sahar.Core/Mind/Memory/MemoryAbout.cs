using System.Globalization;
using Sahar.Core.Mind.Online;

namespace Sahar.Core.Mind.Memory;

/// <summary>2هـ-2 Task 3: «انسي إنو…» finds what he means, «شو بتعرفي عني عن…؟» says what, when and from where. Pure over the store.</summary>
public static class MemoryAbout
{
    public const int Most = 8;

    /// <summary>The items whose own words are at least half shared by <paramref name="text"/>, best
    /// first. Counted on the item's side, so the words of his ask («انسي إني…») never count against it; one shared small word («مع»)
    /// in a longer item is not what he meant. The caller strikes only a top that stands alone.</summary>
    private static IReadOnlyList<(string Id, double Score)> Match(IReadOnlyList<(string Id, string Text)> items, string text)
    {
        var want = MindStore.Words(text);
        return [.. items
            .Select(x => (x.Id, Words: MindStore.Words(x.Text)))
            .Select(x => (x.Id, x.Words.Count, Score: (double)MindStore.Overlap(want, x.Words)))
            .Where(x => x.Score > 0 && x.Score * 2 >= x.Count).Select(x => (x.Id, x.Score)).OrderByDescending(x => x.Score)];
    }

    public enum ForgetPick { None, Many, One }

    /// <summary>«انسي إنو…» by meaning (the same items as <see cref="Match"/>): one alone on top by <see cref="MemoryMeaning.Margin"/>, else
    /// «which one?», else none. No meaning this time → today's word rule (a tie on top is «which one?»).
    /// 1أ: what he confirmed first; a proposal still waiting for him only when nothing confirmed fits (it never takes the strike, or a
    /// «which one?», from what she really knows).</summary>
    public static async Task<(ForgetPick Pick, string? Id, bool Meaning)> PickAsync(IMindStore s, string text, MemoryMeaning? meaning, CancellationToken ct)
    {
        var profile = s.Profile().ToLookup(i => i.ShapesHer, i => (i.Id, i.Text));
        var known = await PickAsync([.. profile[true], .. s.Memories().Select(m => (m.Id, m.Text))], text, meaning, ct);
        if (known.Pick == ForgetPick.None && profile[false].Any()) return await PickAsync([.. profile[false]], text, meaning, ct);
        if (known.Id is not { } id) return known;
        // A proposal that shares more of his words than the one picked: he may mean that one, so she asks.
        var want = MindStore.Words(text);
        int Shared(string s) => MindStore.Overlap(want, MindStore.Words(s));
        int picked = Shared(profile[true].Concat(s.Memories().Select(m => (m.Id, m.Text))).First(i => i.Id == id).Text);
        return profile[false].Any(i => Shared(i.Text) > picked) ? (ForgetPick.Many, null, known.Meaning) : known;
    }

    private static async Task<(ForgetPick Pick, string? Id, bool Meaning)> PickAsync(IReadOnlyList<(string Id, string Text)> items, string text, MemoryMeaning? meaning, CancellationToken ct)
    {
        var ranked = meaning is null ? null : await meaning.RankAsync(text, items, ct);
        if (ranked is not null)
            return ranked.Count == 0 || ranked[0].Score < MemoryMeaning.Min ? (ForgetPick.None, null, true)
                : ranked.Count > 1 && ranked[0].Score - ranked[1].Score < MemoryMeaning.Margin ? (ForgetPick.Many, null, true)   // the runner-up even under Min
                : (ForgetPick.One, ranked[0].Id, true);
        var found = Match(items, text);
        return found.Count == 0 ? (ForgetPick.None, null, false)
            : found.Count(f => f.Score == found[0].Score) > 1 ? (ForgetPick.Many, null, false)
            : (ForgetPick.One, found[0].Id, false);
    }

    /// <summary>«شو بتعرفي عن…» by meaning: the same rows and lines as <see cref="Answer"/>, ranked by her search model; no meaning this
    /// time → <see cref="Answer"/> itself. Count = the lines shown.</summary>
    public static async Task<(string Text, bool Meaning, int Count)> AnswerAsync(IMindStore s, string topic, bool online,
        MemoryMeaning? meaning, CancellationToken ct)
    {
        var rows = Rows(s, online);
        var ranked = meaning is null ? null : await meaning.RankAsync(topic, [.. rows.Select(r => (r.Id, r.Text))], ct);
        if (ranked is null)
        {
            var text = Answer(s, topic, online);
            return (text, false, text == MemoryLines.AboutNone ? 0 : text.Count(c => c == '\n'));
        }
        var byId = rows.ToDictionary(r => r.Id, StringComparer.Ordinal);
        var shown = ranked.Where(r => r.Score >= MemoryMeaning.Min).Take(Most).Select(r => byId[r.Id]).ToList();
        return shown.Count == 0 ? (MemoryLines.AboutNone, true, 0) : (Lines(shown), true, shown.Count);
    }

    private static List<(string Id, string Text, DateTimeOffset At, string Src)> Rows(IMindStore s, bool online)
    {
        IEnumerable<ProfileItem> profile = s.Profile().Where(i => i.ShapesHer);
        IEnumerable<MemoryItem> memories = s.Memories().Where(m => m.IsLive);
        if (online) { profile = OnlinePolicy.Profile(profile); memories = OnlinePolicy.Memories(memories); }
        return [.. profile.Select(i => (i.Id, i.Text, At: i.ConfirmedAt ?? i.CreatedAt, Src: Word(i)))
            .Concat(memories.Select(m => (m.Id, m.Text, At: m.ConfirmedAt ?? m.At, Src: Word(m.Source))))];
    }

    private static string Lines(IEnumerable<(string Id, string Text, DateTimeOffset At, string Src)> rows) =>
        string.Join('\n', rows.Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.Text.Replace('\n', ' ')} (انحفظت {r.At.Day}/{r.At.Month}، من {r.Src})")))
        + "\n" + MemoryLines.AboutTail;

    /// <summary>Up to <see cref="Most"/> live confirmed items, the topic's closest first, one per line with when and from where.
    /// <paramref name="online"/>: only what may leave the laptop (confirmed, not sensitive). Only items that share a word with the topic.</summary>
    public static string Answer(IMindStore s, string topic, bool online)
    {
        var want = MindStore.Words(topic);
        var rows = Rows(s, online)
            .Select(r => (Row: r, Score: MindStore.Overlap(want, MindStore.Words(r.Text)))).Where(r => r.Score > 0)   // «يلي إلها علاقة» (spec §5.3)
            .OrderByDescending(r => r.Score).ThenByDescending(r => r.Row.At).Take(Most).Select(r => r.Row).ToList();
        return rows.Count == 0 ? MemoryLines.AboutNone : Lines(rows);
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
