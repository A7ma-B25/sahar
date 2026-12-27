using System.Security.Cryptography;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Chat;

namespace Sahar.Core.Mind.Memory;

/// <summary>
/// The Mind's personal store (plan 0.14 Task B1; spec §7.2, §7.3, §7.8) over <see cref="SecretBox"/>: the profile with
/// its lifecycle (proposed → confirmed / edited, rejected kept as a hash only), the confirmed memories, his style
/// samples and what he listened to. Every call reads, changes and writes under the box's mutex, so the settings app and
/// the Mind can both write and nothing is cached across calls (a «انسي كل شي» in one is seen at once by the other).
/// Consent is read per call (<see cref="LearnConsent"/>, Ruling 3); confidence comes from <see cref="ConfidenceRule"/>,
/// never from the model. Never logs.
/// </summary>
public sealed class MindStore(SecretBox box, Func<DateTimeOffset> now, Func<LearnConsent> consent, Func<int>? episodeDays = null) : IMindStore
{
    public const int MaxMemories = 2000, MaxProfile = 500, MaxSamples = 1000, MaxListens = 2000;
    public const int MaxItemChars = 200, MaxSnippet = 80, MaxSampleChars = 400, MaxSources = 20;
    private const string StoreFile = "store", StyleFile = "style", MusicFile = "music";

    public SecretBox Box => box;
    /// <summary>Ok / Empty / Locked (his key cannot be opened: nothing is written) / Recovered (a damaged file kept aside).</summary>
    public StoreStatus Status => box.Status();

    // ---- the profile ----

    public IReadOnlyList<ProfileItem> Profile() =>
        Read(StoreFile, MemoryJson.Default.StoreData, () => new StoreData()).Profile.Select(r => r.Item).Where(i => i.IsLive).OrderByDescending(i => i.CreatedAt).ToList();

    public ProfileItem? Propose(string text, ProfileCategory category, ItemSource source, Sensitivity sensitive)
    {
        text = Clean(text, MaxItemChars);
        if (text.Length == 0 || !consent().Allows(source.Kind)) return null;
        sensitive = Safety.Sensitive.Stricter(sensitive, Safety.Sensitive.Check(text));
        var hash = Hash(text);
        return Change(StoreFile, MemoryJson.Default.StoreData, () => new StoreData(), d =>
        {
            if (d.Rejected.Contains(hash)) return null;
            var at = now();
            var src = source with { Snippet = sensitive == Sensitivity.None && source.Snippet is { } s ? Clip(Clean(Import.Scrub.Clean(s), MaxSnippet)) : null };
            if (d.Profile.Any(r => !r.Item.IsLive && r.Hashes.Contains(hash))) return null;   // struck: no silent comeback, he restores it
            var row = d.Profile.FirstOrDefault(r => r.Hashes.Contains(hash));
            if (row is null)
            {
                row = new ProfileRow(new ProfileItem(NewId(), text, category, [src], ConfidenceRule.Of([src], at), ItemStatus.Proposed, sensitive, at), [hash]);
                d.Profile.Add(row);
            }
            else
            {
                var sources = row.Item.Sources.Append(src).TakeLast(MaxSources).ToList();
                row.Item = row.Item with
                {
                    Sources = sources, Confidence = ConfidenceRule.Of(sources, at),
                    Sensitive = Safety.Sensitive.Stricter(row.Item.Sensitive, sensitive),
                };
            }
            PruneProfile(d);
            return row.Item;
        });
    }

    public bool Confirm(string id) =>
        Change(StoreFile, MemoryJson.Default.StoreData, () => new StoreData(), d => ConfirmIn(d, id, now()));

    private static bool ConfirmIn(StoreData d, string id, DateTimeOffset at)
    {
        if (d.Profile.FirstOrDefault(r => r.Item.Id == id && r.Item.IsLive) is { } row)
        {
            row.Item = row.Item with { Status = row.Item.Status == ItemStatus.Edited ? ItemStatus.Edited : ItemStatus.Confirmed, ConfirmedAt = at };   // his edit stays his edit
            return true;
        }
        int i = d.Memories.FindIndex(m => m.Id == id && m.IsLive);   // «إي، لسّا»
        if (i < 0) return false;
        d.Memories[i] = d.Memories[i] with { ConfirmedAt = at };
        return true;
    }

    /// <summary>What a box fix saw of one item: its words (normalised), its status and whether it is sensitive. A change of any of
    /// the three after the question was built makes the fix refuse.</summary>
    internal static string Seen(string text, string status, Sensitivity marked) =>
        Hash(text) + "|" + status + "|" + (marked != Sensitivity.None || Safety.Sensitive.Check(text) != Sensitivity.None ? "s" : "-");

    public bool ApplyFix(IReadOnlyDictionary<string, string> seen, IReadOnlyList<string> strike, IReadOnlyList<string> confirm, StruckBy by)
    {
        bool? done;
        try
        {
            done = Change<StoreData, bool?>(StoreFile, MemoryJson.Default.StoreData, () => new StoreData(), d =>
            {
                var ids = strike.Concat(confirm).Distinct().ToList();
                foreach (var id in ids)   // every target, checked under this one lock, before anything moves
                {
                    string? have = d.Profile.FirstOrDefault(r => r.Item.Id == id && r.Item.IsLive) is { } p ? Seen(p.Item.Text, p.Item.Status.ToString(), p.Item.Sensitive)
                        : d.Memories.FirstOrDefault(m => m.Id == id && m.IsLive) is { } m ? Seen(m.Text, "m", m.Sensitive) : null;
                    if (have is null || !seen.TryGetValue(id, out var want) || want != have) return false;
                }
                var at = now();
                foreach (var id in strike) StrikeIn(d, id, by, at);
                foreach (var id in confirm) ConfirmIn(d, id, at);
                return true;   // the one write follows; a write that fails leaves the file as it was
            }, failed: null);
        }
        catch (UnauthorizedAccessException) { done = null; }   // nothing was written
        // false is «changed since»; a store that could not be read or written is not that: it throws (IO), nothing was written
        return done ?? throw new MindStoreException("failed");
    }

    public bool Edit(string id, string text)
    {
        text = Clean(text, MaxItemChars);
        if (text.Length == 0) return false;
        return Update(id, (r, at) =>
        {
            r.Item = r.Item with { Text = text, Status = ItemStatus.Edited, ConfirmedAt = at };
            var h = Hash(text);
            if (!r.Hashes.Contains(h)) r.Hashes.Add(h);
        });
    }

    /// <summary>«لا»: struck (kept in the archive), and its words stay blocked so she never proposes them again.</summary>
    public bool Reject(string id) =>
        Change(StoreFile, MemoryJson.Default.StoreData, () => new StoreData(), d =>
        {
            var row = d.Profile.FirstOrDefault(r => r.Item.Id == id && r.Item.IsLive);
            if (row is null) return false;
            row.Item = row.Item with { Status = ItemStatus.Rejected };
            foreach (var h in row.Hashes) if (!d.Rejected.Contains(h)) d.Rejected.Add(h);
            if (d.Rejected.Count > 5000) d.Rejected.RemoveRange(0, d.Rejected.Count - 5000);
            return StrikeIn(d, id, StruckBy.Him, now());
        });

    /// <summary>Deleting an item he once kept: struck, dated, restorable; her proposing it again is blocked by <see cref="Propose"/>.</summary>
    public bool Delete(string id) => Strike(id, StruckBy.Him);

    public bool Strike(string id, StruckBy by) =>
        Change(StoreFile, MemoryJson.Default.StoreData, () => new StoreData(), d => StrikeIn(d, id, by, now()));

    public bool Restore(string id) =>
        Change(StoreFile, MemoryJson.Default.StoreData, () => new StoreData(), d =>
        {
            if (d.Profile.FirstOrDefault(r => r.Item.Id == id && !r.Item.IsLive) is { } row)
            {
                var back = row.Item with { StruckAt = null, StruckBy = null };
                if (back.Status == ItemStatus.Rejected)
                {
                    back = back with { Status = ItemStatus.Proposed, CreatedAt = now() };   // so the cap cannot take what he just brought back
                      // «بيرجع اقتراح وبينشال المنع»
                    d.Rejected.RemoveAll(row.Hashes.Contains);
                }
                row.Item = back;
                return true;
            }
            int i = d.Memories.FindIndex(m => m.Id == id && !m.IsLive);
            if (i < 0) return false;
            d.Memories[i] = d.Memories[i] with { StruckAt = null, StruckBy = null };
            return true;
        });

    /// <summary>0.41 «امسح نهائياً»: removes one struck profile row or struck memory for good (the file is written again without it).
    /// A live item is never removed here; a rejected item's hashes stay in <see cref="StoreData.Rejected"/>, so she never
    /// proposes it again. false = live, not there, or the store refused.</summary>
    public bool Purge(string id) =>
        Change(StoreFile, MemoryJson.Default.StoreData, () => new StoreData(),
            d => d.Profile.RemoveAll(r => r.Item.Id == id && !r.Item.IsLive) + d.Memories.RemoveAll(m => m.Id == id && !m.IsLive) > 0);

    /// <summary>0.41 «فضّي الأرشيف», the confirmation: what <see cref="PurgeArchive"/> would remove (the same rule): struck profile
    /// rows and memories, and the writing samples and songs that are struck or hidden by the days.</summary>
    public PurgeCounts Purgeable()
    {
        var cut = Cut();
        var d = Read(StoreFile, MemoryJson.Default.StoreData, () => new StoreData());
        return new(d.Profile.Count(r => !r.Item.IsLive) + d.Memories.Count(m => !m.IsLive),
            Read(StyleFile, MemoryJson.Default.StyleData, () => new StyleData()).Samples.Count(x => !Shown(x, cut)),
            Read(MusicFile, MemoryJson.Default.MusicData, () => new MusicData()).Listens.Count(x => !Shown(x, cut)));
    }

    /// <summary>0.41 «فضّي الأرشيف»: removes for good what <see cref="Purgeable"/> counts. Null = a file refused (what an
    /// earlier file already removed stays removed).</summary>
    public PurgeCounts? PurgeArchive()
    {
        var cut = Cut();   // once, and before the lock: it reads her settings
        int items = Change(StoreFile, MemoryJson.Default.StoreData, () => new StoreData(),
            d => d.Profile.RemoveAll(r => !r.Item.IsLive) + d.Memories.RemoveAll(m => !m.IsLive), -1);
        if (items < 0) return null;
        int samples = Change(StyleFile, MemoryJson.Default.StyleData, () => new StyleData(), d => d.Samples.RemoveAll(x => !Shown(x, cut)), -1);
        if (samples < 0) return null;
        int listens = Change(MusicFile, MemoryJson.Default.MusicData, () => new MusicData(), d => d.Listens.RemoveAll(x => !Shown(x, cut)), -1);
        return listens < 0 ? null : new(items, samples, listens);
    }

    public IReadOnlyList<ArchivedItem> Archive()
    {
        var d = Read(StoreFile, MemoryJson.Default.StoreData, () => new StoreData());
        return d.Profile.Select(r => r.Item).Where(i => !i.IsLive)
            .Select(i => new ArchivedItem(i.Id, i.Text, false, i.StruckAt!.Value, i.StruckBy ?? StruckBy.Him, i.Status == ItemStatus.Rejected))
            .Concat(d.Memories.Where(m => !m.IsLive).Select(m => new ArchivedItem(m.Id, m.Text, true, m.StruckAt!.Value, m.StruckBy ?? StruckBy.Him, false)))
            .OrderByDescending(a => a.StruckAt).ToList();
    }

    public IReadOnlyList<ProfileItem> ForPrompt(string line, int maxTokens)
    {
        var shaped = Profile().Where(i => i.ShapesHer).ToList();
        var want = Words(line);
        var ranked = shaped
            .Select(i => (Item: i, Score: Overlap(want, Words(i.Text))))
            .OrderByDescending(x => x.Score).ThenByDescending(x => x.Item.ConfirmedAt ?? x.Item.CreatedAt);
        var picked = new List<ProfileItem>();
        int used = 0;
        foreach (var (item, _) in ranked)
        {
            int cost = Tokens.Estimate(item.Text);
            if (used + cost > maxTokens) continue;
            used += cost;
            picked.Add(item);
        }
        return picked;
    }

    // ---- memories ----

    public IReadOnlyList<MemoryItem> Memories(string? search = null)
    {
        var all = Read(StoreFile, MemoryJson.Default.StoreData, () => new StoreData()).Memories.Where(m => m.IsLive).OrderByDescending(m => m.At);
        if (string.IsNullOrWhiteSpace(search)) return all.ToList();
        var want = ChatCommands.Normalize(search);
        var words = Words(search);
        return all.Where(m => ChatCommands.Normalize(m.Text).Contains(want, StringComparison.Ordinal) || Overlap(words, Words(m.Text)) > 0).ToList();
    }

    public MemoryItem AddMemory(string text, MemoryKind kind, Sensitivity sensitive = Sensitivity.None, ItemSourceKind? source = null)
    {
        var item = new MemoryItem(NewId(), Clean(text, MaxItemChars), kind, now(), sensitive, Source: source);
        bool kept = Change(StoreFile, MemoryJson.Default.StoreData, () => new StoreData(), d =>
        {
            d.Memories.Add(item);   // never trimmed: a memory of him is only ever struck by him (MaxMemories is no longer a cap)
            return true;
        });
        // Audit 2026-12-12: a refused write (busy, key gone, a forget under this store) is said, never a silent loss.
        return kept ? item : throw new MindStoreException("not-kept");
    }

    public bool DeleteMemory(string id) => Strike(id, StruckBy.Him);

    // ---- his style ----

    public StyleCard Style()
    {
        var cut = Cut();
        var samples = Read(StyleFile, MemoryJson.Default.StyleData, () => new StyleData()).Samples.Where(s => Shown(s, cut)).ToList();
        return StyleSummary.Card(samples);
    }

    public int AddSamples(LearnSource source, IEnumerable<string> lines)
    {
        if (!consent().Allows(source)) return 0;
        // A line about something private, or a hard moment, is never a style sample (review B4): no consent covers it.
        var clean = lines.Select(l => Clean(Import.Scrub.Clean(l), MaxSampleChars))
            .Where(l => l.Length >= 2 && Safety.Sensitive.Check(l) == Sensitivity.None && !Safety.Distress.Check(l)).ToList();
        if (clean.Count == 0) return 0;
        var cut = Cut();   // once, and before the lock: it reads her settings
        return Change(StyleFile, MemoryJson.Default.StyleData, () => new StyleData(), d =>
        {
            var at = now();
            var seen = d.Samples.Select(s => s.Hash).ToHashSet();
            int added = 0;
            foreach (var line in clean)
            {
                var h = Hash(line);
                if (!seen.Add(h)) continue;
                d.Samples.Add(new SampleRow(source, line, at, h));
                added++;
            }
            StrikeOldest(d.Samples.Where(s => Shown(s, cut)).ToList(), MaxSamples, x => d.Samples[d.Samples.IndexOf(x)] = x with { StruckAt = at, StruckBy = StruckBy.Days });
            return added;
        });
    }

    public IReadOnlyList<string> Samples(string topic, int count)
    {
        var cut = Cut();
        var samples = Read(StyleFile, MemoryJson.Default.StyleData, () => new StyleData()).Samples.Where(s => Shown(s, cut)).ToList();
        var want = Words(topic);
        return samples
            .Select((s, i) => (s.Text, Score: Overlap(want, Words(s.Text)), Order: i))
            .OrderByDescending(x => x.Score).ThenByDescending(x => x.Order)
            .Take(Math.Max(0, count)).Select(x => x.Text).ToList();
    }

    // ---- music (owner: titles + times, local only, opt-in) ----

    /// <summary>A title he played (already checked against consent by <see cref="MusicLearner"/>).</summary>
    public bool AddListen(string title, DateTimeOffset at)
    {
        if (!consent().Music) return false;
        title = Clean(title, 120);
        if (title.Length == 0) return false;
        var cut = Cut();   // once, and before the lock: it reads her settings
        return Change(MusicFile, MemoryJson.Default.MusicData, () => new MusicData(), d =>
        {
            d.Listens.Add(new ListenRow(title, at));
            StrikeOldest(d.Listens.Where(l => Shown(l, cut)).ToList(), MaxListens, x => d.Listens[d.Listens.IndexOf(x)] = x with { StruckAt = now(), StruckBy = StruckBy.Days });
            return true;
        });
    }

    /// <summary>R4: how many chat samples the days hide (not struck: raising the days brings them back); for the archive page.</summary>
    public int OldSamples()
    {
        var cut = Cut();
        return Read(StyleFile, MemoryJson.Default.StyleData, () => new StyleData()).Samples.Count(s => s.IsLive && !Shown(s, cut));
    }

    public int OldListens()
    {
        var cut = Cut();
        return Read(MusicFile, MemoryJson.Default.MusicData, () => new MusicData()).Listens.Count(l => l.IsLive && !Shown(l, cut));
    }

    public IReadOnlyList<ListenRow> Listens()
    {
        var cut = Cut();
        return Read(MusicFile, MemoryJson.Default.MusicData, () => new MusicData()).Listens.Where(l => Shown(l, cut)).ToList();
    }

    /// <summary>Every row on disk, struck or live (the full trial's proof that nothing was removed). Numbers only.</summary>
    public RowCounts RowCounts()
    {
        var d = Read(StoreFile, MemoryJson.Default.StoreData, () => new StoreData());
        return new RowCounts(d.Profile.Count, d.Memories.Count,
            Read(StyleFile, MemoryJson.Default.StyleData, () => new StyleData()).Samples.Count,
            Read(MusicFile, MemoryJson.Default.MusicData, () => new MusicData()).Listens.Count);
    }

    // ---- forget, export ----

    public void ForgetAll() => box.ForgetAll();

    public string Export()
    {
        var d = Read(StoreFile, MemoryJson.Default.StoreData, () => new StoreData());
        var cut = Cut();
        var style = Read(StyleFile, MemoryJson.Default.StyleData, () => new StyleData());
        style = new StyleData { Samples = style.Samples.Where(s => Shown(s, cut)).ToList() };
        var music = Read(MusicFile, MemoryJson.Default.MusicData, () => new MusicData());
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms, new JsonWriterOptions { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }))
        {
            w.WriteStartObject();
            w.WriteString("exportedAt", now());
            w.WriteString("note", $"ذاكرة {HerName.Plain} عنك. هالملف مش مقفول: خليه بمكان أمين.");
            w.WriteStartArray("profile");
            foreach (var i in d.Profile.Select(r => r.Item))
            {
                w.WriteStartObject();
                w.WriteString("text", i.Text);
                w.WriteString("category", i.Category.ToString());
                w.WriteString("status", i.Status.ToString());
                w.WriteString("confidence", i.Confidence.ToString());
                w.WriteString("sensitive", i.Sensitive.ToString());
                w.WriteString("createdAt", i.CreatedAt);
                if (i.ConfirmedAt is { } c) w.WriteString("confirmedAt", c);
                if (i.StruckAt is { } sa) { w.WriteString("struckAt", sa); w.WriteString("by", (i.StruckBy ?? StruckBy.Him).ToString()); }
                w.WriteStartArray("sources");
                foreach (var s in i.Sources)
                {
                    w.WriteStartObject();
                    w.WriteString("kind", s.Kind.ToString());
                    w.WriteString("at", s.At);
                    if (s.Snippet is { } sn && s.At >= cut) w.WriteString("snippet", sn);
                    w.WriteEndObject();
                }
                w.WriteEndArray();
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("memories");
            foreach (var m in d.Memories)
            {
                w.WriteStartObject();
                w.WriteString("text", m.Text);
                w.WriteString("kind", m.Kind.ToString());
                w.WriteString("at", m.At);
                if (m.StruckAt is { } sa) { w.WriteString("struckAt", sa); w.WriteString("by", (m.StruckBy ?? StruckBy.Him).ToString()); }
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteString("style", StyleSummary.Card(style.Samples).SummaryAr);
            w.WriteStartArray("samples");
            foreach (var s in style.Samples)
            {
                w.WriteStartObject();
                w.WriteString("source", s.Source.ToString());
                w.WriteString("text", s.Text);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteStartArray("listened");
            foreach (var l in music.Listens.Where(l => Shown(l, cut)))
            {
                w.WriteStartObject();
                w.WriteString("title", l.Title);
                w.WriteString("at", l.At);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            w.WriteEndObject();
        }
        return Encoding.UTF8.GetString(ms.ToArray());
    }

    // ---- inside ----

    private bool Update(string id, Action<ProfileRow, DateTimeOffset> change) =>
        Change(StoreFile, MemoryJson.Default.StoreData, () => new StoreData(), d =>
        {
            var row = d.Profile.FirstOrDefault(r => r.Item.Id == id && r.Item.IsLive);
            if (row is null) return false;
            change(row, now());
            return true;
        });

    private static bool StrikeIn(StoreData d, string id, StruckBy by, DateTimeOffset at)
    {
        if (d.Profile.FirstOrDefault(r => r.Item.Id == id && r.Item.IsLive) is { } row)
        {
            row.Item = row.Item with { StruckAt = at, StruckBy = by };
            return true;
        }
        int i = d.Memories.FindIndex(m => m.Id == id && m.IsLive);
        if (i < 0) return false;
        d.Memories[i] = d.Memories[i] with { StruckAt = at, StruckBy = by };
        return true;
    }

    /// <summary>The ONE removal left (R3, spec §5.1): over the cap, only live suggestions he has not accepted go, oldest first.
    /// Only live proposals count against the cap; confirmed, edited and struck rows never count and never go.
    /// ponytail: a store with no proposals grows without bound; a size cap with his word if it ever matters.</summary>
    private static void PruneProfile(StoreData d)
    {
        while (d.Profile.Count(r => r.Item.IsLive && r.Item.Status == ItemStatus.Proposed) > MaxProfile)
            d.Profile.Remove(d.Profile.Where(r => r.Item.IsLive && r.Item.Status == ItemStatus.Proposed).MinBy(r => r.Item.CreatedAt)!);
    }

    /// <summary>Strikes (<see cref="StruckBy.Days"/>) the oldest of <paramref name="live"/> (oldest first) beyond <paramref name="max"/>.</summary>
    private static void StrikeOldest<T>(List<T> live, int max, Action<T> strike)
    {
        for (int i = 0; i < live.Count - max; i++) strike(live[i]);
    }

    private T Read<T>(string name, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> info, Func<T> empty)
    {
        return Parse(box.Read(name), info) ?? empty();
    }

    /// <summary>Read, change, write in one hold of the lock. Refused (<paramref name="failed"/>) when the key cannot be
    /// opened, the other writer holds the lock, or a forget happened under this store; a damaged file is kept aside
    /// first, never written over.</summary>
    private TResult Change<T, TResult>(string name, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> info, Func<T> empty, Func<T, TResult> change, TResult failed = default!)
    {
        try
        {
            using var _ = box.Lock();
            var bytes = box.ReadLocked(name, out var state);
            if (state == ReadState.KeyLocked) return failed;
            var data = Parse(bytes, info);
            if (state == ReadState.Damaged || (state == ReadState.Ok && data is null)) box.KeepAside(name);
            data ??= empty();
            var result = change(data);
            box.WriteLocked(name, JsonSerializer.SerializeToUtf8Bytes(data, info));
            return result;
        }
        catch (MindStoreException) { return failed; }
    }

    private DateTimeOffset Cut() => now().AddDays(-Math.Clamp(episodeDays?.Invoke() ?? 30, 1, 3650));

    /// <summary>«خلّي حكينا» (MindEpisodeDays), R4: the words of their chats and what he played past the days are hidden at read
    /// time, never struck or removed, so raising the days brings them back. Examples and imports are not chats.
    /// <paramref name="cut"/> is <see cref="Cut"/>, read once per operation (it reads her settings).</summary>
    private static bool Shown(SampleRow s, DateTimeOffset cut) => s.IsLive && !(s.Source == LearnSource.Chats && s.At < cut);
    private static bool Shown(ListenRow l, DateTimeOffset cut) => l.IsLive && l.At >= cut;

    private static T? Parse<T>(byte[]? bytes, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> info)
    {
        if (bytes is null) return default;
        try { return JsonSerializer.Deserialize(bytes, info); }
        catch (JsonException) { return default; }
    }

    internal static string Clean(string text, int max)
    {
        var s = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return s.Length > max ? s[..max].TrimEnd() : s;
    }

    private static string Clip(string s) => s.Length > MaxSnippet ? s[..MaxSnippet] : s;

    /// <summary>The words' hash: normalised (spacing, hamza, digits, end punctuation), so the same words match.</summary>
    internal static string Hash(string text) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ChatCommands.Normalize(text))), 0, 16);

    private static string NewId() => Convert.ToHexString(RandomNumberGenerator.GetBytes(6)).ToLowerInvariant();

    /// <summary>Normalised word stems (light Arabic stemming: و/ال/بال/لل prefixes, ة → ه), two letters or more.</summary>
    internal static HashSet<string> Words(string? text)
    {
        var set = new HashSet<string>(StringComparer.Ordinal);
        if (string.IsNullOrWhiteSpace(text)) return set;
        foreach (var raw in ChatCommands.Normalize(text).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var w = raw.Trim('.', '،', ',', '!', '؟', '?', '«', '»', '"', ':', '(', ')');
            if (w.Length > 3 && w[0] == 'و') w = w[1..];
            foreach (var p in (string[])["بال", "لل", "ال"])
                if (w.Length > p.Length + 2 && w.StartsWith(p, StringComparison.Ordinal)) { w = w[p.Length..]; break; }
            if (w.EndsWith('ة')) w = w[..^1] + "ه";
            if (w.Length >= 2) set.Add(w);
        }
        return set;
    }

    internal static int Overlap(HashSet<string> a, HashSet<string> b) => a.Count == 0 || b.Count == 0 ? 0 : a.Count(b.Contains);
}

/// <summary>Spec §7.2: confidence from the number of independent recent sources, never from the model. Independent =
/// a different day or a different kind; recent = the last 60 days. High: five, or three from two kinds; Medium: three.</summary>
public static class ConfidenceRule
{
    public static readonly TimeSpan Window = TimeSpan.FromDays(60);

    public static Confidence Of(IEnumerable<ItemSource> sources, DateTimeOffset now)
    {
        var independent = sources
            .Where(s => now - s.At <= Window && s.At <= now.AddDays(1))
            .Select(s => (s.Kind, Day: DateOnly.FromDateTime(s.At.Date)))
            .Distinct().ToList();
        int n = independent.Count, kinds = independent.Select(x => x.Kind).Distinct().Count();
        return n >= 5 || (n >= 3 && kinds >= 2) ? Confidence.High : n >= 3 ? Confidence.Medium : Confidence.Low;
    }
}

/// <summary>A rough token count for budgets (Arabic and English, about three characters a token).</summary>
public static class Tokens
{
    public static int Estimate(string? text) => string.IsNullOrEmpty(text) ? 0 : (text.Length + 2) / 3;
}

/// <summary>0.41: what «فضّي الأرشيف» removes from her memory of him: struck items and memories, writing samples, songs.</summary>
public sealed record PurgeCounts(int Items, int Samples, int Listens);

public readonly record struct RowCounts(int Profile, int Memories, int Samples, int Listens)
{
    /// <summary>The TestMode pipe's reply: <c>profile=n memories=n samples=n listens=n</c>.</summary>
    public string Line() => $"profile={Profile} memories={Memories} samples={Samples} listens={Listens}";
}

public sealed class ProfileRow(ProfileItem item, List<string> hashes)
{
    public ProfileItem Item { get; set; } = item;
    /// <summary>Hashes of every wording it had (proposed and edited), so none comes back as a new proposal.</summary>
    public List<string> Hashes { get; set; } = hashes;
}

public sealed class StoreData
{
    public List<ProfileRow> Profile { get; set; } = [];
    public List<string> Rejected { get; set; } = [];
    public List<MemoryItem> Memories { get; set; } = [];
}

public sealed record SampleRow(LearnSource Source, string Text, DateTimeOffset At, string Hash, DateTimeOffset? StruckAt = null, StruckBy? StruckBy = null)
{
    [JsonIgnore] public bool IsLive => StruckAt is null;
}

public sealed class StyleData
{
    public List<SampleRow> Samples { get; set; } = [];
}

public sealed record ListenRow(string Title, DateTimeOffset At, DateTimeOffset? StruckAt = null, StruckBy? StruckBy = null)
{
    [JsonIgnore] public bool IsLive => StruckAt is null;
}

public sealed class MusicData
{
    public List<ListenRow> Listens { get; set; } = [];
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(StoreData))]
[JsonSerializable(typeof(StyleData))]
[JsonSerializable(typeof(MusicData))]
internal sealed partial class MemoryJson : JsonSerializerContext;
