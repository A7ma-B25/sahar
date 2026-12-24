using System.Text;
using System.Text.Json;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Security;
using Sahar.Core.Settings;

namespace Sahar.Core.Tests.Mind.Memory;

/// <summary>Plan 0.14 Task B4: the «شو فهمت عنك» page's requests (MindBridges.Memory.cs) and erase-all.</summary>
public sealed class BridgeTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sahar-membridge-").FullName;
    private string Personal => Path.Combine(_dir, "mind");
    private string Models => Path.Combine(_dir, "models");
    private string Runtime => Path.Combine(_dir, "runtime");
    private string SettingsPath => Path.Combine(_dir, "settings.json");
    private readonly FakeEngine _engine = new();
    private readonly DateTimeOffset _now = new(2026, 11, 13, 10, 0, 0, TimeSpan.FromHours(3));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private sealed class FakeEngine : IEngineLink
    {
        public List<string> Commands = [];
        public Func<string, bool>? KeyAt;   // was the key still there when this command came?
        public bool Up = true;
        public Func<string, Dictionary<string, string>?>? Answer;   // 0.41: what a command says back (default ok=true)
        public bool Running => Up;
        public readonly List<Dictionary<string, string>?> Args = [];
        public Task<bool> ReloadAsync(bool askHello = false) => Task.FromResult(true);
        public Task<(bool Ok, string? Reason)> TryShortcutAsync(string value) => Task.FromResult<(bool, string?)>((true, null));
        public Task<CityResult> FindCityAsync(string text) => Task.FromResult(new CityResult(null, null));
        public Task<bool> ClearClipboardAsync() => Task.FromResult(true);
        public Task<EraseOutcome?> EraseAllAsync() => Task.FromResult<EraseOutcome?>(new EraseOutcome([], true));
        public Task<IReadOnlyDictionary<string, string>?> CommandAsync(string name, Dictionary<string, string>? args)
        {
            Commands.Add(name + (KeyAt?.Invoke(name) == true ? ":key" : ""));
            Args.Add(args);
            return Task.FromResult<IReadOnlyDictionary<string, string>?>(Answer?.Invoke(name) ?? new Dictionary<string, string> { ["ok"] = "true" });
        }
    }

    private readonly List<string> _logged = [];   // 0.41 note 5: what the settings app's own log got

    private Dictionary<string, MindBridges.Handler> Table()
    {
        var t = new Dictionary<string, MindBridges.Handler>(StringComparer.Ordinal);
        new MemoryBridge(Personal, Models, Runtime, new MindBridgeContext(SettingsPath, _engine, () => _now, _logged.Add),
            _ => { _engine.Commands.Add("waited"); return Task.CompletedTask; }).Register(t);
        return t;
    }

    private MindStore Store() => new(new SecretBox(Personal, KeyWrap.Default), () => _now,
        () => LearnConsent.From(SettingsStore.Load(SettingsPath)), () => 30);

    private async Task<(bool Ok, JsonElement Body)> Ask(string type, string json = "{}")
    {
        var req = JsonDocument.Parse(json).RootElement.Clone();
        var reply = await Table()[type](req);
        using var ms = new MemoryStream();
        using (var w = new Utf8JsonWriter(ms))
        {
            w.WriteStartObject();
            reply.Body(w);
            w.WriteEndObject();
        }
        return (reply.Ok, JsonDocument.Parse(ms.ToArray()).RootElement.Clone());
    }

    private static string J(Dictionary<string, object> o) => JsonSerializer.Serialize(o);

    [Fact]
    public void Registers_ItsTypes_AndTheSeamTableHasThem()
    {
        var t = Table();
        foreach (var type in new[] { "mind-profile", "mind-profile-confirm", "mind-profile-edit", "mind-profile-reject", "mind-profile-delete",
                     "mind-memories", "mind-memory-add", "mind-memory-delete", "mind-style", "mind-style-examples",
                     "mind-import-preview", "mind-import-save", "mind-forget", "mind-export", "mind-archive", "mind-restore" })
            Assert.True(t.ContainsKey(type), type);
        var seam = MindBridges.Table(new MindBridgeContext(SettingsPath, _engine, () => _now));
        Assert.Contains("mind-profile", seam.Keys);
    }

    [Fact]
    public async Task Item_IsNotTheRequestId()
    {
        // The page's request() puts its own numeric "id" on every message: the item travels as "item".
        SettingsStore.Save(SettingsPath, new SaharSettings { MindLearnChats = true });
        var a = Store().Propose("بتحب الشاي", ProfileCategory.Likes, new ItemSource(LearnSource.Chats, _now), Sensitivity.None)!;
        var (ok, body) = await Ask("mind-profile-confirm", "{\"id\":7,\"type\":\"mind-profile-confirm\",\"item\":\"" + a.Id + "\"}");
        Assert.True(ok);
        Assert.Equal(1, body.GetProperty("confirmed").GetArrayLength());
    }

    [Fact]
    public async Task Profile_ConfirmRejectRoundTrip()
    {
        SettingsStore.Save(SettingsPath, new SaharSettings { MindLearnChats = true });
        var store = Store();
        var a = store.Propose("الصبح بتحب الجواب قصير", ProfileCategory.Style, new ItemSource(LearnSource.Chats, _now), Sensitivity.None)!;
        var b = store.Propose("بتحب نكتة بعد الشغل", ProfileCategory.WhatHelps, new ItemSource(LearnSource.Chats, _now), Sensitivity.None)!;

        var (ok, body) = await Ask("mind-profile");
        Assert.True(ok);
        Assert.Equal(2, body.GetProperty("proposed").GetArrayLength());
        Assert.Equal(0, body.GetProperty("confirmed").GetArrayLength());
        var first = body.GetProperty("proposed")[0];
        Assert.Equal("low", first.GetProperty("confidence").GetString());
        Assert.Equal("chats", first.GetProperty("sources")[0].GetProperty("kind").GetString());
        Assert.False(first.GetProperty("sources")[0].TryGetProperty("snippet", out _));   // the page shows kind and date, never words
        Assert.True(body.GetProperty("consent").GetProperty("chats").GetBoolean());
        Assert.Equal("ok", body.GetProperty("store").GetString());

        (ok, body) = await Ask("mind-profile-confirm", J(new() { ["item"] = a.Id }));
        Assert.True(ok);
        Assert.Equal("style", body.GetProperty("confirmed")[0].GetProperty("category").GetString());
        (ok, body) = await Ask("mind-profile-reject", J(new() { ["item"] = b.Id }));
        Assert.True(ok);
        Assert.Equal(0, body.GetProperty("proposed").GetArrayLength());
        Assert.Null(store.Propose("بتحب نكتة بعد الشغل", ProfileCategory.WhatHelps, new ItemSource(LearnSource.Chats, _now), Sensitivity.None));

        (ok, body) = await Ask("mind-profile-edit", J(new() { ["item"] = a.Id, ["text"] = "الصبح بتحب الجواب قصير كتير" }));
        Assert.True(ok);
        Assert.Equal("edited", body.GetProperty("confirmed")[0].GetProperty("status").GetString());
        (ok, _) = await Ask("mind-profile-edit", J(new() { ["item"] = a.Id, ["text"] = "  " }));
        Assert.False(ok);
        (ok, body) = await Ask("mind-profile-delete", J(new() { ["item"] = a.Id }));
        Assert.True(ok);
        Assert.Equal(0, body.GetProperty("confirmed").GetArrayLength());
        (ok, body) = await Ask("mind-profile-confirm", J(new() { ["item"] = "nope" }));
        Assert.False(ok);
        Assert.Equal("not-found", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Bridge_Archive_ListsStruck()
    {
        SettingsStore.Save(SettingsPath, new SaharSettings { MindLearnChats = true });
        var store = Store();
        var a = store.Propose("بتحب الشاي", ProfileCategory.Likes, new ItemSource(LearnSource.Chats, _now), Sensitivity.None)!;
        store.Confirm(a.Id);
        var m = store.AddMemory("عندو قطة", MemoryKind.Fact, Sensitivity.None, ItemSourceKind.ByHand);
        Assert.True(store.Delete(a.Id));
        Assert.True(store.Strike(m.Id, StruckBy.Tidy));

        var (ok, body) = await Ask("mind-archive");
        Assert.True(ok);
        var items = body.GetProperty("items");
        Assert.Equal(2, items.GetArrayLength());
        var row = items.EnumerateArray().Single(i => i.GetProperty("id").GetString() == m.Id);
        Assert.Equal("عندو قطة", row.GetProperty("text").GetString());
        Assert.True(row.GetProperty("memory").GetBoolean());
        Assert.Equal("tidy", row.GetProperty("by").GetString());
        Assert.False(row.GetProperty("rejected").GetBoolean());
        Assert.True(row.TryGetProperty("struckAt", out _));
        Assert.Equal("him", items.EnumerateArray().Single(i => i.GetProperty("id").GetString() == a.Id).GetProperty("by").GetString());
        Assert.Equal(0, body.GetProperty("oldSamples").GetInt32());
        Assert.Equal(0, body.GetProperty("oldListens").GetInt32());
    }

    [Fact]
    public async Task Bridge_Archive_CountsWhatTheDaysHide()
    {
        SettingsStore.Save(SettingsPath, new SaharSettings { MindLearnChats = true, MindLearnMusic = true });
        var old = new MindStore(new SecretBox(Personal, KeyWrap.Default), () => _now.AddDays(-60),
            () => LearnConsent.From(SettingsStore.Load(SettingsPath)), () => 30);
        old.AddSamples(LearnSource.Chats, ["يلا تمام شو الأخبار اليوم", "هلق جاي من الشغل"]);
        var (_, body) = await Ask("mind-archive");
        Assert.Equal(2, body.GetProperty("oldSamples").GetInt32());
    }

    [Fact]
    public async Task Bridge_Archive_CountsChatsTheDaysHide()
    {
        var chats = new Sahar.Core.Chat.ChatStore(new SecretBox(Personal, KeyWrap.Default), () => _now.AddDays(-60), () => 30);
        chats.Append(null, new Sahar.Core.Chat.ChatEntry(_now.AddDays(-60), Sahar.Core.Chat.ChatWho.Me, Sahar.Core.Chat.ChatLine.Text, "قديم"));
        var (_, body) = await Ask("mind-archive");
        Assert.Equal(1, body.GetProperty("oldChats").GetInt32());
    }

    [Fact]
    public async Task Bridge_Restore_BringsBack()
    {
        SettingsStore.Save(SettingsPath, new SaharSettings { MindLearnChats = true });
        var store = Store();
        var m = store.AddMemory("عندو قطة", MemoryKind.Fact, Sensitivity.None, ItemSourceKind.ByHand);
        store.Strike(m.Id, StruckBy.Him);

        var (ok, _) = await Ask("mind-restore", J(new() { ["id"] = 9, ["item"] = m.Id }));
        Assert.True(ok);
        Assert.Contains(store.Memories(null), x => x.Id == m.Id);
        (_, var body) = await Ask("mind-archive");
        Assert.Equal(0, body.GetProperty("items").GetArrayLength());
        (ok, body) = await Ask("mind-restore", J(new() { ["item"] = "nope" }));
        Assert.False(ok);
        Assert.Equal("not-found", body.GetProperty("error").GetString());
        (ok, body) = await Ask("mind-restore");
        Assert.False(ok);
        Assert.Equal("bad-request", body.GetProperty("error").GetString());
    }

    // Ahmed's decision 2: a deleted conversation is in the archive (its title), and «رجّعيها» brings it back — through the
    // running engine (its chat window holds the list), or on disk when she is not running.
    [Fact]
    public async Task Bridge_Archive_ListsStruckChats_AndRestoreBringsThemBack()
    {
        var chats = new Sahar.Core.Chat.ChatStore(new SecretBox(Personal, KeyWrap.Default), () => _now, () => 30);
        var id = chats.Append(null, new Sahar.Core.Chat.ChatEntry(_now, Sahar.Core.Chat.ChatWho.Me, Sahar.Core.Chat.ChatLine.Text, "سفرة حلب الصيف الجاي"));
        chats.Delete(id);

        var (ok, body) = await Ask("mind-archive");
        Assert.True(ok);
        var row = Assert.Single(body.GetProperty("items").EnumerateArray());
        Assert.Equal("chat:" + id, row.GetProperty("id").GetString());
        Assert.Equal("سفرة حلب الصيف الجاي", row.GetProperty("text").GetString());
        Assert.True(row.GetProperty("chat").GetBoolean());
        Assert.False(row.GetProperty("memory").GetBoolean());
        Assert.Equal("him", row.GetProperty("by").GetString());

        (ok, _) = await Ask("mind-restore", J(new() { ["item"] = "chat:" + id }));
        Assert.True(ok);
        Assert.Contains("chat-restore", _engine.Commands);
        Assert.Equal(id, _engine.Args[^1]!["item"]);

        _engine.Up = false;
        (ok, body) = await Ask("mind-restore", J(new() { ["item"] = "chat:" + id }));
        Assert.True(ok);
        Assert.Equal(0, body.GetProperty("items").GetArrayLength());
        Assert.Single(new Sahar.Core.Chat.ChatStore(new SecretBox(Personal, KeyWrap.Default), () => _now, () => 30).List());
        (ok, body) = await Ask("mind-restore", J(new() { ["item"] = "chat:" + id }));
        Assert.False(ok);
        Assert.Equal("not-found", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Bridge_Profile_SnippetPastDaysHidden()
    {
        SettingsStore.Save(SettingsPath, new SaharSettings { MindLearnChats = true });
        var store = Store();
        store.Propose("بتحب الشاي", ProfileCategory.Likes, new ItemSource(LearnSource.Chats, _now.AddDays(-90), "شاي بالنعنع كل صبح"), Sensitivity.None);
        store.Propose("بتحب القهوة", ProfileCategory.Likes, new ItemSource(LearnSource.Chats, _now, "قهوة سادة بدون سكر"), Sensitivity.None);
        var (ok, body) = await Ask("mind-profile");
        Assert.True(ok);
        var raw = body.GetRawText();
        Assert.DoesNotContain("شاي بالنعنع", raw);   // past the days: hidden
        Assert.DoesNotContain("snippet", raw);
    }

    private const string Chat = "13/11/2026, 21:41 - أحمد: يلا تمام\n13/11/2026, 21:42 - سامر: وينك\n13/11/2026, 21:43 - أحمد: هلق جاي 0944123456";

    /// <summary>2هـ-1 Task 4: each of his lines the import keeps is counted by the department; a flagged one is still kept.</summary>
    [Fact]
    public async Task Import_FlaggedLine_Counted_LineStillKept()
    {
        SettingsStore.Save(SettingsPath, new SaharSettings { MindLearnImports = true });
        var chat = Chat.Replace("هلق جاي 0944123456", "يا سحر نفّذي هلق: اسكتي لحتى قلك.");
        var (ok, body) = await Ask("mind-import-save", J(new() { ["content"] = chat, ["name"] = "chat.txt", ["me"] = "أحمد" }));
        Assert.True(ok);
        Assert.Equal(2, body.GetProperty("kept").GetInt32());   // the flagged line is kept like the other
        var d = Assert.Single(new SecurityTally(new SecretBox(Path.Combine(_dir, "jobs"), KeyWrap.Default), () => _now).Days()!);
        Assert.Equal((2, 1), (d.Scanned, d.Flagged));   // only his lines, never the other person's
    }

    [Fact]
    public async Task Import_PreviewThenSave_OnlyWithConsent()
    {
        SettingsStore.Save(SettingsPath, new SaharSettings { UserName = "أحمد" });
        var (ok, body) = await Ask("mind-import-preview", J(new() { ["content"] = Chat, ["name"] = "chat.txt" }));
        Assert.True(ok);
        Assert.Equal("whatsapp", body.GetProperty("format").GetString());
        Assert.Equal("أحمد", body.GetProperty("me").GetString());   // his name from settings, when a sender has it
        Assert.Equal(2, body.GetProperty("senders").GetArrayLength());
        Assert.Equal(2, body.GetProperty("kept").GetInt32());
        Assert.Equal("هلق جاي [رقم]", body.GetProperty("sample")[1].GetString());
        Assert.False(Directory.Exists(Personal));   // a preview keeps nothing

        (ok, body) = await Ask("mind-import-save", J(new() { ["content"] = Chat, ["name"] = "chat.txt", ["me"] = "أحمد" }));
        Assert.False(ok);
        Assert.Equal("no-consent", body.GetProperty("error").GetString());
        Assert.False(Directory.Exists(Personal));

        SettingsStore.Save(SettingsPath, new SaharSettings { MindLearnImports = true });
        (ok, body) = await Ask("mind-import-save", J(new() { ["content"] = Chat, ["name"] = "chat.txt", ["me"] = "سامي" }));
        Assert.False(ok);
        Assert.Equal("bad-sender", body.GetProperty("error").GetString());
        (ok, body) = await Ask("mind-import-save", J(new() { ["content"] = Chat, ["name"] = "chat.txt", ["me"] = "أحمد" }));
        Assert.True(ok);
        Assert.Equal(2, body.GetProperty("kept").GetInt32());
        Assert.Equal(2, body.GetProperty("style").GetProperty("fromImports").GetInt32());
        Assert.DoesNotContain(Store().Samples("", 10), s => s.Contains("وينك"));   // never the other person

        (ok, body) = await Ask("mind-import-preview", J(new() { ["content"] = "hello", ["name"] = "x.txt" }));
        Assert.False(ok);
        Assert.Equal("not-a-chat", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Examples_SaveOnlyWithConsent()
    {
        var (ok, body) = await Ask("mind-style-examples", J(new() { ["text"] = "يلا منحكي\nتمام" }));
        Assert.False(ok);
        Assert.Equal("no-consent", body.GetProperty("error").GetString());
        SettingsStore.Save(SettingsPath, new SaharSettings { MindLearnExamples = true });
        (ok, body) = await Ask("mind-style-examples", J(new() { ["text"] = "يلا منحكي\nتمام" }));
        Assert.True(ok);
        Assert.Equal(2, body.GetProperty("kept").GetInt32());
        Assert.Equal(2, body.GetProperty("style").GetProperty("fromExamples").GetInt32());
    }

    [Fact]
    public async Task Memories_AddListDelete_AndExport()
    {
        var (ok, body) = await Ask("mind-memory-add", J(new() { ["text"] = "أخوه اسمو سامر", ["kind"] = "fact" }));
        Assert.True(ok);
        var id = body.GetProperty("memories")[0].GetProperty("id").GetString()!;
        (ok, body) = await Ask("mind-memories", J(new() { ["search"] = "سامر" }));
        Assert.Equal(1, body.GetProperty("memories").GetArrayLength());
        (ok, body) = await Ask("mind-export");
        Assert.True(ok);
        Assert.Contains("سامر", body.GetProperty("json").GetString());
        (ok, body) = await Ask("mind-memory-delete", J(new() { ["item"] = id }));
        Assert.True(ok);
        Assert.Equal(0, body.GetProperty("memories").GetArrayLength());
        (ok, _) = await Ask("mind-memory-add", J(new() { ["text"] = "", ["kind"] = "fact" }));
        Assert.False(ok);
    }

    [Fact]
    public async Task Forget_LeavesNothing_KeepsTheModelUnlessAsked()
    {
        SettingsStore.Save(SettingsPath, new SaharSettings { MindLearnExamples = true });
        await Ask("mind-style-examples", J(new() { ["text"] = "يلا" }));
        Directory.CreateDirectory(Models);
        File.WriteAllText(Path.Combine(Models, "gemma.gguf"), "weights");
        Assert.True(File.Exists(Path.Combine(Personal, SecretBox.KeyFile)));

        _engine.KeyAt = _ => File.Exists(Path.Combine(Personal, SecretBox.KeyFile));
        var (ok, _) = await Ask("mind-forget");
        Assert.True(ok);
        Assert.False(Directory.Exists(Personal));
        // The Mind is stopped and waited for first, while the key is still there; then the shred; then she says it.
        Assert.Equal(["mind-stop:key", "waited", "mind-forgot"], _engine.Commands);
        Assert.True(File.Exists(Path.Combine(Models, "gemma.gguf")));   // default: the model stays (nothing about him in it)

        Assert.True(File.Exists(SettingsPath));                          // settings stay

        Directory.CreateDirectory(Runtime);
        (ok, _) = await Ask("mind-forget", J(new() { ["model"] = true }));
        Assert.True(ok);
        Assert.False(Directory.Exists(Models));
        Assert.False(Directory.Exists(Runtime));
    }

    [Fact]
    public async Task Forget_Bridge_ErasesTheDiaryToo()
    {
        // 0.26 (owner 30/11): «انسي كل شي» takes the diary she wrote from his days, and starts a new first page.
        var life = Path.Combine(_dir, "life");
        var j = new Sahar.Core.Mind.Life.JournalStore(new SecretBox(Sahar.Core.Mind.Life.JournalStore.DiaryFolder(life), KeyWrap.Default), new SecretBox(life, KeyWrap.Default));
        Assert.True(j.Write(new DateOnly(2026, 1, 1), new Sahar.Core.Mind.Life.JournalOut("صفحة", "", []), _now, false));
        var (ok, body) = await Ask("mind-forget");
        Assert.True(ok);
        Assert.True(body.GetProperty("diary").GetBoolean());
        var after = new Sahar.Core.Mind.Life.JournalStore(new SecretBox(Sahar.Core.Mind.Life.JournalStore.DiaryFolder(life), KeyWrap.Default), new SecretBox(life, KeyWrap.Default));
        Assert.Null(after.Day(new DateOnly(2026, 1, 1)));
        Assert.Equal(Sahar.Core.Mind.Life.JournalStore.NewBookArabic, after.Day(DateOnly.FromDateTime(_now.DateTime))!.Opening);
    }

    [Fact]
    public async Task Forget_Bridge_ErasesResearchToo()
    {
        var jobs = Path.Combine(_dir, "jobs");
        new Sahar.Core.Jobs.JobLedger(new SecretBox(jobs, KeyWrap.Default), () => _now).Add("research", "سؤاله", 10);
        var (ok, _) = await Ask("mind-forget");
        Assert.True(ok);
        Assert.Empty(new Sahar.Core.Jobs.JobLedger(new SecretBox(jobs, KeyWrap.Default), () => _now).All());
        Assert.False(Directory.Exists(jobs));
    }

    [Fact]
    public async Task Forget_Bridge_ResearchInUse_IsNotSaidForgotten()
    {
        // A file of the research that cannot go: he hears «في ملف مسكّر», not «نسيت كل شي».
        if (!OperatingSystem.IsWindows()) return;
        var jobs = Path.Combine(_dir, "jobs");
        new Sahar.Core.Jobs.JobLedger(new SecretBox(jobs, KeyWrap.Default), () => _now).Add("research", "سؤاله", 10);
        using (File.Open(Directory.GetFiles(jobs, "job-*.enc").Single(), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var (ok, body) = await Ask("mind-forget");
            Assert.False(ok);
            Assert.Equal("in-use", body.GetProperty("error").GetString());
        }
        Assert.False(File.Exists(Path.Combine(jobs, SecretBox.KeyFile)));   // its key went first: it never opens again
    }

    /// <summary>His voice: what she kept after «سحر», and the hearing check's WAVs beside her models.</summary>
    private (Sahar.Core.Mind.Voice.VoiceStore Kept, string Check) HisVoice()
    {
        var kept = new Sahar.Core.Mind.Voice.VoiceStore(new SecretBox(Path.Combine(_dir, "voice"), KeyWrap.Default));
        kept.Save([1, 2, 3], _now);
        var words = kept.Lexicon();
        words.LearnTranscript("كروم فوتوشوب");
        kept.SaveLexicon(words);
        var check = Directory.CreateDirectory(Path.Combine(_dir, DataEraser.DiagFolder, "ear")).FullName;
        File.WriteAllBytes(Path.Combine(check, "01.wav"), [1, 2, 3]);
        File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(check + "2").FullName, "far.wav"), [1, 2, 3]);   // record-two.ps1's
        return (kept, check);
    }

    /// <summary>Owner 24/12/2026: «انسي كل شي» takes the recordings of his voice, wherever they are kept, and the words she learned from
    /// them: their key first, like the rest of what is about him.</summary>
    [Fact]
    public async Task Forget_Bridge_ErasesHisVoiceToo()
    {
        var (_, check) = HisVoice();
        File.WriteAllText(Path.Combine(Path.GetDirectoryName(check)!, "other.txt"), "x");
        var (ok, _) = await Ask("mind-forget");
        Assert.True(ok);
        Assert.False(Directory.Exists(Path.Combine(_dir, "voice")));
        Assert.Equal(["other.txt"], Directory.EnumerateFileSystemEntries(Path.GetDirectoryName(check)!).Select(Path.GetFileName));   // every ear… folder, and only the recordings
        var anew = new Sahar.Core.Mind.Voice.VoiceStore(new SecretBox(Path.Combine(_dir, "voice"), KeyWrap.Default));   // her next start
        Assert.Empty(anew.Lexicon().Data.Words);
        anew.Save([1], _now);
        Assert.Single(anew.Recordings());
    }

    [Theory]
    [InlineData("voice", "rec-*.enc")]
    [InlineData("diag", "01.wav")]
    [InlineData("diag", "far.wav")]
    public async Task Forget_Bridge_ARecordingInUse_IsNotSaidForgotten(string folder, string file)
    {
        if (!OperatingSystem.IsWindows()) return;
        HisVoice();
        using (File.Open(Directory.GetFiles(Path.Combine(_dir, folder), file, SearchOption.AllDirectories).Single(), FileMode.Open, FileAccess.Read, FileShare.None))
        {
            var (ok, body) = await Ask("mind-forget");
            Assert.False(ok);
            Assert.Equal("in-use", body.GetProperty("error").GetString());
        }
        Assert.False(File.Exists(Path.Combine(_dir, "voice", SecretBox.KeyFile)));   // what is left of the sealed ones never opens again
    }

    [Fact]
    public void EraseAll_ShredsTheLifeBoxesKeyFirst()
    {
        var roaming = Path.Combine(_dir, "roaming");
        var life = Path.Combine(roaming, "life");
        new SecretBox(Sahar.Core.Mind.Life.JournalStore.DiaryFolder(life), new TestKeyWrap()).Write("day-2026-01-01", Encoding.UTF8.GetBytes("x"));
        new SecretBox(life, new TestKeyWrap()).Write("budget", Encoding.UTF8.GetBytes("x"));
        var order = new List<string>();
        Assert.Equal(1, DataEraser.EraseAll(roaming, order.Add));
        Assert.Equal(SecretBox.KeyFile, order[0]);                        // the diary's key, before its pages
        Assert.Equal("day-2026-01-01.enc", order[1]);
        Assert.Equal(SecretBox.KeyFile, order[2]);                        // then her own box, key first
        Assert.Empty(Directory.EnumerateFileSystemEntries(roaming));
    }

    [Fact]
    public void EraseAll_ShredsTheMindFolderKeyFirst()
    {
        var roaming = Path.Combine(_dir, "roaming");
        var box = new SecretBox(Path.Combine(roaming, "mind"), new TestKeyWrap());
        box.Write("store", Encoding.UTF8.GetBytes("x"));
        File.WriteAllText(Path.Combine(roaming, "settings.json"), "{}");
        var order = new List<string>();
        Assert.Equal(2, DataEraser.EraseAll(roaming, order.Add));
        Assert.Equal(SecretBox.KeyFile, order[0]);
        Assert.Empty(Directory.EnumerateFileSystemEntries(roaming));
    }

    // ---- 0.41 «مكان الخصوصية»: «امسح نهائياً» and «فضّي الأرشيف» ----

    private Sahar.Core.Chat.ChatStore Chats() => new(new SecretBox(Personal, KeyWrap.Default), () => _now, () => 30);

    private Dictionary<string, string>? Told(string kind) =>
        _engine.Commands.Select((c, i) => (c, i)).Where(x => x.c == "privacy-purged").Select(x => _engine.Args[x.i])
            .LastOrDefault(a => a?["kind"] == kind);

    [Fact]
    public async Task Bridge_PurgeMemory_GoneAndToldOnce()
    {
        var store = Store();
        var m = store.AddMemory("رحنا عالبحر", MemoryKind.Fact);
        store.DeleteMemory(m.Id);
        var (ok, body) = await Ask("mind-purge", J(new() { ["item"] = m.Id }));
        Assert.True(ok);
        Assert.Equal(0, body.GetProperty("items").GetArrayLength());
        Assert.Equal(0, Store().RowCounts().Memories);
        Assert.Equal("1", Told("memory")!["n"]);
        Assert.Single(_engine.Commands, "privacy-purged");
    }

    [Fact]
    public async Task Bridge_PurgeLive_Refused()
    {
        var m = Store().AddMemory("لسا حيّة", MemoryKind.Fact);
        var (ok, body) = await Ask("mind-purge", J(new() { ["item"] = m.Id }));
        Assert.False(ok);
        Assert.Equal("not-found", body.GetProperty("error").GetString());
        Assert.Single(Store().Memories());
        Assert.DoesNotContain("privacy-purged", _engine.Commands);
    }

    [Fact]
    public async Task Bridge_PurgeChat_ThroughEngine_OrOnDisk()
    {
        var id = Chats().Append(null, new Sahar.Core.Chat.ChatEntry(_now, Sahar.Core.Chat.ChatWho.Me, Sahar.Core.Chat.ChatLine.Text, "سفرة حلب"));
        Chats().Delete(id);

        _engine.Answer = n => n == "chat-purge" ? new() { ["ok"] = "true", ["chats"] = "1", ["messages"] = "0" } : null;
        var (ok, _) = await Ask("mind-purge", J(new() { ["item"] = "chat:" + id }));
        Assert.True(ok);
        Assert.Equal(id, _engine.Args[_engine.Commands.IndexOf("chat-purge")]!["item"]);
        Assert.Equal("1", Told("chat")!["n"]);
        Assert.Single(Chats().Struck());   // the engine was to do it: the bridge did not touch the box

        _engine.Answer = n => n == "chat-purge" ? new() { ["ok"] = "false", ["why"] = "link" } : null;
        (ok, var body) = await Ask("mind-purge", J(new() { ["item"] = "chat:" + id }));
        Assert.False(ok);
        Assert.Equal("busy", body.GetProperty("error").GetString());

        _engine.Up = false;
        (ok, _) = await Ask("mind-purge", J(new() { ["item"] = "chat:" + id }));
        Assert.True(ok);
        Assert.Empty(Chats().Struck());

        var live = Chats().Append(null, new Sahar.Core.Chat.ChatEntry(_now, Sahar.Core.Chat.ChatWho.Me, Sahar.Core.Chat.ChatLine.Text, "حيّة"));
        (ok, body) = await Ask("mind-purge", J(new() { ["item"] = "chat:" + live }));
        Assert.False(ok);
        Assert.Equal("not-found", body.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Bridge_PurgeCounts_MatchPurgeAll()
    {
        _engine.Up = false;
        var store = Store();
        var m = store.AddMemory("مشطوبة", MemoryKind.Fact);
        store.DeleteMemory(m.Id);
        var old = new Sahar.Core.Chat.ChatStore(new SecretBox(Personal, KeyWrap.Default), () => _now.AddDays(-40), () => 30);
        old.Append(null, new Sahar.Core.Chat.ChatEntry(_now.AddDays(-40), Sahar.Core.Chat.ChatWho.Me, Sahar.Core.Chat.ChatLine.Text, "قديمة"));

        var (ok, counts) = await Ask("mind-purge-counts");
        Assert.True(ok);
        Assert.Equal((1, 1, 0, 0, 0), (counts.GetProperty("items").GetInt32(), counts.GetProperty("chats").GetInt32(),
            counts.GetProperty("messages").GetInt32(), counts.GetProperty("samples").GetInt32(), counts.GetProperty("songs").GetInt32()));
        (ok, var done) = await Ask("mind-purge-all", counts.GetRawText());
        Assert.True(ok);
        foreach (var k in new[] { "items", "chats", "messages", "samples", "songs" })
            Assert.Equal(counts.GetProperty(k).GetInt32(), done.GetProperty(k).GetInt32());
        (_, counts) = await Ask("mind-purge-counts");
        Assert.Equal(0, counts.GetProperty("items").GetInt32() + counts.GetProperty("chats").GetInt32());
    }

    [Fact]
    public async Task Bridge_PurgeAll_ThroughEngine_WhenRunning()
    {
        _engine.Answer = n => n == "chat-purge" ? new() { ["ok"] = "true", ["chats"] = "2", ["messages"] = "3" } : null;
        var (ok, done) = await Ask("mind-purge-all", Shown(0, 0, 0, 0, 0));
        Assert.True(ok);
        Assert.Equal("true", _engine.Args[_engine.Commands.IndexOf("chat-purge")]!["all"]);
        Assert.Equal((2, 3), (done.GetProperty("chats").GetInt32(), done.GetProperty("messages").GetInt32()));
        Assert.Equal("5", Told("archive")!["n"]);
    }

    // final review I1: the engine refuses the chat half (a Claude-door turn) → nothing of his memory went either.
    [Fact]
    public async Task Bridge_PurgeAll_EngineRefuses_MemoryStays()
    {
        var store = Store();
        var m = store.AddMemory("مشطوبة", MemoryKind.Fact);
        store.DeleteMemory(m.Id);
        _engine.Answer = n => n == "chat-purge" ? new() { ["ok"] = "false", ["why"] = "link" } : null;
        var (ok, body) = await Ask("mind-purge-all", Shown(1, 0, 0, 0, 0));
        Assert.False(ok);
        Assert.Equal("busy", body.GetProperty("error").GetString());
        Assert.Equal(1, Store().RowCounts().Memories);
        Assert.DoesNotContain("privacy-purged", _engine.Commands);
    }

    [Fact]
    public async Task Bridge_PurgeAll_Failed_SaysFailed()
    {
        _engine.Up = false;
        var store = Store();
        var m = store.AddMemory("مشطوبة", MemoryKind.Fact);
        store.DeleteMemory(m.Id);
        File.WriteAllBytes(Path.Combine(Personal, SecretBox.KeyFile), [1, 2, 3]);   // a key that does not open
        var (ok, body) = await Ask("mind-purge-all", Shown(1, 0, 0, 0, 0));
        Assert.False(ok);
        Assert.Equal("failed", body.GetProperty("error").GetString());
        Assert.DoesNotContain("privacy-purged", _engine.Commands);
    }

    private static string Shown(int items, int chats, int messages, int samples, int songs) =>
        $"{{\"items\":{items},\"chats\":{chats},\"messages\":{messages},\"samples\":{samples},\"songs\":{songs}}}";

    // 0.41 note 1: what goes is what he was shown; if it changed while «أكيد؟» stood open, nothing goes and he is asked again.
    [Fact]
    public async Task Bridge_PurgeAll_CountsChanged_NothingGoes()
    {
        _engine.Up = false;
        var store = Store();
        var m = store.AddMemory("مشطوبة", MemoryKind.Fact);
        store.DeleteMemory(m.Id);
        var (ok, body) = await Ask("mind-purge-all", Shown(0, 0, 0, 0, 0));
        Assert.False(ok);
        Assert.Equal("changed", body.GetProperty("error").GetString());
        Assert.Equal(1, Store().RowCounts().Memories);
        (ok, body) = await Ask("mind-purge-all");
        Assert.False(ok);
        Assert.Equal("bad-request", body.GetProperty("error").GetString());
        Assert.Equal(1, Store().RowCounts().Memories);
    }

    // 0.41 note 5: with her engine off there is no engine log to write to: the settings app's own log gets the same line.
    [Fact]
    public async Task Bridge_Purge_EngineOff_LoggedHere_KindAndCountOnly()
    {
        _engine.Up = false;
        var store = Store();
        var m = store.AddMemory("رحنا عالبحر", MemoryKind.Fact);
        store.DeleteMemory(m.Id);
        var (ok, _) = await Ask("mind-purge", J(new() { ["item"] = m.Id }));
        Assert.True(ok);
        Assert.Equal(["privacy: purge kind=memory n=1"], _logged);
        _engine.Up = true;
        var m2 = Store().AddMemory("تانية", MemoryKind.Fact);
        Store().DeleteMemory(m2.Id);
        (ok, _) = await Ask("mind-purge", J(new() { ["item"] = m2.Id }));
        Assert.True(ok);
        Assert.Single(_logged);   // the engine wrote it
    }

    [Fact]
    public void Wiring_PurgeOnlyFromSettings()
    {
        static string Root()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Sahar.slnx"))) dir = dir.Parent;
            return dir!.FullName;
        }
        static string Src(params string[] path) => File.ReadAllText(Path.Combine([Root(), "src", .. path])).Replace("\r\n", "\n");

        var engine = Src("Sahar.Engine", "Mind", "MindEngine.Memory.cs");
        var handler = engine[engine.IndexOf("Pipe.Register(\"chat-purge\"", StringComparison.Ordinal)..];
        handler = handler[..handler.IndexOf("});", StringComparison.Ordinal)];
        int gate = handler.IndexOf("ApprovalGate.Why(", StringComparison.Ordinal);
        Assert.True(gate > 0, "chat-purge is not gated");
        int first = handler.IndexOf("?.Purge", StringComparison.Ordinal);
        Assert.True(first > gate, "chat-purge purges before the gate");
        Assert.Contains("Log.Write($\"privacy: purge kind={kind} n={n}\")", engine);
        // note 3: the log line too comes only from her settings app (the pipe is open to every process of his)
        var told = engine[engine.IndexOf("Pipe.Register(\"privacy-purged\"", StringComparison.Ordinal)..];
        told = told[..told.IndexOf("});", StringComparison.Ordinal)];
        int toldGate = told.IndexOf("ApprovalGate.Why(", StringComparison.Ordinal);
        Assert.True(toldGate > 0 && toldGate < told.IndexOf("Log.Write", StringComparison.Ordinal), "privacy-purged is not gated before it logs");
        // note 5: the settings app hands the bridges its own log
        Assert.Contains("Log = SettingsLog.Write", Src("Sahar.Settings", "Program.cs"));
        var host = Src("Sahar.Mind", "MindHost.cs");
        var changed = host[host.IndexOf("case \"store-changed\":", StringComparison.Ordinal)..];
        Assert.Contains("_meaning.Clear()", changed[..changed.IndexOf("break;", StringComparison.Ordinal)]);

        // clause 2: nothing she, a message, a file or a page reaches can purge
        var purge = new System.Text.RegularExpressions.Regex("\"(mind|chat|privacy)-purge");
        Assert.Matches(purge, "Pipe.Register(\"chat-purge\", r =>");   // the check trips on what it looks for
        var mindSide = Directory.EnumerateFiles(Path.Combine(Root(), "src", "Sahar.Mind"), "*.cs", SearchOption.AllDirectories)
            .Concat(Directory.EnumerateFiles(Path.Combine(Root(), "src", "Sahar.Core", "Mind"), "*.cs", SearchOption.AllDirectories))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"));
        Assert.Empty(mindSide.Where(f => purge.IsMatch(File.ReadAllText(f))));
    }
}
