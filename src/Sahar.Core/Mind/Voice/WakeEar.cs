namespace Sahar.Core.Mind.Voice;

/// <summary>
/// 0.27 waiting for «سحر» without losing what he says meanwhile. Local whisper needs a few seconds for one piece; the
/// pieces that end in that time wait their turn (<see cref="MaxWaiting"/>, the newest stay), and the sound after a piece
/// that waits or is being checked is kept in memory (<see cref="MaxKept"/>, never on disk). When a piece is her name,
/// <see cref="Carry"/> is what came after it: his request. With nothing to check nothing is kept, and what came while she
/// talked aloud is never handed on (it is her own voice). Not thread-safe: the caller's lock. Pure.
/// </summary>
public sealed class WakeEar
{
    public const int MaxWaiting = 3, MaxKept = 20 * EnergyVad.Rate;

    private readonly EnergyVad _vad = new(TimeSpan.FromSeconds(6));
    private readonly Queue<SpeechSegment> _pieces = new();
    private readonly List<short> _kept = [], _keptRaw = [];
    private const int Tail = EnergyVad.Rate * 4 / 10;   // her last words are still on their way from the speaker
    private long _keptFrom, _hersUntil, _playedUntil = long.MinValue;

    /// <summary>A piece is being checked now.</summary>
    public bool Checking { get; private set; }
    /// <summary>The check now running began before a <see cref="Reset"/>: its answer counts for nothing.</summary>
    public bool Stale { get; private set; }
    public int Waiting => _pieces.Count;
    /// <summary>How many samples are kept now.</summary>
    public int Kept => _kept.Count;
    public double Floor => _vad.Floor;
    public double TakeLoudest() => _vad.TakeLoudest();

    /// <summary>The microphone's sound, with the untouched sound of the same moment when there is one. <paramref name="played"/>: the
    /// laptop's speakers play into that one. Her name is still looked for in it; what is handed on as his request is without it.</summary>
    public void Hear(ReadOnlySpan<short> samples, bool hers, ReadOnlySpan<short> raw = default, bool played = false)
    {
        if (raw.Length != samples.Length) raw = samples;
        long at = _vad.Fed;
        if (played) _playedUntil = at + samples.Length;
        foreach (var piece in _vad.Feed(samples, raw))
        {
            long from = piece.EndAt - piece.Heard.Length - (long)(EnergyVad.EndSilence.TotalSeconds * EnergyVad.Rate);
            _pieces.Enqueue(piece with { Played = _playedUntil > from });
            while (_pieces.Count > MaxWaiting) _pieces.Dequeue();
        }
        if (hers) _hersUntil = _vad.Fed + Tail;
        if (at < _hersUntil) { Forget(); return; }
        if ((!Checking || Stale) && _pieces.Count == 0) return;
        if (_kept.Count == 0) _keptFrom = at;
        _kept.AddRange(samples);
        _keptRaw.AddRange(played ? samples : raw);
        if (_kept.Count <= MaxKept) return;
        int over = _kept.Count - MaxKept;
        _kept.RemoveRange(0, over);
        _keptRaw.RemoveRange(0, over);
        _keptFrom += over;
    }

    /// <summary>The next piece to check; null when one is being checked or none waits.</summary>
    public SpeechSegment? Next()
    {
        if (Checking || !_pieces.TryDequeue(out var piece)) return null;
        Checking = true;
        return piece;
    }

    /// <summary>What he said after <paramref name="piece"/>; a piece cut by its length limit comes along whole, since his
    /// sentence goes on.</summary>
    public short[] Carry(SpeechSegment piece) => After(piece, piece.Beside, _kept);

    /// <summary>The untouched sound of <see cref="Carry"/>, sample beside sample.</summary>
    public short[] CarryRaw(SpeechSegment piece) => After(piece, piece.Said, _keptRaw);

    private short[] After(SpeechSegment piece, short[] own, List<short> kept)
    {
        int skip = (int)Math.Clamp(piece.EndAt - _keptFrom, 0, kept.Count);
        bool whole = piece.Capped && _hersUntil <= piece.EndAt - piece.Samples.Length;
        return whole ? [.. own, .. kept.Skip(skip)] : [.. kept.Skip(skip)];
    }

    private void Forget()
    {
        _kept.Clear();
        _keptRaw.Clear();
    }

    /// <summary>The check ended.</summary>
    public void Done()
    {
        Checking = Stale = false;
        if (_pieces.Count == 0) Forget();
    }

    /// <summary>Forgets all sound; a check still running ends with <see cref="Done"/>.</summary>
    public void Reset()
    {
        Stale = Checking;
        _vad.Reset();
        _pieces.Clear();
        Forget();
    }
}
