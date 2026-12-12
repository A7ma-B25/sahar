using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Mind.Life;

/// <summary>One day of her diary as the «دفتري» page reads it. <see cref="Opening"/>: the fixed first line of a new
/// diary after «انسي كل شي» (written by code, never by the model).</summary>
public sealed record JournalDay(DateOnly Day, string? Entry, DateTimeOffset? WrittenAt, bool CatchUp,
    IReadOnlyList<(DateTimeOffset At, string Text)> Notes, string? Opening = null);

/// <summary>«شو تغيّر فيني» (spec §4.1, §4.4): one change to herself, with its undo. Empty in 0.26; written from 0.27.</summary>
public sealed record ChangeItem(DateTimeOffset At, string Kind, string Line, string? UndoToken);

/// <summary>
/// 0.26 «دفتري» (spec §3, §4.1; owner 30/11 «الدفتر إلها»): her diary, one encrypted file a day in its own box
/// (<c>%AppData%\Sahar\life\journal</c>, its own key: «انسي كل شي» shreds it), and her own things in the life box beside
/// it (<c>life\</c>: the day's brain budget and «شو تغيّر فيني», which no forget touches). An entry is never written
/// over, and there is no edit, delete or clear here at all. Read failures read as "nothing"; write failures return
/// false. Never logs.
/// </summary>
public sealed class JournalStore(ISecretBox diary, ISecretBox life)
{
    public const string DayPrefix = "day-", BudgetName = "budget", ChangesName = "changes";
    public const string NewBookArabic = "بلّشت دفتر جديد اليوم.", NewBookEnglish = "I started a new diary today.";

    /// <summary>The diary's own box inside her life folder (<c>life\journal</c>).</summary>
    public static string DiaryFolder(string lifeFolder) => Path.Combine(lifeFolder, "journal");

    /// <summary>Her diary and her life box under <paramref name="lifeFolder"/> (%AppData%\Sahar\life in production).</summary>
    public static JournalStore Open(string lifeFolder, IKeyWrap wrap) =>
        new(new SecretBox(DiaryFolder(lifeFolder), wrap), new SecretBox(lifeFolder, wrap));

    private static string Name(DateOnly day) => DayPrefix + day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    /// <summary>Her page for the day, with the review's summary. False when that day already has a page (never
    /// overwritten) or the box would not take it.</summary>
    public bool Write(DateOnly day, JournalOut o, DateTimeOffset at, bool catchUp) => Change(day, d =>
    {
        if (d.Entry is not null) return false;
        d.Entry = o.Entry;
        d.Summary = o.Summary.Length > 0 ? o.Summary : null;
        d.WrittenAt = at;
        d.CatchUp = catchUp;
        return true;
    });

    /// <summary>A short note on a strong moment. No daily cap (0.26.1 #7: her thinking-time budget is the only limit); a note
    /// identical to one already written that day (trimmed, whitespace collapsed) is refused.</summary>
    public bool AddNote(DateOnly day, DateTimeOffset at, string text) => Change(day, d =>
    {
        if (string.IsNullOrWhiteSpace(text)) return false;
        var key = Squash(text);
        if (d.Notes.Any(n => Squash(n.Text) == key)) return false;
        d.Notes.Add(new NoteRow(at, text));
        return true;
    });

    private static string Squash(string t) => string.Join(' ', t.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    /// <summary>After «انسي كل شي»: the new diary's first page, the fixed line only (owner 30/11).</summary>
    public bool NewBook(DateOnly day, DateTimeOffset at, bool english) => Change(day, d =>
    {
        if (d.Opening is not null) return false;
        d.Opening = english ? NewBookEnglish : NewBookArabic;
        d.OpenedAt = at;
        return true;
    });

    public JournalDay? Day(DateOnly day)
    {
        if (Load(day) is not { } d) return null;
        return new JournalDay(day, d.Entry, d.WrittenAt, d.CatchUp, [.. d.Notes.Select(n => (n.At, n.Text))], d.Opening);
    }

    public IReadOnlyList<DateOnly> Days() =>
    [
        .. diary.Names()
            .Where(n => n.StartsWith(DayPrefix, StringComparison.Ordinal))
            .Select(n => DateOnly.TryParseExact(n[DayPrefix.Length..], "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? d : (DateOnly?)null)
            .OfType<DateOnly>()
            .Order(),
    ];

    /// <summary>How many notes she wrote on <paramref name="day"/> — the count only (0.26.1 #3: the prompts say "N notes",
    /// never what they say). 0 when the day has no page or the box would not open.</summary>
    public int NoteCount(DateOnly day) => Load(day)?.Notes.Count ?? 0;

    /// <summary>The day review's 2–3 lines (tomorrow's page reads them).</summary>
    public string? Summary(DateOnly day) => Load(day)?.Summary;

    /// <summary>Her brain's seconds for inner life, and the day they belong to.</summary>
    public (int Seconds, DateOnly Day) Used()
    {
        var b = Read(life, BudgetName, JournalJson.Default.BudgetData);
        return b is not null && DateOnly.TryParseExact(b.Day, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var d) ? (b.Seconds, d) : (0, default);
    }

    public int UsedOn(DateOnly day) => Used() is var (s, d) && d == day ? s : 0;

    public bool AddUsed(DateOnly day, int seconds)
    {
        try
        {
            if (!life.TryRead(BudgetName, out _)) return false;   // audit 2026-12-12: busy is not "nothing used" (it reset the budget)
            int before = UsedOn(day);
            life.Write(BudgetName, JsonSerializer.SerializeToUtf8Bytes(
                new BudgetData(day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), before + Math.Max(0, seconds)), JournalJson.Default.BudgetData));
            return true;
        }
        catch (Exception e) when (e is MindStoreException or IOException or UnauthorizedAccessException) { return false; }
    }

    public IReadOnlyList<ChangeItem> Changes() => Read(life, ChangesName, JournalJson.Default.ListChangeItem) ?? [];

    public const int ChangesKept = 200;

    /// <summary>0.28: one more line in «شو تغيّر فيني» (the newest last, the oldest of <see cref="ChangesKept"/> go).</summary>
    public bool AddChange(ChangeItem item)
    {
        try
        {
            if (!life.TryRead(ChangesName, out _)) return false;   // busy or locked: never start over an unread list
            life.Write(ChangesName, JsonSerializer.SerializeToUtf8Bytes([.. Changes().Append(item).TakeLast(ChangesKept)], JournalJson.Default.ListChangeItem));
            return true;
        }
        catch (Exception e) when (e is MindStoreException or IOException or UnauthorizedAccessException) { return false; }
    }

    // ---- the box ----

    private DiaryDay? Load(DateOnly day) => Read(diary, Name(day), JournalJson.Default.DiaryDay);

    private bool Change(DateOnly day, Func<DiaryDay, bool> change)
    {
        try
        {
            // Audit 2026-12-12: busy or locked is not an empty day (it wrote the page over), nor is a page that will not parse.
            if (!diary.TryRead(Name(day), out var bytes)) return false;
            DiaryDay d;
            if (bytes is null) d = new DiaryDay();
            else if (Parse(bytes) is { } read) d = read;
            else return false;
            if (!change(d)) return false;
            diary.Write(Name(day), JsonSerializer.SerializeToUtf8Bytes(d, JournalJson.Default.DiaryDay));
            return true;
        }
        catch (Exception e) when (e is MindStoreException or IOException or UnauthorizedAccessException) { return false; }
    }

    private static DiaryDay? Parse(byte[] bytes)
    {
        try { return JsonSerializer.Deserialize(bytes, JournalJson.Default.DiaryDay); }
        catch (JsonException) { return null; }
    }

    private static T? Read<T>(ISecretBox box, string name, System.Text.Json.Serialization.Metadata.JsonTypeInfo<T> info) where T : class
    {
        try
        {
            return box.Read(name) is { } bytes ? JsonSerializer.Deserialize(bytes, info) : null;
        }
        catch (JsonException) { return null; }
    }
}

internal sealed class DiaryDay
{
    public string? Entry { get; set; }
    public string? Summary { get; set; }
    public DateTimeOffset? WrittenAt { get; set; }
    public bool CatchUp { get; set; }
    public List<NoteRow> Notes { get; set; } = [];
    public string? Opening { get; set; }
    public DateTimeOffset? OpenedAt { get; set; }
}

internal sealed record NoteRow(DateTimeOffset At, string Text);

internal sealed record BudgetData(string Day, int Seconds);

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = false)]
[JsonSerializable(typeof(DiaryDay))]
[JsonSerializable(typeof(BudgetData))]
[JsonSerializable(typeof(List<ChangeItem>))]
internal sealed partial class JournalJson : JsonSerializerContext;
