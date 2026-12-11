using System.Text;
using Sahar.Core.Mind.Turn;

namespace Sahar.Core.Mind.Learn;

/// <summary>
/// 0.28 Task 7: what her library gives one chat turn — the pieces that fit his line (quoted, with their source), and one
/// honest line of hers when he asks about something she has not finished or not understood. A turn with pieces is tainted:
/// they came from a page or a file, so nothing written in them can make her act.
/// </summary>
public sealed record LibraryContext(IReadOnlyList<Found> Found, string? Note, bool NoteHis = false)
{
    public const int BlockChars = 3600, TopK = 4, CiteWords = 2;
    public static readonly LibraryContext None = new([], null);

    public bool Any => Found.Count > 0;

    /// <summary>A piece from one of his own files, or a line that names one: this turn stays on her local brain.</summary>
    public bool His => NoteHis || Found.Any(f => f.Source.His);

    public static async Task<LibraryContext> ForAsync(string line, Library lib, SkillStore skills, IEmbedder embed, CancellationToken ct)
    {
        var all = lib.All();
        if (all.Count == 0 || string.IsNullOrWhiteSpace(line)) return None;
        var found = await new LibrarySearch(lib, embed).FindAsync(line, LibrarySearch.Min, TopK, null, ct);
        var (note, his) = Honest(line, all, found, skills);
        return new(found, note, his);
    }

    private static (string?, bool) Honest(string line, IReadOnlyList<Source> all, IReadOnlyList<Found> found, SkillStore skills)
    {
        if (all.Where(s => s.State is SourceState.Queued or SourceState.Studying).FirstOrDefault(s => LibrarySearch.Shared(line, s.Label) > 0) is { } open)
            return (open.Chunks > 0 ? FormattableString.Invariant($"لسا عم أدرس «{open.Label}» ({open.Done} من {open.Chunks}) 📖") : $"لسا ما بلّشت أدرس «{open.Label}» 📖", open.His);
        if (found.Count > 0 && found[0].Source is { Skill: { } slug } top && skills.Find(slug) is { Stage: SkillStage.Studying } skill)
            return (FormattableString.Invariant($"درست «{top.Label}» بس ما فهمتو منيح لسا ({skill.QuizScore ?? 0}/5)"), top.His);
        return (null, false);
    }

    /// <summary>The block for the model, best piece first, cut to <see cref="BlockChars"/>; "" without pieces. 2هـ-1: a
    /// flagged scan of <see cref="Body"/> puts the warning line first inside.</summary>
    public string Block(Security.InboundScan? scan = null) => !Any ? "" :
        PromptBuilder.Data("من مكتبتك (شي درستيه)", (scan?.Flagged == true ? Security.Inbound.Warning + "\n" : "") + Body()) + "\n" + Rule;

    /// <summary>The pieces' words as the block shows them (the text the turn puts in front of the brain).</summary>
    public string Body()
    {
        var b = new StringBuilder();
        foreach (var f in Found)
        {
            int left = BlockChars - b.Length;
            if (left < 200) break;
            var text = f.Text.Length <= left ? f.Text : f.Text[..left];
            b.Append('[').Append(Where(f)).Append("]\n").Append(text).Append("\n\n");
        }
        return b.ToString().TrimEnd();
    }

    public const string Rule = "إذا جوابك من مكتبتك، قولي من وين (اسم المصدر والصفحة أو الدقيقة). إذا الجواب مو مكتوب فيها، جاوبي عادي وما تنسبيه إلها.";

    /// <summary>Her answer, with her honest line first, and the source named when she used it and did not say so.</summary>
    public string Finish(string say)
    {
        var said = say.Trim();
        if (said.Length > 0 && Any && Found.FirstOrDefault(f => LibrarySearch.Shared(said, f.Text) >= CiteWords) is { } used
            && !Found.Any(f => said.Contains(f.Source.Label, StringComparison.OrdinalIgnoreCase)))
            said += "\n📚 " + Where(used);
        return Note is null || said.Contains(Note, StringComparison.Ordinal) ? said : said.Length == 0 ? Note : Note + "\n" + said;
    }

    /// <summary>What her history keeps of a turn that read her library: never the source's words.</summary>
    public string Kept => Any ? "جاوبتو من شي درستو: " + Where(Found[0]) : "";

    private static string Where(Found f) => PromptBuilder.Quote(f.Place is { Length: > 0 } p ? f.Source.Label + "، " + p : f.Source.Label);
}
