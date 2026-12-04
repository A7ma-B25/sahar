using Sahar.Core.Mind.Learn.Readers;
using Sahar.Core.Mind.Life;
using Sahar.Core.Mind.Runtime;

namespace Sahar.Core.Mind.Learn;

/// <summary>How a study ended. Code: ok | gone (he deleted it) | busy (it could not be kept now) | bad-output | a <see cref="ReadCode"/>.</summary>
public sealed record StudyOutcome(string Code, int? Quiz = null);

/// <summary>
/// 0.28 Task 6 (spec §4.3): she studies one source on her LOCAL brain (the constructor takes one <see cref="ILlm"/>), with no
/// tool at all: read, cut in pieces, a note and a vector for each (kept as she goes, so a chat that interrupts costs one
/// piece), a 3–5 line summary, then five questions she answers from her library only. A piece her brain could not note is
/// skipped, never the source. Logs codes and counts.
/// </summary>
public sealed class StudyRunner(
    ILlm local, IEmbedder embed, Library lib, SkillStore skills, Func<Source, CancellationToken, Task<ReadResult>> read,
    Func<LifeContext> context, Random random, Action<Source, string> progress, Action<string> log)
{
    public const int Questions = 5, Pass = 4, Found = 4, IndexBatch = 8;
    public const string Busy = "busy";
    public const string Reading = "reading", Notes = "notes", Quizzing = "quiz", Done = "done";

    /// <summary>0.32.0: «محلي فقط» and a link that is not read yet: it waits in the queue (what is read already needs no net).</summary>
    public static bool WaitsForNet(Source s, bool localOnly) => localOnly && s.Chunks == 0 && (s.Kind is SourceKind.Web or SourceKind.YouTube);

    /// <summary>Loads her local model: after the reading, before the first question to it.</summary>
    public Func<CancellationToken, Task>? Warm { get; init; }

    public async Task<StudyOutcome> RunAsync(string id, CancellationToken ct)
    {
        if (lib.Find(id) is not { } s) return Gone();
        if (s.State == SourceState.Ready) return new("ok", s.Quiz);
        bool english = context().English;

        if (s.Chunks == 0)
        {
            switch (lib.BeginRead(id))
            {
                case ReadStart.TooMany: return Failed(id, ReadCode.Unreadable);   // it took her Mind down twice
                case ReadStart.Busy: return NotKept(id);
            }
            try
            {
                progress(s, Reading);
                var got = await read(s, ct);
                if (got.Code != ReadCode.Ok) return Failed(id, got.Code);
                var pieces = Chunker.Split(got.Pieces);
                if (pieces.Count == 0) return Failed(id, ReadCode.Empty);
                if (!lib.SetPieces(id, pieces)) return NotKept(id);
                // A link is called by its page's title, so he knows it; a file keeps the name he gave.
                if (got.Title is { Length: > 0 } title && s.Kind is SourceKind.Web or SourceKind.YouTube)
                    lib.Update(id, x => x with { Label = LifeParse.Cut(title, 120) });
            }
            finally { lib.EndRead(id); }
        }
        lib.Update(id, x => x with { State = SourceState.Studying, Problem = null });
        if (lib.Find(id) is not { } started) return Gone();
        s = started;
        if (s.Skill is null)
        {
            var skill = Own(s);
            if (skills.Find(skill.Slug) is null) skills.Save(skill);
            lib.Update(id, x => x with { Skill = skill.Slug });
        }
        if (Warm is { } warm) await warm(ct);

        var all = lib.Pieces(id);
        for (int no = s.Done; no < all.Count; no++)
        {
            ct.ThrowIfCancellationRequested();
            var note = await Twice(StudyPrompt.Note(all[no], english), StudyPrompt.NoteSchema, StudyPrompt.NoteSampling, StudyPrompt.ParseNote, ct);
            var v = await embed.EmbedAsync([all[no].Text], query: false, ct);
            if (!lib.SetNote(id, no, note, v.Code == "ok" ? v.Vectors[0] : null)) return NotKept(id);
            if (lib.Find(id) is { } now) progress(now, Notes);
        }
        var notes = lib.Notes(id);
        List<string> kept = [.. notes.OfType<string>()];
        if (kept.Count == 0) return Failed(id, LifeRunner.BadOutput);

        var summary = await Twice(StudyPrompt.Summary(kept, english), StudyPrompt.SummarySchema, StudyPrompt.SummarySampling, StudyPrompt.ParseSummary, ct);
        if (lib.Find(id) is { } noted) progress(noted, Quizzing);
        await IndexAsync(s, ct);   // the search model may have come in the middle: her test looks in all of it
        int score = await Quiz(id, all, notes, english, ct);

        if (!lib.Update(id, x => x with { State = SourceState.Ready, Summary = summary is null ? null : string.Join('\n', summary), Quiz = score, Problem = null })
            || lib.Find(id) is not { } done) return NotKept(id);
        if (done.Skill is { } slug && skills.Find(slug) is { } learned)
        {
            if (summary is not null) skills.Save(learned with { Description = string.Join(" — ", summary) });
            skills.Promote(slug, new SkillEvidence { QuizScore = score, SummaryLines = summary?.Count ?? 0 });
        }
        progress(done, Done);
        log(FormattableString.Invariant($"study: done pieces={all.Count} notes={kept.Count} summary={summary?.Count ?? 0} quiz={score}/{Questions}"));
        return new("ok", score);
    }

    /// <summary>Pieces studied before the search model was here get their vectors now; how many did.</summary>
    public async Task<int> IndexAsync(CancellationToken ct)
    {
        int made = 0;
        foreach (var s in lib.All()) made += await IndexAsync(s, ct);
        return made;
    }

    private async Task<int> IndexAsync(Source s, CancellationToken ct)
    {
        int made = 0;
        var pieces = lib.Pieces(s.Id);
        foreach (var batch in lib.Unindexed(s.Id).Where(n => n < pieces.Count).Chunk(IndexBatch))
        {
            var v = await embed.EmbedAsync([.. batch.Select(n => pieces[n].Text)], query: false, ct);
            if (v.Code != "ok") break;
            for (int i = 0; i < batch.Length; i++)
                if (lib.SetVector(s.Id, batch[i], v.Vectors[i])) made++;
        }
        if (made > 0) log(FormattableString.Invariant($"study: indexed {made}"));
        return made;
    }

    /// <summary>Its skill: the source's name, unless a skill he taught, or another source's, has that name already.</summary>
    private Skill Own(Source s)
    {
        var taken = lib.All().Where(x => x.Id != s.Id).Select(x => x.Skill).ToHashSet(StringComparer.Ordinal);
        for (int n = 1; ; n++)
        {
            var skill = Skill.Start(n == 1 ? s.Label : FormattableString.Invariant($"{s.Label} ({n})"), "", SkillOrigin.Source, [], [], s.His);
            if (taken.Contains(skill.Slug)) continue;
            if (skills.Find(skill.Slug) is not { } old || (old.Origin == SkillOrigin.Source && old.His == s.His)) return skill;
        }
    }

    private async Task<int> Quiz(string id, IReadOnlyList<Piece> all, IReadOnlyList<string?> notes, bool english, CancellationToken ct)
    {
        var search = new LibrarySearch(lib, embed);
        List<int> usable = [.. Enumerable.Range(0, all.Count).Where(i => i < notes.Count && notes[i] is not null)];
        int[] order = [.. usable];
        random.Shuffle(order);
        var asked = new List<string>();
        int score = 0;
        for (int i = 0; i < Questions; i++)
        {
            ct.ThrowIfCancellationRequested();
            var piece = all[order[i % order.Length]];
            var q = await Twice(StudyPrompt.Question(piece, asked, english), StudyPrompt.QuestionSchema, StudyPrompt.QuizSampling, r => StudyPrompt.ParseText(r, "question"), ct);
            if (q is null) continue;   // no question, no mark
            asked.Add(q);
            var found = await search.FindAsync(q, 0, Found, id, ct);
            var answer = await Twice(StudyPrompt.Answer(q, found, english), StudyPrompt.AnswerSchema, StudyPrompt.QuizSampling, r => StudyPrompt.ParseText(r, "answer"), ct);
            if (answer is null) continue;
            if (StudyPrompt.ParseRight(await Ask(StudyPrompt.Grade(q, piece, answer), StudyPrompt.GradeSchema, StudyPrompt.GradeSampling, ct))) score++;
        }
        return score;
    }

    private async Task<T?> Twice<T>(IReadOnlyList<ChatMessage> m, string schema, Sampling sampling, Func<string, T?> parse, CancellationToken ct) where T : class =>
        parse(await Ask(m, schema, sampling, ct)) ?? parse(await Ask(m, schema, sampling, ct));

    private async Task<string> Ask(IReadOnlyList<ChatMessage> m, string schema, Sampling sampling, CancellationToken ct) =>
        (await local.CompleteAsync(new LlmRequest(m, schema, sampling), null, ct)).Text;

    private StudyOutcome Failed(string id, string code)
    {
        lib.Update(id, x => x with { State = SourceState.Failed, Problem = code });
        log($"study: failed {code}");
        return new(code);
    }

    /// <summary>A write that failed: he deleted it, or the disk is full or held (never «gone» then: it waits and goes on).</summary>
    private StudyOutcome NotKept(string id)
    {
        if (lib.Gone(id)) return Gone();
        log("study: not kept");
        return new(Busy);
    }

    private StudyOutcome Gone()
    {
        log("study: gone");
        return new("gone");
    }
}
