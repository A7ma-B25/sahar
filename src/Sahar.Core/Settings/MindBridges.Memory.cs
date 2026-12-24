using System.Text.Json;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Import;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Settings;

// STREAM B owns this file (feat/0.14-memory): the «عنك» page's requests.
public static partial class MindBridges
{
    static partial void AddMemory(Dictionary<string, Handler> t, MindBridgeContext ctx) =>
        new MemoryBridge(MindPaths.Personal, MindPaths.Models, MindPaths.Runtime, ctx).Register(t);
}

/// <summary>
/// «شو فهمت عنك» (plan 0.14 Task B4; spec §7.2, §7.5, §7.8, §8): the profile (confirm / edit / reject / delete),
/// memories, his style (imports he previews before anything is kept, examples he writes), «انسي كل شي» and the
/// export. The settings app is the store's second writer (same mutex as the Mind). Each learning source needs its own
/// consent in settings.json (Ruling 3): without it nothing is kept and the page asks. The page sees kinds, counts and
/// dates of sources, never snippets. Nothing here logs text.
/// </summary>
public sealed class MemoryBridge(string personal, string models, string runtime, MindBridgeContext ctx, Func<TimeSpan, Task>? waitMindGone = null)
{
    /// <summary>0.26: her life folder sits beside the mind folder (%AppData%\Sahar\life).</summary>
    private readonly string _learn = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(personal))!, DataEraser.LearnFolder);
    /// <summary>0.32: her research beside it (%AppData%\Sahar\jobs).</summary>
    private readonly string _jobs = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(personal))!, DataEraser.JobsFolder);
    /// <summary>The kept recordings of his voice and the words learned from them beside it, and her second folder (%LOCALAPPDATA%\Sahar), where the hearing check's are.</summary>
    private readonly string _voice = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(personal))!, "voice");
    private readonly string _local = Path.GetDirectoryName(Path.GetFullPath(runtime))!;
    private readonly string _life = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(personal))!, DataEraser.LifeFolder);

    public void Register(Dictionary<string, MindBridges.Handler> t)
    {
        t.Add("mind-profile", _ => Ok(Profile));
        t.Add("mind-profile-confirm", r => Item(r, (s, id, _) => s.Confirm(id)));
        t.Add("mind-profile-edit", r => Item(r, (s, id, text) => text is { Length: > 0 } && !string.IsNullOrWhiteSpace(text) && s.Edit(id, text), needsText: true));
        t.Add("mind-profile-reject", r => Item(r, (s, id, _) => s.Reject(id)));
        t.Add("mind-profile-delete", r => Item(r, (s, id, _) => s.Delete(id)));
        t.Add("mind-memories", r => Ok(w => Memories(w, Store(), Str(r, "search"))));
        t.Add("mind-memory-add", MemoryAdd);
        t.Add("mind-memory-delete", r =>
        {
            var store = Store();
            return Task.FromResult(store.DeleteMemory(Str(r, "item") ?? "")
                ? new MindBridgeReply(true, w => Memories(w, store, null)) : MindBridgeReply.Fail("not-found"));
        });
        t.Add("mind-style", _ => Ok(w => Style(w, Store().Style())));
        t.Add("mind-style-examples", Examples);
        t.Add("mind-import-preview", Preview);
        t.Add("mind-import-save", Save);
        t.Add("mind-forget", Forget);
        t.Add("mind-archive", _ => Ok(Archive));
        t.Add("mind-restore", r => Str(r, "item") is { } c && c.StartsWith(ChatPrefix, StringComparison.Ordinal)
            ? RestoreChat(c[ChatPrefix.Length..]) : Item(r, (s, id, _) => s.Restore(id), reply: w => Archive(w)));
        t.Add("mind-purge", Purge);
        t.Add("mind-purge-counts", _ => PurgeCounts());
        t.Add("mind-purge-all", PurgeAll);
        t.Add("mind-export", _ => Ok(w => w.WriteString("json", Store().Export())));
    }

    // ---- the store, as the page's process sees it ----

    private SaharSettings Settings()
    {
        try { return SettingsStore.Readable(ctx.SettingsPath) ? SettingsStore.Load(ctx.SettingsPath) : new SaharSettings(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new SaharSettings(); }
    }

    private MindStore Store() => new(new SecretBox(personal, KeyWrap.Default), ctx.Now, () => LearnConsent.From(Settings()), () => Settings().MindEpisodeDays);

    // ---- handlers ----

    private Task<MindBridgeReply> Item(JsonElement r, Func<MindStore, string, string?, bool> change, bool needsText = false, Action<Utf8JsonWriter>? reply = null)
    {
        var id = Str(r, "item");   // never "id": that is the page's request id
        var text = Str(r, "text");
        if (string.IsNullOrEmpty(id)) return Fail("bad-request");
        if (needsText && string.IsNullOrWhiteSpace(text)) return Fail("bad-text");
        var store = Store();
        if (store.Status == StoreStatus.Locked) return Fail("store-locked");
        return change(store, id, text) ? Ok(reply ?? (w => Profile(w, store))) : Fail("not-found");
    }

    /// <summary>Ahmed's decision 2: a struck conversation's archive id («chat:» + its id; memory ids never hold a colon).</summary>
    private const string ChatPrefix = "chat:";

    private Sahar.Core.Chat.ChatStore Chats() => new(new SecretBox(personal, KeyWrap.Default), ctx.Now, () => Settings().MindEpisodeDays);

    /// <summary>His struck conversations; none when the chats box cannot be read this moment.</summary>
    private IReadOnlyList<Sahar.Core.Chat.StruckChat> StruckChats()
    {
        try { return Chats().Struck(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or MindStoreException) { return []; }
    }

    /// <summary>«رجّعيها» on a conversation: a running engine does it (her chat window holds the list and would write
    /// its own copy over ours); when she is not running, the box directly.</summary>
    private async Task<MindBridgeReply> RestoreChat(string id)
    {
        bool ok;
        if (id.Length == 0) return MindBridgeReply.Fail("bad-request");
        if (ctx.Engine.Running)
            ok = await ctx.Engine.CommandAsync("chat-restore", new() { ["item"] = id }) is { } said && said.GetValueOrDefault("ok") == "true";
        else
        {
            try { ok = Chats().Restore(id); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or MindStoreException) { ok = false; }
        }
        return ok ? new MindBridgeReply(true, Archive) : MindBridgeReply.Fail("not-found");
    }

    // ---- 0.41 «مكان الخصوصية»: for good, from this app only (the engine gates its half: ApprovalGate) ----

    /// <summary>«امسح نهائياً» on one archive row: a memory here; a conversation through a running engine (its window holds
    /// the list), else on disk. busy = a Claude-door turn is running; refused = not her settings app in front.</summary>
    private async Task<MindBridgeReply> Purge(JsonElement r)
    {
        var id = Str(r, "item");
        if (string.IsNullOrEmpty(id)) return MindBridgeReply.Fail("bad-request");
        if (id.StartsWith(ChatPrefix, StringComparison.Ordinal))
        {
            var chat = id[ChatPrefix.Length..];
            if (chat.Length == 0) return MindBridgeReply.Fail("bad-request");
            bool ok;
            string? why = null;
            if (ctx.Engine.Running)
            {
                var said = await ctx.Engine.CommandAsync("chat-purge", new() { ["item"] = chat });
                ok = said?.GetValueOrDefault("ok") == "true";
                why = said?.GetValueOrDefault("why");
            }
            else
            {
                try { ok = Chats().Purge(chat); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException or MindStoreException) { ok = false; }
            }
            if (!ok) return MindBridgeReply.Fail(why switch { "link" => "busy", "caller" or "front" => "refused", _ => "not-found" });
            await Purged("chat", 1);
            return new MindBridgeReply(true, Archive);
        }
        var store = Store();
        if (store.Status == StoreStatus.Locked) return MindBridgeReply.Fail("store-locked");
        if (!store.Purge(id)) return MindBridgeReply.Fail("not-found");
        await Purged("memory", 1);
        return new MindBridgeReply(true, Archive);
    }

    /// <summary>«فضّي الأرشيف», the confirmation: what would go, by kind (the stores count with the rule they purge by).</summary>
    private Task<MindBridgeReply> PurgeCounts()
    {
        var store = Store();
        if (store.Status == StoreStatus.Locked) return Fail("store-locked");
        var m = store.Purgeable();
        Sahar.Core.Chat.ChatPurge c;
        try { c = Chats().Purgeable(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or MindStoreException) { return Fail("failed"); }
        return Ok(w => Five(w, m.Items, c.Chats, c.Messages, m.Samples, m.Listens));
    }

    /// <summary>«فضّي الأرشيف»: the conversations first, through a running engine (its gate may refuse: then nothing went),
    /// else on disk; then her memory of him here. busy = a Claude-door turn; failed = a store refused (what went is in the
    /// reply and the log, and stays gone).</summary>
    private async Task<MindBridgeReply> PurgeAll(JsonElement r)
    {
        var store = Store();
        if (store.Status == StoreStatus.Locked) return MindBridgeReply.Fail("failed");
        // note 1: only what he was shown goes; if it changed while «أكيد؟» stood open, nothing goes and he is asked again
        if (Shown(r) is not { } shown) return MindBridgeReply.Fail("bad-request");
        var nowM = store.Purgeable();
        Sahar.Core.Chat.ChatPurge nowC;
        try { nowC = Chats().Purgeable(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or MindStoreException) { return MindBridgeReply.Fail("failed"); }
        if (shown != (nowM.Items, nowC.Chats, nowC.Messages, nowM.Samples, nowM.Listens)) return MindBridgeReply.Fail("changed");
        Sahar.Core.Chat.ChatPurge? c = null;
        string? why = null;
        if (ctx.Engine.Running)
        {
            var said = await ctx.Engine.CommandAsync("chat-purge", new() { ["all"] = "true" });
            if (said?.GetValueOrDefault("ok") == "true") c = new(Num(said.GetValueOrDefault("chats")), Num(said.GetValueOrDefault("messages")));
            else why = said?.GetValueOrDefault("why");
        }
        else
        {
            try { c = Chats().PurgeArchive(); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or MindStoreException) { c = null; }
        }
        if (c is null) return MindBridgeReply.Fail(why == "link" ? "busy" : "failed");
        var m = store.PurgeArchive();
        int total = c.Chats + c.Messages + (m is null ? 0 : m.Items + m.Samples + m.Listens);
        if (total > 0) await Purged("archive", total);
        if (m is null)
            return new MindBridgeReply(false, w => { w.WriteString("error", "failed"); Five(w, 0, c.Chats, c.Messages, 0, 0); });
        return new MindBridgeReply(true, w => Five(w, m.Items, c.Chats, c.Messages, m.Samples, m.Listens));
    }

    /// <summary>The engine writes the one log line (kind and count) and tells her Mind, which forgets the vectors it worked
    /// out; with the engine off (or not taking it) the settings app's own log gets the same line.</summary>
    private async Task Purged(string kind, int n)
    {
        var count = n.ToString(System.Globalization.CultureInfo.InvariantCulture);
        var said = ctx.Engine.Running ? await ctx.Engine.CommandAsync("privacy-purged", new() { ["kind"] = kind, ["n"] = count }) : null;
        if (said?.GetValueOrDefault("ok") != "true") ctx.Log?.Invoke($"privacy: purge kind={kind} n={count}");
    }

    /// <summary>The five counts the confirmation showed (whole numbers ≥ 0), or null.</summary>
    private static (int, int, int, int, int)? Shown(JsonElement r)
    {
        int? N(string k) => r.ValueKind == JsonValueKind.Object && r.TryGetProperty(k, out var v) && v.ValueKind == JsonValueKind.Number
            && v.TryGetInt32(out var n) && n >= 0 ? n : null;
        return (N("items"), N("chats"), N("messages"), N("samples"), N("songs")) is ({ } a, { } b, { } c, { } d, { } e) ? (a, b, c, d, e) : null;
    }

    private static int Num(string? s) =>
        int.TryParse(s, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var n) ? n : 0;

    private static void Five(Utf8JsonWriter w, int items, int chats, int messages, int samples, int songs)
    {
        w.WriteNumber("items", items);
        w.WriteNumber("chats", chats);
        w.WriteNumber("messages", messages);
        w.WriteNumber("samples", samples);
        w.WriteNumber("songs", songs);
    }

    /// <summary>2هـ-2: what was struck (nothing is removed), newest first, and what the days hide (R4: hidden, not struck).
    /// Ahmed's decision 2: his deleted conversations too, by their title.</summary>
    private void Archive(Utf8JsonWriter w)
    {
        var store = Store();
        var chats = StruckChats().Select(c => (Item: new ArchivedItem(ChatPrefix + c.Id, c.Title, false, c.StruckAt, StruckBy.Him, false), Chat: true));
        w.WriteStartArray("items");
        foreach (var (a, chat) in store.Archive().Select(a => (Item: a, Chat: false)).Concat(chats).OrderByDescending(x => x.Item.StruckAt))
        {
            w.WriteStartObject();
            w.WriteString("id", a.Id);
            if (chat) w.WriteBoolean("chat", true);
            w.WriteString("text", a.Text);
            w.WriteBoolean("memory", a.IsMemory);
            w.WriteString("struckAt", a.StruckAt);
            w.WriteString("by", Camel(a.By.ToString()));
            w.WriteBoolean("rejected", a.WasRejected);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteNumber("oldSamples", store.OldSamples());
        w.WriteNumber("oldListens", store.OldListens());
        // his chats past the days (kept, hidden): left out when the chats box cannot be read, and the page shows no line
        try
        {
            if (Chats().OldCount() is > 0 and var n) w.WriteNumber("oldChats", n);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or MindStoreException) { }
    }

    private void Profile(Utf8JsonWriter w) => Profile(w, Store());

    // Source snippets (kept in the store, hidden past the days at read time) are never written here: the page shows kind and date.
    private void Profile(Utf8JsonWriter w, MindStore store)
    {
        var all = store.Profile();
        w.WriteStartArray("proposed");
        foreach (var i in all.Where(i => i.Status == ItemStatus.Proposed).OrderByDescending(i => i.Confidence).ThenByDescending(i => i.CreatedAt)) WriteItem(w, i);
        w.WriteEndArray();
        w.WriteStartArray("confirmed");
        foreach (var i in all.Where(i => i.ShapesHer).OrderBy(i => i.Category).ThenByDescending(i => i.ConfirmedAt)) WriteItem(w, i);
        w.WriteEndArray();
        Style(w, store.Style());
        w.WriteString("store", Camel(store.Status.ToString()));
        var c = LearnConsent.From(Settings());
        w.WriteStartObject("consent");
        w.WriteBoolean("chats", c.Chats);
        w.WriteBoolean("imports", c.Imports);
        w.WriteBoolean("examples", c.Examples);
        w.WriteBoolean("music", c.Music);
        w.WriteEndObject();
    }

    private static void WriteItem(Utf8JsonWriter w, ProfileItem i)
    {
        w.WriteStartObject();
        w.WriteString("id", i.Id);
        w.WriteString("text", i.Text);
        w.WriteString("category", Camel(i.Category.ToString()));
        w.WriteString("confidence", Camel(i.Confidence.ToString()));
        w.WriteString("status", Camel(i.Status.ToString()));
        w.WriteString("sensitive", Camel(i.Sensitive.ToString()));
        w.WriteString("createdAt", i.CreatedAt);
        if (i.ConfirmedAt is { } c) w.WriteString("confirmedAt", c);
        w.WriteStartArray("sources");
        foreach (var s in i.Sources)
        {
            w.WriteStartObject();
            w.WriteString("kind", Camel(s.Kind.ToString()));
            w.WriteString("at", s.At);
            w.WriteEndObject();
        }
        w.WriteEndArray();
        w.WriteEndObject();
    }

    private static void Style(Utf8JsonWriter w, StyleCard s)
    {
        w.WriteStartObject("style");
        w.WriteString("summary", s.SummaryAr);
        w.WriteNumber("samples", s.Samples);
        w.WriteNumber("fromImports", s.FromImports);
        w.WriteNumber("fromExamples", s.FromExamples);
        w.WriteEndObject();
    }

    private static void Memories(Utf8JsonWriter w, MindStore store, string? search)
    {
        w.WriteStartArray("memories");
        foreach (var m in store.Memories(search))
        {
            w.WriteStartObject();
            w.WriteString("id", m.Id);
            w.WriteString("text", m.Text);
            w.WriteString("kind", Camel(m.Kind.ToString()));
            w.WriteString("at", m.At);
            w.WriteEndObject();
        }
        w.WriteEndArray();
    }

    private Task<MindBridgeReply> MemoryAdd(JsonElement r)
    {
        var text = Str(r, "text");
        if (string.IsNullOrWhiteSpace(text)) return Fail("bad-text");
        var kind = Enum.TryParse<MemoryKind>(Str(r, "kind"), ignoreCase: true, out var k) ? k : MemoryKind.Fact;
        var store = Store();
        store.AddMemory(text, kind, Mind.Safety.Sensitive.Check(text), ItemSourceKind.ByHand);   // he wrote it himself: his yes is the add
        return Ok(w => Memories(w, store, null));
    }

    private Task<MindBridgeReply> Examples(JsonElement r)
    {
        var lines = Mind.Import.Examples.Lines(Str(r, "text"));
        if (lines.Count == 0) return Fail("bad-text");
        if (!Settings().MindLearnExamples) return Fail("no-consent");
        var store = Store();
        int kept = store.AddSamples(LearnSource.Examples, lines);
        return Ok(w => { w.WriteNumber("kept", kept); Style(w, store.Style()); });
    }

    /// <summary>The page shows who wrote what (to pick «مين إنت؟») and a few of his scrubbed lines; nothing is kept.</summary>
    private Task<MindBridgeReply> Preview(JsonElement r)
    {
        var content = Str(r, "content") ?? "";
        if (content.Length > ChatImport.MaxChars) return Fail("too-big");
        if (ChatImport.Parse(content) is not { } chat) return Fail("not-a-chat");
        var senders = chat.Senders;
        // "me" is a sender key: the export's id when it has ids, else the name. A name from settings picks him only
        // when exactly one sender has it.
        static string Key(SenderCount s) => s.Id ?? s.Name;
        var byName = Settings().UserName is { Length: > 0 } name ? senders.Where(s => string.Equals(s.Name, name.Trim(), StringComparison.OrdinalIgnoreCase)).ToList() : [];
        var me = Str(r, "me") is { Length: > 0 } asked && senders.Any(s => Key(s) == asked) ? asked
            : chat.Me is { } known && senders.Any(s => Key(s) == known) ? known
            : byName.Count == 1 ? Key(byName[0])
            : null;
        var his = me is null ? [] : chat.His(me);
        return Ok(w =>
        {
            w.WriteString("format", chat.Format);
            w.WriteStartArray("senders");
            foreach (var s in senders.Take(50))
            {
                w.WriteStartObject();
                w.WriteString("name", s.Name);
                w.WriteString("key", Key(s));
                w.WriteNumber("count", s.Count);
                w.WriteEndObject();
            }
            w.WriteEndArray();
            if (me is null) w.WriteNull("me");
            else w.WriteString("me", me);
            w.WriteNumber("kept", his.Count);
            w.WriteStartArray("sample");
            foreach (var l in his.Take(5)) w.WriteStringValue(l.Length > 160 ? l[..160] + "…" : l);
            w.WriteEndArray();
        });
    }

    private Task<MindBridgeReply> Save(JsonElement r)
    {
        var content = Str(r, "content") ?? "";
        var me = Str(r, "me");
        if (content.Length > ChatImport.MaxChars) return Fail("too-big");
        if (!Settings().MindLearnImports) return Fail("no-consent");
        if (ChatImport.Parse(content) is not { } chat) return Fail("not-a-chat");
        if (string.IsNullOrEmpty(me) || chat.Senders.All(s => (s.Id ?? s.Name) != me)) return Fail("bad-sender");
        var store = Store();
        var his = chat.His(me);
        // 2هـ-1: each line kept is counted by the department (numbers only); a flagged line is kept all the same.
        var tally = new Sahar.Core.Security.SecurityTally(new SecretBox(_jobs, KeyWrap.Default), ctx.Now);
        try { tally.SeenAll(his.Select(line => Sahar.Core.Security.Inbound.Scan(line, []))); }   // one write for all of them
        catch (Exception) { }   // a counter that fails never costs the import
        int kept = store.AddSamples(LearnSource.Imports, his);
        return Ok(w => { w.WriteNumber("kept", kept); Style(w, store.Style()); });
    }

    /// <summary>«انسي كل شي» (spec §7.8): the key first, then the mind folder; settings and notes stay, and the
    /// downloaded model too unless he asks (it holds nothing about him). 0.26 (owner 30/11): the diary goes too and starts
    /// a new first page; 0.32: the research goes too, and (24/12/2026) his voice with the words learned from it; what she acquired herself stays (<see cref="DataEraser.ForgetAll"/>). She is told, so she stops
    /// the Mind and says so.</summary>
    private async Task<MindBridgeReply> Forget(JsonElement r)
    {
        // The Mind first (review B2): told to quit, then waited for, so no turn in flight writes after the shred (and a
        // store that saw the old key never makes a new one anyway).
        await ctx.Engine.CommandAsync("mind-stop", null);
        await (waitMindGone ?? WaitMindGone)(TimeSpan.FromSeconds(5));
        DataEraser.ForgetAll(personal, _life, ctx.Now(), Settings().Language == UiLanguage.English, KeyWrap.Default, learnFolder: _learn, jobsFolder: _jobs);
        bool jobsGone = Gone(_jobs), voiceGone = DataEraser.ForgetVoice(_voice, _local, KeyWrap.Default);
        bool model = r.ValueKind == JsonValueKind.Object && r.TryGetProperty("model", out var m) && m.ValueKind == JsonValueKind.True;
        if (model)
            foreach (var folder in new[] { models, runtime })
                try { if (Directory.Exists(folder)) Directory.Delete(folder, recursive: true); }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        var said = await ctx.Engine.CommandAsync("mind-forgot", null);
        bool gone = Gone(personal) && jobsGone && voiceGone;
        return new MindBridgeReply(gone, w =>
        {
            w.WriteBoolean("told", said is not null);
            w.WriteBoolean("model", model);
            w.WriteBoolean("diary", true);
            if (!gone) w.WriteString("error", "in-use");
        });
    }

    private static bool Gone(string folder) => !Directory.Exists(folder) || !Directory.EnumerateFileSystemEntries(folder).Any();

    internal static async Task WaitMindGone(TimeSpan limit)
    {
        var deadline = DateTime.UtcNow + limit;
        foreach (var p in System.Diagnostics.Process.GetProcessesByName("Sahar.Mind"))
        {
            try
            {
                var left = deadline - DateTime.UtcNow;
                if (left > TimeSpan.Zero) await p.WaitForExitAsync(new CancellationTokenSource(left).Token);
            }
            catch (Exception) { /* gone already, or the time is up: the shred goes on */ }
            finally { p.Dispose(); }
        }
    }

    // ---- small parts ----

    private static Task<MindBridgeReply> Ok(Action<Utf8JsonWriter> body) => Task.FromResult(new MindBridgeReply(true, body));
    private static Task<MindBridgeReply> Fail(string error) => Task.FromResult(MindBridgeReply.Fail(error));

    private static string? Str(JsonElement r, string name) =>
        r.ValueKind == JsonValueKind.Object && r.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    private static string Camel(string pascal) => pascal.Length == 0 ? pascal : char.ToLowerInvariant(pascal[0]) + pascal[1..];
}
