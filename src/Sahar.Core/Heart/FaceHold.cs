namespace Sahar.Core.Heart;

/// <summary>
/// 0.26.1 (#5): her face holds a feeling for at least <c>hold</c> (60 s): the owner's test saw it change six times in
/// 16 s as the strongest feeling flipped. After the hold a new face needs to be stronger than the shown one by
/// <c>margin</c> (15%, relative); calm (a null face) obeys the same hold and, once it is over, takes over when no feeling
/// reaches the face any more. Idle is not a feeling: a face over idle is shown at once. Only the face is held: the heart's numbers are not touched. Pure; the engine feeds it.
/// </summary>
public sealed class FaceHold(TimeSpan hold, float margin)
{
    public FaceHold() : this(TimeSpan.FromSeconds(60), 0.15f) { }

    private bool _started;
    private string? _shown;
    private DateTimeOffset _since;

    /// <summary>The face to show now. <paramref name="candidateValue"/>: the strength behind the candidate;
    /// <paramref name="shownValue"/>: the strength now of the feeling behind the face shown (0 if none).</summary>
    public string? Next(string? candidate, float candidateValue, float shownValue, DateTimeOffset now)
    {
        // Idle is not a feeling: with nothing shown (startup included) a face is adopted at once.
        if (!_started || (_shown is null && candidate is not null)) return Take(candidate, now);
        if (candidate == _shown || now - _since < hold) return _shown;
        // After the hold: calm simply takes over; a rival feeling must clearly beat the shown one.
        if (candidate is null || candidateValue > shownValue * (1f + margin)) return Take(candidate, now);
        return _shown;
    }

    /// <summary>The face was cleared by the owner's setting (not a feeling's change): forget the hold.</summary>
    public void Reset() { _started = false; _shown = null; }

    private string? Take(string? face, DateTimeOffset now) { _started = true; _shown = face; _since = now; return face; }
}
