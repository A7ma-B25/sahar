namespace Sahar.Core.Mind.Voice;

/// <summary>
/// 26/12: his microphone was muted in Windows for a day while she waited for «سحر», and nothing told him. Pressed for (listening,
/// dictation) she says so at once; while she waits for her name she says it once by herself, and again only after it was open in
/// between. When it is not the moment (<c>quiet</c>: a call, fullscreen, he is away…) the note waits for a better one. Pure.
/// </summary>
public sealed class MutedNote
{
    public const string Line = "المايك مكتوم من ويندوز، فما عم اسمعك. افتح صوته أول.";

    private bool _told;

    /// <summary>He was told at his key.</summary>
    public void Told() => _told = true;

    /// <summary>Whether she says it now.</summary>
    public bool Tell(bool muted, bool quiet)
    {
        if (!muted) _told = false;
        if (!muted || quiet || _told) return false;
        return _told = true;
    }
}
