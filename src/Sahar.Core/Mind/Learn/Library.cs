using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Json.Serialization.Metadata;
using Sahar.Core.Mind.Learn.Readers;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Mind.Learn;

public static class SourceKind
{
    public const string Web = "web", Pdf = "pdf", Word = "word", Text = "text", Audio = "audio", Picture = "picture", YouTube = "youtube";
}

/// <summary>Where a source is: waiting, being studied, studied, or it could not be read (<see cref="Source.Problem"/> says why).</summary>
public static class SourceState
{
    public const string Queued = "queued", Studying = "studying", Ready = "ready", Failed = "failed";
}

/// <summary>May this source be read now: go | it took her Mind down twice | the write was refused (it is not opened).</summary>
public enum ReadStart { Go, TooMany, Busy }

/// <summary>One thing he gave her to study. <see cref="Ref"/>: its link or file (encrypted with the rest, never logged).
/// <see cref="Tries"/> (0.32.0): readings that began and never ended.</summary>
public sealed record Source(string Id, string Kind, string Label, bool His, int Chunks, int Done, string? Summary,
    string Ref = "", string State = SourceState.Queued, string? Problem = null, DateTimeOffset At = default, string? Skill = null, int? Quiz = null,
    int Tries = 0)
{
    public static Source New(string kind, string label, string @ref, bool his, DateTimeOffset at) =>
        new(Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(6)), kind, Learn.Skill.Line(label), his, 0, 0, null, @ref, At: at);
}

/// <summary>A long reading so far: <see cref="Parts"/> of <see cref="Total"/> (null or empty: nothing was heard there).</summary>
public sealed record ReadParts(int Total, IReadOnlyList<string?> Parts)
{
    public static ReadParts None { get; } = new(0, []);
}

/// <summary>
/// 0.28 Task 2: her library. A source from a public link is hers (<c>learn</c>); one from his own files is kept in
/// <c>learn\his</c>, which every forget and erase shreds. Each source has its own files: itself, its pieces (written once),
/// her notes, its vectors, and what a long reading has so far. Reads that fail read as nothing; writes that fail return false. Never logs.
/// </summary>
public sealed class Library(ISecretBox hers, ISecretBox his)
{
    private const string P = "lib-", PiecesEnd = "-pieces", NotesEnd = "-notes", VectorsEnd = "-vec", ReadEnd = "-read";
    private static readonly string[] Ends = ["", VectorsEnd, NotesEnd, PiecesEnd, ReadEnd];
    private readonly Lock _writes = new();   // her study, her indexing and her reading write side by side in one process

    public static Library Open(string learnFolder, IKeyWrap wrap) =>
        new(new SecretBox(learnFolder, wrap), new SecretBox(Settings.DataEraser.HisLearnFolder(learnFolder), wrap));

    public IReadOnlyList<Source> All() =>
    [
        .. new[] { hers, his }
            .SelectMany(b => b.Names().Where(n => n.StartsWith(P, StringComparison.Ordinal) && Good(n[P.Length..])).Select(n => Load(b, n[P.Length..])))
            .OfType<Source>().OrderBy(s => s.At).ThenBy(s => s.Id, StringComparer.Ordinal),
    ];

    public Source? Find(string id) => Good(id) ? Load(hers, id) ?? Load(his, id) : null;

    public bool Add(Source s) => Good(s.Id) && Put(Box(s), P + s.Id, s, LearnJson.Default.Source);

    public bool Update(string id, Func<Source, Source> change)
    {
        lock (_writes) return Find(id) is { } s && change(s) is { } after && after.Id == s.Id && after.His == s.His && Add(after);
    }

    /// <summary>What <see cref="GiveLink"/>, <see cref="GiveFile"/> and <see cref="Retry"/> answer when the source now waits to be studied.</summary>
    public const string Given = "ok";

    /// <summary>A link he gives her: ok | already | bad-link | busy. One that failed before is asked again.</summary>
    public string GiveLink(string link, DateTimeOffset at) =>
        SourceKinds.OfLink(link) is { } kind ? Give(kind, new Uri(link).Host, link, his: false, at) : "bad-link";

    /// <summary>One of his files: ok | already | kind (she has no way to read it) | busy.</summary>
    public string GiveFile(string path, DateTimeOffset at) =>
        SourceKinds.OfFile(path) is { } kind ? Give(kind, Path.GetFileName(path), path, his: true, at) : "kind";

    public const int MaxTries = 2;

    /// <summary>0.32.0: a reading begins — its try is on disk BEFORE the file is opened, so a file that kills her Mind is tried
    /// twice. A scan stays a scan: her eyes go on with it, and their crash counts too.</summary>
    public ReadStart BeginRead(string id)
    {
        lock (_writes)
            return Find(id) is not { } s ? ReadStart.Busy : s.Tries >= MaxTries ? ReadStart.TooMany
                : Add(s with { State = SourceState.Studying, Problem = s.Problem == ReadCode.Scanned ? s.Problem : null, Tries = s.Tries + 1 }) ? ReadStart.Go : ReadStart.Busy;
    }

    /// <summary>The reading ended by itself (read, failed, or stopped for something else): only a dead process leaves its try.</summary>
    public bool EndRead(string id)
    {
        lock (_writes) return Find(id) is { } s && (s.Tries == 0 || Add(s with { Tries = 0 }));
    }

    /// <summary>A failed source, or a failed test (her notes stay), once more: ok | not-found | not-failed | busy.</summary>
    public string Retry(string id) =>
        Find(id) is not { } s ? "not-found" : !(s.State == SourceState.Failed || s is { State: SourceState.Ready, Quiz: < StudyRunner.Pass }) ? "not-failed"
        : Update(id, x => x with { State = SourceState.Queued, Problem = null, Tries = 0 }) ? Given : "busy";

    private string Give(string kind, string label, string @ref, bool his, DateTimeOffset at) =>
        All().FirstOrDefault(s => string.Equals(s.Ref, @ref, his ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)) is { } old
            ? (Retry(old.Id) is var again && again == "not-failed" ? "already" : again)
            : Add(Source.New(kind, label, @ref, his, at)) ? Given : "busy";

    /// <summary>The text in pieces, once read. Her notes start from none.</summary>
    public bool SetPieces(string id, IReadOnlyList<Piece> pieces)
    {
        lock (_writes)
            return Find(id) is { } s
                && Put(Box(s), P + id + PiecesEnd, [.. pieces], LearnJson.Default.ListPiece)
                && Put(Box(s), P + id + NotesEnd, [.. new string?[pieces.Count]], LearnJson.Default.ListString)
                && Add(s with { Chunks = pieces.Count, Done = 0, Tries = 0 })
                && Try(() => Box(s).Delete(P + id + ReadEnd));
    }

    /// <summary>What a long reading (a recording's cuts, a scan's pages) has so far: it goes on from there. A part more is
    /// progress: its tries start over.</summary>
    public ReadParts ReadSoFar(string id) => Find(id) is { } s ? Get(Box(s), P + id + ReadEnd, LearnJson.Default.ReadParts) ?? ReadParts.None : ReadParts.None;

    public bool SetReadSoFar(string id, ReadParts parts)
    {
        lock (_writes) return Find(id) is { } s && Put(Box(s), P + id + ReadEnd, parts, LearnJson.Default.ReadParts) && (s.Tries == 0 || Add(s with { Tries = 0 }));
    }

    public IReadOnlyList<Piece> Pieces(string id) => Find(id) is { } s ? Get(Box(s), P + id + PiecesEnd, LearnJson.Default.ListPiece) ?? [] : [];

    public IReadOnlyList<string?> Notes(string id) => Find(id) is { } s ? Get(Box(s), P + id + NotesEnd, LearnJson.Default.ListString) ?? [] : [];

    /// <summary>One piece studied (the checkpoint): her note (null = it could not be written) and its vector when there is one.</summary>
    public bool SetNote(string id, int no, string? note, float[]? vector)
    {
        lock (_writes) return Note(id, no, note, vector);
    }

    private bool Note(string id, int no, string? note, float[]? vector)
    {
        if (Find(id) is not { } s || no < 0 || no >= s.Chunks) return false;
        var notes = Notes(id).ToList();
        if (no >= notes.Count) return false;
        notes[no] = note;
        // ponytail: the notes and vectors are rewritten at each piece (under 1 MB for 300 pages); split them if books get bigger
        if (!Put(Box(s), P + id + NotesEnd, notes, LearnJson.Default.ListString)) return false;
        if (vector is not null && !Vector(id, no, vector)) return false;
        return Add(s with { Done = Math.Max(s.Done, no + 1) });
    }

    public bool SetVector(string id, int no, float[] vector)
    {
        lock (_writes) return Vector(id, no, vector);
    }

    private bool Vector(string id, int no, float[] vector)
    {
        if (Find(id) is not { } s || no < 0 || no >= s.Chunks) return false;
        var ix = Vectors(s);
        if (ix.Has(no)) return true;
        return ix.Add(id, no, vector) && Try(() => Box(s).Write(P + id + VectorsEnd, ix.Write()));
    }

    /// <summary>Studied pieces that still have no vector (the embedding model was not there yet).</summary>
    public IReadOnlyList<int> Unindexed(string id)
    {
        if (Find(id) is not { } s) return [];
        var ix = Vectors(s);
        return [.. Enumerable.Range(0, s.Done).Where(n => !ix.Has(n))];
    }

    /// <summary>Every vector there is, to search at once.</summary>
    public VectorIndex Index()
    {
        var all = new VectorIndex();
        foreach (var s in All()) all.AddAll(Vectors(s));
        return all;
    }

    /// <summary>He deletes a source (owner 30/11): the file that names it first, then the rest of it. True when nothing of it
    /// is left — asked again, it takes what a writer left behind.</summary>
    public bool Delete(string id)
    {
        if (!Good(id)) return false;
        lock (_writes)
        {
            bool had = false;
            foreach (var box in new[] { hers, his })
            {
                var names = box.Names();
                foreach (var name in Ends.Select(e => P + id + e).Where(n => names.Contains(n, StringComparer.Ordinal)))
                {
                    had = true;
                    Try(() => box.Delete(name));
                }
            }
            return had && Gone(id);
        }
    }

    /// <summary>No file of it in either box.</summary>
    public bool Gone(string id) => Good(id) && !hers.Names().Concat(his.Names()).Any(n => n.StartsWith(P + id, StringComparison.Ordinal));

    /// <summary>Files of a source that is not there any more (a write that came after its delete) go; how many. A source whose
    /// own file is there but cannot be opened this moment is left alone.</summary>
    public int Sweep()
    {
        int gone = 0;
        lock (_writes)
            foreach (var box in new[] { hers, his })
            {
                var names = box.Names();
                foreach (var name in names.Where(n => n.StartsWith(P, StringComparison.Ordinal) && n.Length > P.Length + 12 && n[P.Length + 12] == '-'
                             && Good(n.Substring(P.Length, 12)) && !names.Contains(n[..(P.Length + 12)], StringComparer.Ordinal)))
                    if (Try(() => box.Delete(name))) gone++;
            }
        return gone;
    }

    private ISecretBox Box(Source s) => s.His ? his : hers;

    private static bool Good(string id) => id.Length == 12 && id.All(char.IsAsciiHexDigitLower);

    private VectorIndex Vectors(Source s) => Box(s).Read(P + s.Id + VectorsEnd) is { } b ? VectorIndex.Read(b) ?? new VectorIndex() : new VectorIndex();

    private static Source? Load(ISecretBox box, string id) => Get(box, P + id, LearnJson.Default.Source) is { } s && s.Id == id ? s : null;

    private static T? Get<T>(ISecretBox box, string name, JsonTypeInfo<T> info) where T : class
    {
        try { return box.Read(name) is { } b ? JsonSerializer.Deserialize(b, info) : null; }
        catch (JsonException) { return null; }
    }

    private static bool Put<T>(ISecretBox box, string name, T value, JsonTypeInfo<T> info) => Try(() => box.Write(name, JsonSerializer.SerializeToUtf8Bytes(value, info)));

    private static bool Try(Action a)
    {
        try { a(); return true; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}

[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase, WriteIndented = false)]
[JsonSerializable(typeof(Source))]
[JsonSerializable(typeof(ReadParts))]
[JsonSerializable(typeof(List<Piece>))]
[JsonSerializable(typeof(List<string?>), TypeInfoPropertyName = "ListString")]
internal sealed partial class LearnJson : JsonSerializerContext;
