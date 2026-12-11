using Sahar.Core.Mind.Approvals;

namespace Sahar.Core.Mind.Memory;

/// <summary>2هـ-2 Task 6: the tidy's findings become box questions. Writes only to the box, never to his memory.</summary>
public static class MemoryTidyBox
{
    /// <summary>One question per finding (a fix with options, or for a sensitive one a plain question with no item text). A finding
    /// is skipped when its item is gone (empty question) or when A or B already has a question open in the box: unanswered, it must
    /// not come back every week. Answered (any answer) for the same ids, it does not come back either, for as long as the box keeps
    /// the answer (<see cref="ApprovalBook.Keep"/>). One that Failed (her memory could not be written) or Expired was not answered: it is asked
    /// again. Returns how many were asked.</summary>
    public static int Ask(IEnumerable<TidyFinding> found, IMindStore store, ApprovalBook book, string meetingId)
    {
        var open = book.Pending().Where(a => a.Kind is ApprovalKind.MemoryFix or ApprovalKind.Question && a.Target is not null)
            .SelectMany(a => a.Target!.Split('|')).ToHashSet(StringComparer.Ordinal);
        var answered = book.Recent().Where(a => a.Kind is ApprovalKind.MemoryFix or ApprovalKind.Question && a.Target is not null
                && a.State is ApprovalState.Done or ApprovalState.Refused)
            .Select(a => Key(a.Target!)).ToHashSet(StringComparer.Ordinal);   // an answer kept before the order was fixed reads sorted too
        var asked = 0;
        foreach (var f in found)
        {
            if (open.Contains(f.A) || (f.B is not null && open.Contains(f.B))) continue;
            var target = Key(f.B is null ? f.A : f.A + "|" + f.B);   // ids only, in one fixed order: the same two either way round
            if (answered.Contains(target)) continue;   // he already said, whatever he said
            var (question, options) = MemoryFix.Build(f, store);
            if (question.Length == 0) continue;
            var made = options is null ? book.Suggest(question, meetingId, target) : book.AddFix(question, options, meetingId, target);
            if (made is null) continue;
            open.Add(f.A);
            if (f.B is not null) open.Add(f.B);
            asked++;
        }
        return asked;
    }

    private static string Key(string target) => string.Join('|', target.Split('|').Order(StringComparer.Ordinal));
}
