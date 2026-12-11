using Sahar.Core.Mind.Approvals;

namespace Sahar.Core.Mind.Memory;

/// <summary>2هـ-2 Task 6: the tidy's findings become box questions. Writes only to the box, never to his memory.</summary>
public static class MemoryTidyBox
{
    /// <summary>One question per finding (a fix with options, or for a sensitive one a plain question with no item text). A finding
    /// is skipped when its item is gone (empty question) or when A or B already has a question open in the box: unanswered, it must
    /// not come back every week. Returns how many were asked.</summary>
    public static int Ask(IEnumerable<TidyFinding> found, IMindStore store, ApprovalBook book, string meetingId)
    {
        var open = book.Pending().Where(a => a.Kind is ApprovalKind.MemoryFix or ApprovalKind.Question && a.Target is not null)
            .SelectMany(a => a.Target!.Split('|')).ToHashSet(StringComparer.Ordinal);
        var asked = 0;
        foreach (var f in found)
        {
            if (open.Contains(f.A) || (f.B is not null && open.Contains(f.B))) continue;
            var (question, options) = MemoryFix.Build(f, store);
            if (question.Length == 0) continue;
            var target = f.B is null ? f.A : f.A + "|" + f.B;   // ids only
            var made = options is null ? book.Suggest(question, meetingId, target) : book.AddFix(question, options, meetingId, target);
            if (made is null) continue;
            open.Add(f.A);
            if (f.B is not null) open.Add(f.B);
            asked++;
        }
        return asked;
    }
}
