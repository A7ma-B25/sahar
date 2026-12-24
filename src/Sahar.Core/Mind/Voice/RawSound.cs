namespace Sahar.Core.Mind.Voice;

/// <summary>
/// The microphone's untouched sound beside the filtered one. A laptop maker's noise suppression sits between the microphone
/// and every program; it opens late after a silence and swallows the first letter, the «س» of «سحر». So the filtered sound
/// goes on deciding when he speaks (it is quiet between words, and her own voice is taken out of it), and this is what is
/// understood. The two come from the same microphone at the same pace but in blocks of their own: <see cref="Beside"/>
/// gives as many untouched samples as the filtered block has, from the same moment (within about a tenth of a second;
/// a piece keeps 300 ms before its start). What the laptop's own speakers play is in it too, and Windows takes that out of
/// the filtered one only: while they play, and half a second after, it is not used. Pure.
/// </summary>
public sealed class RawSound
{
    /// <summary>The untouched sound arrives a little earlier: this much of it waits for the next block.</summary>
    public const int Lead = EnergyVad.Rate / 50;
    /// <summary>More than this waiting means the filtered sound had stopped: what is old is dropped.</summary>
    public const int Most = EnergyVad.Rate / 2;
    /// <summary>What the speakers played may still be in the room.</summary>
    public const int Echo = EnergyVad.Rate / 2;

    private readonly List<short> _ahead = [];
    private bool _beside;
    private int _echo;

    public void Add(ReadOnlySpan<short> raw) => _ahead.AddRange(raw);

    /// <summary>The next <paramref name="count"/> samples; null while there are not enough, or nothing but zeros came (a microphone always
    /// has some noise: this one's raw way is dead), or the speakers are <paramref name="playing"/>. Then the filtered ones are used.</summary>
    public short[]? Beside(int count, bool playing = false)
    {
        _echo = playing ? Echo : Math.Max(0, _echo - count);
        if (!_beside || _ahead.Count > count + Most)
        {
            if (_ahead.Count < count + Lead) return null;
            _ahead.RemoveRange(0, _ahead.Count - count - Lead);
            _beside = true;
        }
        if (_ahead.Count < count)
        {
            _ahead.Clear();
            _beside = false;
            return null;
        }
        var block = _ahead.GetRange(0, count).ToArray();
        _ahead.RemoveRange(0, count);
        return _echo == 0 && block.AsSpan().ContainsAnyExcept((short)0) ? block : null;
    }
}
