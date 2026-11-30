using System.Text.Json;
using System.Text.Json.Serialization;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Mind.Life;

/// <summary>
/// 0.26: the engine's diary schedule — the last day she wrote, today's notes and the last note's family, and today's
/// journal tries (a bad page is retried once; a refused budget stops the day). Dates, counts and a family wire only;
/// kept in her life box (<c>schedule</c>) so a restart never writes twice. Never throws.
/// </summary>
public sealed record DiaryState(DateOnly? LastJournalDay, DateOnly? NotesDay, int NotesToday, string? LastNoteFamily, DateOnly? TriesDay, int Tries)
{
    public const string Name = "schedule";
    public const int MaxTries = 2;

    public static readonly DiaryState Empty = new(null, null, 0, null, null, 0);

    public int NotesOn(DateOnly day) => NotesDay == day ? NotesToday : 0;
    public string? FamilyOn(DateOnly day) => NotesDay == day ? LastNoteFamily : null;
    public bool MayTry(DateOnly day) => TriesDay != day || Tries < MaxTries;

    public DiaryState Noted(DateOnly day, string family) => this with { NotesDay = day, NotesToday = NotesOn(day) + 1, LastNoteFamily = family };
    public DiaryState Tried(DateOnly day) => this with { TriesDay = day, Tries = (TriesDay == day ? Tries : 0) + 1 };
    public DiaryState GaveUp(DateOnly day) => this with { TriesDay = day, Tries = MaxTries };

    public static DiaryState Load(ISecretBox box)
    {
        try
        {
            return box.Read(Name) is { } b ? JsonSerializer.Deserialize(b, DiaryStateJson.Default.DiaryState) ?? Empty : Empty;
        }
        catch (JsonException) { return Empty; }
    }

    public static bool Save(ISecretBox box, DiaryState s)
    {
        try
        {
            box.Write(Name, JsonSerializer.SerializeToUtf8Bytes(s, DiaryStateJson.Default.DiaryState));
            return true;
        }
        catch (Exception e) when (e is MindStoreException or IOException or UnauthorizedAccessException) { return false; }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(DiaryState))]
internal sealed partial class DiaryStateJson : JsonSerializerContext;
