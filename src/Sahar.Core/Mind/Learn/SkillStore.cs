using System.Text;
using Sahar.Core.Mind.Life;
using Sahar.Core.Mind.Memory;

namespace Sahar.Core.Mind.Learn;

/// <summary>A try's result on a skill. <see cref="JustNeedsHelp"/>: the third failure in a row happened now (one line to him).</summary>
public sealed record SkillOutcome(Skill Skill, bool JustNeedsHelp);

/// <summary>
/// 0.28 Task 1: her skills, one SKILL.md a file in her own box (<c>%AppData%\Sahar\learn</c>, which no forget and no erase
/// touches); the ones learned from his own files are in <c>learn\his</c>, which both shred. A new skill and every step up
/// is told to «شو تغيّر فيني» (which no erase of his files touches, so never by the name of one). Reads that fail read as nothing; writes that fail return false. Never logs.
/// </summary>
public sealed class SkillStore(ISecretBox hers, ISecretBox his, Func<DateTimeOffset> now, Action<ChangeItem>? changed = null)
{
    public const string Prefix = "skill-";
    public const int OutcomesKept = 10, NoteMax = 200;

    /// <summary>Her skills under <paramref name="learnFolder"/>, with the changes told to <paramref name="journal"/>.</summary>
    public static SkillStore Open(string learnFolder, IKeyWrap wrap, Func<DateTimeOffset> now, JournalStore? journal) =>
        new(new SecretBox(learnFolder, wrap), new SecretBox(Settings.DataEraser.HisLearnFolder(learnFolder), wrap), now,
            journal is null ? null : c => journal.AddChange(c));

    public IReadOnlyList<Skill> All() =>
    [
        .. In(hers).Concat(In(his)).OrderBy(s => s.Name, StringComparer.Ordinal),
    ];

    public Skill? Find(string slug) => Load(hers, slug) ?? Load(his, slug);

    public bool Save(Skill s)
    {
        bool isNew = Find(s.Slug) is null;
        if (!Put(s)) return false;
        if (isNew) Tell("skill-new", s.His ? "مهارة جديدة عم أدرسها من ملف إلك" : $"مهارة جديدة عم أدرسها: {s.Name}");
        return true;
    }

    /// <summary>One step up, if <paramref name="e"/> is enough for it. A quiz mark is kept even when it does not pass.</summary>
    public bool Promote(string slug, SkillEvidence e)
    {
        if (Find(slug) is not { } s) return false;
        bool fromSource = s.Origin == SkillOrigin.Source;
        var next = s.Stage switch
        {
            SkillStage.Studying when fromSource && e.QuizScore >= 4 && e.SummaryLines is >= 3 and <= 5 => SkillStage.Understood,
            SkillStage.Studying when !fromSource && e.Explained && e.HeSaidYes => SkillStage.Understood,
            SkillStage.Understood when e.RealSuccess => SkillStage.Practiced,
            _ => s.Stage,
        };
        var quiz = fromSource && e.QuizScore is { } q ? Math.Clamp(q, 0, 5) : s.QuizScore;
        if (next == s.Stage)
        {
            if (quiz != s.QuizScore) Put(s with { QuizScore = quiz });
            return false;
        }
        if (!Put(s with { Stage = next, QuizScore = quiz })) return false;
        Tell("skill-stage", (next == SkillStage.Understood ? "فهمت: " : "جرّبت ونجحت: ") + (s.His ? "ملف إلك" : s.Name));
        return true;
    }

    /// <summary>What happened when she used it (<paramref name="note"/> in her words). Null when there is no such skill.</summary>
    public SkillOutcome? RecordOutcome(string slug, bool ok, string note)
    {
        if (Find(slug) is not { } s) return null;
        var line = Skill.Line(note);
        if (line.Length > NoteMax) line = line[..NoteMax];
        IReadOnlyList<string> Add(IReadOnlyList<string> list) => line.Length == 0 ? list : [.. list.Append(line).TakeLast(OutcomesKept)];
        var after = ok ? s with { Works = Add(s.Works), FailsInARow = 0 } : s with { Fails = Add(s.Fails), FailsInARow = s.FailsInARow + 1 };
        return Put(after) ? new SkillOutcome(after, after.NeedsHelp && !s.NeedsHelp) : null;
    }

    /// <summary>«انسي هالمهارة» (owner 30/11: he confirms first).</summary>
    public bool Forget(string slug)
    {
        if (Find(slug) is not { } s) return false;
        try
        {
            (s.His ? his : hers).Delete(Prefix + slug);
            return Find(slug) is null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private void Tell(string kind, string line) => changed?.Invoke(new ChangeItem(now(), kind, line, null));

    private bool Put(Skill s)
    {
        try
        {
            (s.His ? his : hers).Write(Prefix + s.Slug, Encoding.UTF8.GetBytes(SkillMd.Write(s)));
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    private static IEnumerable<Skill> In(ISecretBox box) =>
        box.Names().Where(n => n.StartsWith(Prefix, StringComparison.Ordinal)).Select(n => Load(box, n[Prefix.Length..])).OfType<Skill>();

    private static Skill? Load(ISecretBox box, string slug) =>
        slug.Length is > 0 and <= 40 && slug.All(char.IsAsciiHexDigitLower) && box.Read(Prefix + slug) is { } bytes
        && SkillMd.Parse(Encoding.UTF8.GetString(bytes)) is { } s && s.Slug == slug ? s : null;
}
