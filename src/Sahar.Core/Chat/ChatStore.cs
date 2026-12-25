using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Chat;

public enum ChatWho { Me, Her }
/// <summary>0.19: Tool = a tool's own (sanitized) words, shown as the tool's, not hers; Image / Voice = her picture or
/// voice clip (the file name in Pictures\Sahar).</summary>
/// <summary>0.27: <see cref="Research"/> = a research result card (its data in <see cref="ChatEntry.Data"/>). 0.32.1: <see cref="Find"/> = a web answer card. 2د: <see cref="Team"/> = the department's summary card.</summary>
public enum ChatLine { Text, Draft, Ask, Receipt, Tool, Image, Voice, Research, Find, Team }

/// <summary>One line in a conversation. <see cref="Answer"/> (yes | no | timeout) only for an ask.</summary>
public sealed record ChatEntry(DateTimeOffset At, ChatWho Who, ChatLine Kind, string Text)
{
    public string? Answer { get; init; }
    /// <summary>0.17: which brain wrote her line (local | online; null = before 0.17, local) — the chat's tiny badge.</summary>
    public string? Brain { get; init; }
    /// <summary>0.19: the tool a Tool / Image / Voice card came from (mcp.&lt;server&gt;.&lt;tool&gt;, image.make, voice.make).</summary>
    public string? Tool { get; init; }
    /// <summary>0.27: a research card's data (<c>JobWire.Card</c>: the job id, the verified report, his choice). Kept encrypted
    /// with the rest of the conversation; <see cref="ChatEntry.Text"/> holds her fixed head line («خلصت وتأكدت»).</summary>
    public string? Data { get; init; }
}

/// <summary>A conversation in the list: its title and last line are content too (encrypted like the rest).</summary>
public sealed record ChatInfo(string Id, string Title, DateTimeOffset Created, DateTimeOffset Last, int Count, string LastLine);

/// <summary>2هـ-2 (Ahmed's decision 2): a conversation he deleted is struck, never removed: its title and when.</summary>
/// <summary>0.41 «فضّي الأرشيف»: whole conversations removed (struck, or every message past the days) and old messages
/// removed from conversations that stay.</summary>
public sealed record ChatPurge(int Chats, int Messages);

public sealed record StruckChat(string Id, string Title, DateTimeOffset StruckAt);

/// <summary>
/// Chat history (0.15 spec §6; owner ruling 2): <c>chats-index</c> and <c>chat-&lt;id&gt;</c> in the Mind's personal
/// SecretBox (AES-GCM, DPAPI key, cross-process mutex). Retention follows MindEpisodeDays (clamped 1–3650, default 30):
/// older messages are kept and hidden past the days (gone only with «انسي كل شي»); a conversation with no messages at all
/// disappears. A chat file that does not open (damaged) is moved aside with <c>KeepAside</c> (never deleted) and the chat
/// goes on in a fresh file; one that cannot be read this moment (busy, locked) is never pruned nor written over, and what
/// he says meanwhile waits in memory until it reads again. A chat file the index does not name (the index was damaged or
/// missing) is never swept: it gets its row back at load.
/// A box that refuses (locked / forgotten / busy) keeps the session going in memory with <see cref="Saving"/> false.
/// Never logs; names carry no text.
/// </summary>
public sealed class ChatStore(ISecretBox box, Func<DateTimeOffset> now, Func<int>? days = null)
{
    public const string IndexName = "chats-index";
    public const int TitleWords = 4;
    private static readonly TimeSpan RetryRead = TimeSpan.FromMinutes(1);
    private Dictionary<string, Conversation>? _all;
    /// <summary>Review I5: the index was read (or is not there). Until then nothing is written — an index written from
    /// a failed read would orphan every older chat — and the read is tried again at most once a minute.</summary>
    private bool _loaded;
    private DateTimeOffset _lastTry = DateTimeOffset.MinValue;
    /// <summary>1أ: what the box refused, in order: tried again with a later line (at most once a minute: a busy box can make her
    /// wait) and at her exit. Never the end of saving for the session.</summary>
    private readonly List<string> _unsaved = [];
    private DateTimeOffset? _refusedAt;
    private bool _saving => _unsaved.Count == 0;

    /// <summary>False while something the box refused still waits, or while its index cannot be read (the list says
    /// «ما قدرت احفظ الحكي هلق»).</summary>
    public bool Saving { get { All(); return _saving && _loaded; } }

    public static string FileName(string id) => "chat-" + id;

    /// <summary>0.21 «باب Claude»: the conversation Claude's lines go to («تجربة Claude 🔗»); never learned from.</summary>
    public const string LinkId = "claude-link";

    private sealed class Conversation
    {
        public string Id { get; set; } = "";
        public string Title { get; set; } = "";
        public bool Named { get; set; }
        public DateTimeOffset Created { get; set; }
        public List<ChatEntry> Messages { get; set; } = [];
        /// <summary>The file could not be read this moment: not pruned, not written over; Messages hold only what was said since.</summary>
        public bool Pending { get; set; }
        public DateTimeOffset LastTry { get; set; }
        /// <summary>2هـ-2: he deleted it (struck, kept in the box, hidden from every reader until he brings it back).</summary>
        public DateTimeOffset? StruckAt { get; set; }
    }


    private DateTimeOffset Cut => now().AddDays(-Math.Clamp(days?.Invoke() ?? 30, 1, 3650));

    private Dictionary<string, Conversation> All()
    {
        _all ??= [];
        if (_loaded || now() - _lastTry < RetryRead) return _all;
        _lastTry = now();
        bool ok;
        byte[]? data;
        try { ok = box.TryRead(IndexName, out data); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { ok = false; data = null; }
        if (!ok) return _all;
        var index = Parse(data, ChatJson.Default.ListChatIndexRow);
        if (index is null)
        {
            if (data is not null || box.Names().Contains(IndexName))
            {
                // a damaged index: moved aside (never deleted); its chats are adopted back below
                bool moved;
                try { moved = box.KeepAside(IndexName); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or MindStoreException) { moved = false; }
                if (!moved) return _all;
                KeptAside?.Invoke();
            }
            index = [];
        }
        var session = _all.Values.ToList();   // what he said while the box could not be read
        _all = [];
        foreach (var row in index)
        {
            bool loaded = TryLoadFile(row.Id, out var messages);
            _all[row.Id] = new Conversation { Id = row.Id, Title = row.Title, Named = row.Named, Created = row.Created, Messages = messages, Pending = !loaded, LastTry = now(), StruckAt = row.StruckAt };
        }
        _loaded = true;
        bool adopted = Adopt();
        foreach (var c in session) _all[c.Id] = c;
        if (adopted || session.Count > 0) WriteIndex();
        foreach (var c in session) Save(c, writeIndex: false);
        return _all;
    }

    /// <summary>A chat file no index row names (the index was damaged or missing) gets its row back: never swept.</summary>
    private bool Adopt()
    {
        bool any = false;
        foreach (var name in box.Names())
        {
            if (!name.StartsWith("chat-", StringComparison.Ordinal) || _all!.ContainsKey(name["chat-".Length..])) continue;
            var id = name["chat-".Length..];
            bool loaded = TryLoadFile(id, out var messages);
            // review I1: an old Claude file left behind by a strike (its clean-up failed, or a crash came first) is not his
            // live chat again: its words are kept under the struck copy's own id
            if (id == LinkId && messages.Count > 0 && _all!.Values.Any(o => o.Id != LinkId && o.Messages.Count > 0 && o.Messages[0] == messages[0])) continue;
            var first = messages.FirstOrDefault(m => m.Who == ChatWho.Me && m.Kind == ChatLine.Text)
                ?? messages.FirstOrDefault(m => m.Kind is ChatLine.Text or ChatLine.Research);
            _all![id] = new Conversation
            {
                Id = id, Title = id == LinkId ? Sahar.Core.Link.LinkWords.ConversationTitle : first is null ? AdoptedTitle : Title(first.Text), Named = id == LinkId,
                Created = messages.Count > 0 ? messages[0].At : now(), Messages = messages, Pending = !loaded, LastTry = now(),
            };
            any = true;
        }
        return any;
    }

    /// <summary>The title of an adopted chat whose words cannot be read now.</summary>
    private const string AdoptedTitle = "محادثة";

    /// <summary>Called when a damaged chat file was moved aside (the owner logs a code, never an id or text).</summary>
    public Action? KeptAside { get; set; }

    /// <summary>false = could not be read this moment (busy, locked). A missing file is empty; a damaged one is kept aside
    /// (never deleted) and reads as empty, so his next line goes to a fresh file.</summary>
    private bool TryLoadFile(string id, out List<ChatEntry> messages)
    {
        messages = [];
        var name = FileName(id);
        byte[]? data;
        try { if (!box.TryRead(name, out data)) return false; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or MindStoreException) { return false; }
        if (Parse(data, ChatJson.Default.ListChatEntry) is { } parsed) { messages = parsed; return true; }
        if (data is not null || box.Names().Contains(name))
        {
            bool moved;
            try { moved = box.KeepAside(name); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or MindStoreException) { moved = false; }
            if (!moved) return false;
            KeptAside?.Invoke();
        }
        return true;
    }

    /// <summary>A chat that was busy: read again; what he said meanwhile goes after what was there. false = still busy.
    /// ponytail: a message appended while the chat file stays busy until exit is lost; a pending file if it ever matters.</summary>
    private bool Heal(Conversation c)
    {
        if (!c.Pending) return true;
        if (now() - c.LastTry < RetryRead) return false;   // the real box can make us wait: one try a minute
        c.LastTry = now();
        if (!TryLoadFile(c.Id, out var disk)) return false;
        c.Messages = [.. disk, .. c.Messages];
        c.Pending = false;
        return true;
    }

    private static T? Parse<T>(byte[]? data, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> info)
    {
        if (data is null) return default;
        try { return JsonSerializer.Deserialize(data, info); }
        catch (JsonException) { return default; }
    }

    /// <summary>What is past the days is never shown (it stays in the box: 2هـ-2, nothing of his is deleted by time), nor
    /// a struck conversation.</summary>
    private List<Conversation> Live()
    {
        var cut = Cut;
        return All().Values.Where(c => c.StruckAt is null).Select(c => (c, kept: c.Messages.Where(m => m.At >= cut).ToList()))
            .Where(x => x.kept.Count > 0)
            .Select(x => new Conversation { Id = x.c.Id, Title = x.c.Title, Named = x.c.Named, Created = x.c.Created, Messages = x.kept })
            .ToList();
    }

    /// <summary>2هـ-2 Task 2b: conversations whose every message is past the days (kept in the box, hidden from every reader).
    /// ponytail: old chats grow without bound; a size cap with his word if it ever matters.</summary>
    public int OldCount()
    {
        var cut = Cut;
        return All().Values.Count(c => c.StruckAt is null && c.Messages.Count > 0 && c.Messages.All(m => m.At < cut));
    }

    public IReadOnlyList<ChatInfo> List() =>
        Live().Select(c => new ChatInfo(c.Id, c.Title, c.Created, c.Messages[^1].At, c.Messages.Count, c.Messages[^1].Text))
            .OrderByDescending(c => c.Last).ToList();

    /// <summary>0.21 review I4: his latest conversation (never «تجربة Claude 🔗»: his window does not continue Claude's).</summary>
    public ChatInfo? LastOwn() => List().FirstOrDefault(c => c.Id != LinkId);

    public IReadOnlyList<ChatEntry> Load(string id) =>
        Live().FirstOrDefault(c => c.Id == id)?.Messages ?? (IReadOnlyList<ChatEntry>)[];

    /// <summary>The latest conversation shown that has such a line, or null: one look, nothing copied (the island asks every 1.5 s).</summary>
    public string? Find(Func<ChatEntry, bool> line)
    {
        var cut = Cut;
        bool Shown(ChatEntry m) => m.At >= cut;
        return All().Values.Where(c => c.StruckAt is null && c.Messages.Any(m => Shown(m) && line(m))).MaxBy(c => c.Messages.FindLast(Shown)!.At)?.Id;
    }

    /// <summary>Adds a line; a null, unknown or struck id starts a conversation (its id is returned).</summary>
    public string Append(string? id, ChatEntry m)
    {
        var all = All();
        bool fresh = false;
        if (id is null || !all.TryGetValue(id, out var c) || c.StruckAt is not null)
        {
            // 0.21: the link conversation keeps its own id and name (one, created on first use).
            bool link = id == LinkId;
            id = link ? LinkId : FreshId(all);
            c = new Conversation { Id = id, Created = m.At, Title = link ? Sahar.Core.Link.LinkWords.ConversationTitle : "", Named = link };
            all[id] = c;
            fresh = true;
        }
        c.Messages.Add(m);
        if (!c.Named && m.Who == ChatWho.Me && m.Kind == ChatLine.Text && c.Messages.Count(x => x.Who == ChatWho.Me) == 1)
            c.Title = Title(m.Text);
        if (c.Title.Length == 0 && m.Kind is ChatLine.Text or ChatLine.Research) c.Title = Title(m.Text);   // 0.27: a card alone still names it
        if (fresh) WriteIndex();   // review I5: the index first, so a crash before the file leaves no orphan (a row with no file is pruned)
        Save(c, writeIndex: !fresh);
        return id;
    }

    /// <summary>One message changed (an ask answered); out of range does nothing.</summary>
    public void ReplaceAt(string id, int index, Func<ChatEntry, ChatEntry> change)
    {
        if (!All().TryGetValue(id, out var c) || index < 0) return;
        // the index is what Load showed (kept-but-hidden messages are not counted)
        var cut = Cut;
        var real = Enumerable.Range(0, c.Messages.Count).Where(i => c.Messages[i].At >= cut).Skip(index).FirstOrDefault(-1);
        if (real < 0) return;
        c.Messages[real] = change(c.Messages[real]);
        Save(c, writeIndex: false);
    }

    public void Rename(string id, string title)
    {
        if (!All().TryGetValue(id, out var c)) return;
        title = title.Trim();
        if (title.Length == 0) return;
        c.Title = title.Length > 60 ? title[..60] : title;
        c.Named = true;
        WriteIndex();
    }

    /// <summary>2هـ-2 (Ahmed's decision 2): he deletes a conversation = it is struck. Its file stays; it leaves the list and
    /// goes to the archive on «عنك», where he can bring it back. Only «انسي كل شي» removes it.</summary>
    public bool Delete(string id)
    {
        var all = All();
        if (!all.TryGetValue(id, out var c) || c.StruckAt is not null) return false;
        if (id == LinkId) return StrikeLink(all, c);
        c.StruckAt = now();
        WriteIndex();
        return true;
    }

    /// <summary>Review ruling: the Claude conversation is struck under an id of its own (its words are written under the new
    /// id and the index first, then the old file is emptied, never deleted), so Claude's next line starts a fresh one and the
    /// old never comes back unless he asks (an old file left full is never adopted: see Adopt). false = not struck: a link
    /// chat that cannot be read this moment would move half.</summary>
    private bool StrikeLink(Dictionary<string, Conversation> all, Conversation c)
    {
        if (!Heal(c)) return false;
        var moved = new Conversation { Id = FreshId(all), Title = c.Title, Named = c.Named, Created = c.Created, Messages = c.Messages, StruckAt = now() };
        all.Remove(LinkId);
        all[moved.Id] = moved;
        Save(moved, writeIndex: true);
        if (_saving && _loaded)   // the copy and the index were written
            try { box.Write(FileName(LinkId), JsonSerializer.SerializeToUtf8Bytes(new List<ChatEntry>(), ChatJson.Default.ListChatEntry)); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or MindStoreException) { }   // review M1: saving goes on; Adopt holds the line
        return true;
    }

    /// <summary>The struck conversations, newest first (the archive).</summary>
    public IReadOnlyList<StruckChat> Struck() =>
        All().Values.Where(c => c.StruckAt is not null).Select(c => new StruckChat(c.Id, c.Title, c.StruckAt!.Value))
            .OrderByDescending(c => c.StruckAt).ToList();

    /// <summary>«رجّعيها»: a struck conversation is live again. false = not struck (or not there).</summary>
    public bool Restore(string id)
    {
        if (!All().TryGetValue(id, out var c) || c.StruckAt is null) return false;
        c.StruckAt = null;
        WriteIndex();
        return true;
    }

    /// <summary>0.41 «امسح نهائياً»: a struck conversation goes for good, its file first (a file without a row would be
    /// adopted back as live), then its row. false = live, not there, or the box refused (nothing changed).</summary>
    public bool Purge(string id)
    {
        var all = All();
        if (!_loaded || !all.TryGetValue(id, out var c) || c.StruckAt is null || !Flush()) return false;
        DropLinkLeftover(id);
        if (!Remove(id)) return false;
        all.Remove(id);
        WriteIndex();
        return _saving;   // note 2: the index refused: not «done» (the row stays listed until the next start's Prune)
    }

    /// <summary>0.41 «فضّي الأرشيف», the confirmation: what <see cref="PurgeArchive"/> would remove (the same rule). A
    /// conversation that cannot be read this moment is neither counted nor touched.</summary>
    public ChatPurge Purgeable()
    {
        var (gone, trim) = PurgePlan();
        return new(gone.Count, trim.Sum(x => x.C.Messages.Count - x.Keep.Count));
    }

    /// <summary>0.41 «فضّي الأرشيف»: struck conversations and those whose every message is past the days go (files, then rows);
    /// in the others the messages past the days go and the rest stays. Null = the box refused (what went before stays gone).</summary>
    public ChatPurge? PurgeArchive()
    {
        var all = All();
        if (!Flush()) return null;
        var (gone, trim) = PurgePlan();
        int chats = 0, messages = 0;
        bool failed = false;
        foreach (var c in gone)
        {
            DropLinkLeftover(c.Id);
            if (!Remove(c.Id)) { failed = true; break; }
            all.Remove(c.Id);
            chats++;
        }
        if (!failed)
            foreach (var (c, keep) in trim)
            {
                int was = c.Messages.Count;
                try { box.Write(FileName(c.Id), JsonSerializer.SerializeToUtf8Bytes(keep, ChatJson.Default.ListChatEntry)); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or MindStoreException) { failed = true; break; }
                c.Messages = keep;
                messages += was - keep.Count;
            }
        if (chats > 0) WriteIndex();
        return failed || !_saving ? null : new(chats, messages);
    }

    private (List<Conversation> Gone, List<(Conversation C, List<ChatEntry> Keep)> Trim) PurgePlan()
    {
        var cut = Cut;
        var gone = new List<Conversation>();
        var trim = new List<(Conversation, List<ChatEntry>)>();
        foreach (var c in All().Values)
        {
            if (c.Pending) continue;
            if (c.StruckAt is not null || (c.Messages.Count > 0 && c.Messages.All(m => m.At < cut))) { gone.Add(c); continue; }
            var keep = c.Messages.Where(m => m.At >= cut).ToList();
            if (keep.Count < c.Messages.Count) trim.Add((c, keep));
        }
        return (gone, trim);
    }

    /// <summary>Final review I2: an old Claude file whose emptying failed at strike time is hidden by Adopt only while its
    /// struck copy exists; the copy going for good takes the leftover with it (emptied, as StrikeLink would have).</summary>
    private void DropLinkLeftover(string id)
    {
        if (id == LinkId || _all!.ContainsKey(LinkId) || !TryLoadFile(id, out var mine) || mine.Count == 0) return;
        if (!TryLoadFile(LinkId, out var left) || left.Count == 0 || left[0] != mine[0]) return;
        try { box.Write(FileName(LinkId), JsonSerializer.SerializeToUtf8Bytes(new List<ChatEntry>(), ChatJson.Default.ListChatEntry)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or MindStoreException) { }
    }

    private bool Remove(string id)
    {
        try { box.Delete(FileName(id)); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or MindStoreException) { return false; }
    }

    /// <summary>At start and once a day: drops empty conversations (a row whose file never got written too). Never a
    /// message, old or not, and never a chat file without a row (those are adopted at load). Nothing while the index cannot be read.</summary>
    public void Prune()
    {
        var all = All();
        if (!_loaded) return;
        bool changed = false;
        foreach (var c in all.Values.ToList())
        {
            bool wasPending = c.Pending;
            if (!Heal(c)) continue;
            if (wasPending && c.Messages.Count > 0) Save(c, writeIndex: false);   // what he said while it was busy
            if (c.Messages.Count > 0) continue;
            changed = true;
            all.Remove(c.Id);
            Remove(c.Id);
        }
        if (changed) WriteIndex();
    }

    /// <summary>«انسي كل شي» shredded the box: the session copy goes too.</summary>
    public void Forget()
    {
        _all = [];
        _loaded = true;
        _unsaved.Clear();
        _refusedAt = null;
    }

    private static string Title(string text)
    {
        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        var t = string.Join(' ', words.Take(TitleWords));
        return t.Length > 40 ? t[..40] + "…" : t;
    }

    private static string NewId() => Guid.NewGuid().ToString("N")[..12];

    /// <summary>Review I2: an id no conversation has.</summary>
    private static string FreshId(Dictionary<string, Conversation> all)
    {
        string id;
        do id = NewId(); while (all.ContainsKey(id));
        return id;
    }

    private void Save(Conversation c, bool writeIndex)
    {
        if (!Heal(c)) return;   // never write over a chat that cannot be read this moment
        Write(FileName(c.Id));
        if (writeIndex) WriteIndex();
    }

    private void WriteIndex() => Write(IndexName);

    private void Write(string name)
    {
        if (!_loaded) return;   // unread: the session goes on in memory, and is written once the index is read
        if (!_unsaved.Contains(name)) _unsaved.Add(name);
        if (_refusedAt is { } at && now() >= at && now() - at < RetryRead) return;
        Flush();
    }

    /// <summary>Writes everything that waits, as it is now. False = the box refused (the rest still waits).</summary>
    public bool Flush()
    {
        if (!_loaded)
        {
            _lastTry = DateTimeOffset.MinValue;   // her exit: read once more, or this session's lines go with her
            All();
            if (!_loaded) return false;
        }
        foreach (var name in _unsaved.ToList())
        {
            try { if (Bytes(name) is { } data) box.Write(name, data); }
            catch (MindStoreException) { _refusedAt = now(); return false; }   // the box itself: the next file would wait as long
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { continue; }   // this file only
            _unsaved.Remove(name);
        }
        _refusedAt = null;
        return _saving;
    }

    /// <summary>Null = the conversation went meanwhile: nothing to write.</summary>
    private byte[]? Bytes(string name) => name == IndexName
        ? JsonSerializer.SerializeToUtf8Bytes(_all!.Values.Select(c => new ChatIndexRow { Id = c.Id, Title = c.Title, Named = c.Named, Created = c.Created, StruckAt = c.StruckAt }).ToList(), ChatJson.Default.ListChatIndexRow)
        : _all!.GetValueOrDefault(name["chat-".Length..]) is { } c2 ? JsonSerializer.SerializeToUtf8Bytes(c2.Messages, ChatJson.Default.ListChatEntry) : null;
}

internal sealed class ChatIndexRow
{
    public string Id { get; set; } = "";
    public string Title { get; set; } = "";
    public bool Named { get; set; }
    public DateTimeOffset Created { get; set; }
    /// <summary>2هـ-2: null (and old rows without it) = live.</summary>
    public DateTimeOffset? StruckAt { get; set; }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, UseStringEnumConverter = true,
    DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull)]
[JsonSerializable(typeof(List<ChatEntry>))]
[JsonSerializable(typeof(List<ChatIndexRow>))]
internal sealed partial class ChatJson : JsonSerializerContext;
