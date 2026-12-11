using System.Text.Json.Serialization;

namespace Sahar.Core.Mind.Memory;

/// <summary>Her two voices (spec §7.1): complementary (default) is Sahar herself; Self drafts as he would write.</summary>
public enum MindVoice { Complementary, Self }

/// <summary>The four learning sources (owner answer: all four, opt-in EACH): her chats with him, chats he exports
/// (WhatsApp/Telegram; only his own lines kept), examples he writes, and music titles + times (local only).</summary>
public enum LearnSource { Chats, Imports, Examples, Music }

public enum ProfileCategory { Likes, UnderPressure, WhatHelps, Routines, Values, Style, People, Goals }
public enum Confidence { Low, Medium, High }
/// <summary>Only Confirmed and Edited items shape her (spec §7.2); Proposed never reaches the prompt.</summary>
public enum ItemStatus { Proposed, Confirmed, Edited, Rejected }
/// <summary>Spec §7.6: anything but None needs explicit consent each time; reflection drops it.</summary>
public enum Sensitivity { None, Health, Religion, Politics, Sexuality, Ethnicity, Money, Legal, Family, OtherPeople, Other }

/// <summary>Where an item came from: the source kind, when, and an optional short snippet (≤ 80 chars).</summary>
public sealed record ItemSource(LearnSource Kind, DateTimeOffset At, string? Snippet = null);

/// <summary>One line of «شو فهمت عنك» (spec §7.2). <see cref="Confidence"/> comes from a Core rule over
/// <see cref="Sources"/> (count, independence, recency), never from the model.</summary>
public sealed record ProfileItem(
    string Id, string Text, ProfileCategory Category, IReadOnlyList<ItemSource> Sources, Confidence Confidence,
    ItemStatus Status, Sensitivity Sensitive, DateTimeOffset CreatedAt, DateTimeOffset? ConfirmedAt = null,
    DateTimeOffset? StruckAt = null, StruckBy? StruckBy = null)
{
    public bool ShapesHer => Status is ItemStatus.Confirmed or ItemStatus.Edited;
    /// <summary>2هـ-2: nothing is removed, it is struck (dated); a row is live until then.</summary>
    [JsonIgnore] public bool IsLive => StruckAt is null;
}

/// <summary>Who struck a row: he did, the tidy-up (his word), or the days passed (his «خلّي حكينا» / the sample caps).</summary>
public enum StruckBy { Him, Tidy, Days }

/// <summary>Spec §5.1: where a memory came from.</summary>
public enum ItemSourceKind { Chat, Import, Example, ByHand }

/// <summary>A struck item in the archive, newest strike first.</summary>
public sealed record ArchivedItem(string Id, string Text, bool IsMemory, DateTimeOffset StruckAt, StruckBy By, bool WasRejected);

public enum MemoryKind { Fact, Preference, Goal, Event }

/// <summary>A confirmed memory (from a proposal he accepted, or added by hand).</summary>
public sealed record MemoryItem(string Id, string Text, MemoryKind Kind, DateTimeOffset At, Sensitivity Sensitive = Sensitivity.None,
    DateTimeOffset? StruckAt = null, StruckBy? StruckBy = null, ItemSourceKind? Source = null, DateTimeOffset? ConfirmedAt = null)
{
    [JsonIgnore] public bool IsLive => StruckAt is null;
}

/// <summary>His writing style in plain words (spec §7.1) plus the counts behind it.</summary>
public sealed record StyleCard(string SummaryAr, int Samples, int FromImports, int FromExamples);

/// <summary>Each source's consent (owner: opt-in each). Default all off until he says yes. Kept in settings.json
/// (MindLearnChats/Imports/Examples/Music, editable on «عقلي»); the store reads it through a delegate.</summary>
public sealed record LearnConsent(bool Chats = false, bool Imports = false, bool Examples = false, bool Music = false)
{
    public static LearnConsent From(Settings.SaharSettings s) => new(s.MindLearnChats, s.MindLearnImports, s.MindLearnExamples, s.MindLearnMusic);

    public bool Any => Chats || Imports || Examples || Music;

    public bool Allows(LearnSource s) => s switch
    {
        LearnSource.Chats => Chats,
        LearnSource.Imports => Imports,
        LearnSource.Examples => Examples,
        LearnSource.Music => Music,
        _ => false,
    };
}

/// <summary>
/// The Mind's personal store (stream B): profile, memories, style samples, episodes; everything encrypted at rest
/// (AES-256-GCM, key wrapped with DPAPI CurrentUser), two writers (settings app + Mind) under a named mutex, like
/// SettingsStore. Every method is safe to call with nothing stored. Never logs text.
/// </summary>
public interface IMindStore
{
    IReadOnlyList<ProfileItem> Profile();
    /// <summary>A new proposal; null when a rejected item with the same text exists (kept as a hash) or the source
    /// has no consent (<see cref="LearnConsent"/>). Sensitive proposals stay Proposed and need his explicit yes.</summary>
    ProfileItem? Propose(string text, ProfileCategory category, ItemSource source, Sensitivity sensitive);
    bool Confirm(string id);
    bool Edit(string id, string text);
    bool Reject(string id);
    bool Delete(string id);
    /// <summary>2هـ-2: strikes a live profile item or memory (dated, kept in <see cref="Archive"/>); false when none live has the id.</summary>
    bool Strike(string id, StruckBy by);
    /// <summary>2هـ-2 Task 5 review: a box fix moves all or nothing. Under ONE hold of the lock and ONE write: every target in
    /// <paramref name="strike"/> and <paramref name="confirm"/> must be live and still what <paramref name="seen"/> says (its
    /// <c>MindStore.Seen</c> fingerprint); only then are all struck / confirmed. False (nothing written) when one changed since; an <see cref="IOException"/> (nothing written)
    /// when the store could not be read or written, so a failed write is never told as «changed».</summary>
    bool ApplyFix(IReadOnlyDictionary<string, string> seen, IReadOnlyList<string> strike, IReadOnlyList<string> confirm, StruckBy by);
    /// <summary>Brings a struck item back: a rejected one as a proposal with its block lifted, the rest as they were.</summary>
    bool Restore(string id);
    /// <summary>R4: chat samples / listens the days hide (not struck; raising the days brings them back).</summary>
    int OldSamples();
    int OldListens();
    /// <summary>Everything struck (profile items and memories), newest strike first.</summary>
    IReadOnlyList<ArchivedItem> Archive();
    /// <summary>The confirmed items for a turn, most relevant to <paramref name="line"/> first, within a token budget.</summary>
    IReadOnlyList<ProfileItem> ForPrompt(string line, int maxTokens);

    IReadOnlyList<MemoryItem> Memories(string? search = null);
    MemoryItem AddMemory(string text, MemoryKind kind, Sensitivity sensitive = Sensitivity.None, ItemSourceKind? source = null);
    bool DeleteMemory(string id);

    StyleCard Style();
    /// <summary>His own lines as style samples (already filtered to his lines and scrubbed); returns how many were kept.</summary>
    int AddSamples(LearnSource source, IEnumerable<string> lines);
    /// <summary>The nearest samples to a topic (few-shot for Self voice).</summary>
    IReadOnlyList<string> Samples(string topic, int count);

    /// <summary>«انسي كل شي»: the key is deleted first (crypto-shred), then the whole mind folder.</summary>
    void ForgetAll();
    /// <summary>«صدّري ذاكرتي»: readable JSON (unencrypted; the page warns).</summary>
    string Export();
}

/// <summary>Encrypted files under %AppData%\Sahar\mind (stream B owns the crypto). Other streams store their own
/// personal data (the action log) through this, never as plain files.</summary>
public interface ISecretBox
{
    byte[]? Read(string name);
    void Write(string name, ReadOnlySpan<byte> data);
    void Delete(string name);

    /// <summary>Review I5 (0.16): like <see cref="Read"/>, but false when the box could not be read this moment (busy,
    /// locked) — not the same as a file that is not there (true, null).</summary>
    bool TryRead(string name, out byte[]? data)
    {
        data = Read(name);
        return true;
    }

    /// <summary>0.27 Task 21: get-or-create in ONE step. The default reads then writes (fakes); <see cref="SecretBox"/> does both under one
    /// hold of the cross-process lock, so two processes never create two different values. null = the box cannot be read this
    /// moment (busy, locked): nothing is written.</summary>
    byte[]? GetOrCreate(string name, Func<byte[]> make)
    {
        if (!TryRead(name, out var data)) return null;
        if (data is { Length: > 0 }) return data;
        var made = make();
        Write(name, made);
        return made;
    }

    /// <summary>The names in the box (for pruning files no index names); empty when it cannot say.</summary>
    IReadOnlyList<string> Names() => [];

    /// <summary>0.32: moves a file that does not open aside (never written over), so the name starts empty; false when nothing
    /// was moved (busy, locked, no such file).</summary>
    bool KeepAside(string name) => false;
}
