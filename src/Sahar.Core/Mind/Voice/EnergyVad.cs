namespace Sahar.Core.Mind.Voice;

/// <summary>A piece of speech the VAD cut: its samples (16 kHz mono PCM16, with a short lead-in) and whether it ended
/// by the length cap rather than by silence. <see cref="EndAt"/>: how many samples were fed when it ended.</summary>
public sealed record SpeechSegment(short[] Samples, bool Capped, long EndAt = 0)
{
    public TimeSpan Length => TimeSpan.FromSeconds(Samples.Length / (double)EnergyVad.Rate);
}

/// <summary>
/// 0.23 her ear's first gate: a small energy voice-activity detector on 30 ms frames of 16 kHz mono PCM16. The noise
/// floor follows the room (slowly up, quickly down); a frame is voice when its RMS is well above the floor and above an
/// absolute minimum. Speech starts after <see cref="StartFrames"/> voiced frames (a click is not speech), ends after
/// <see cref="EndSilence"/> of quiet, and is capped at <see cref="MaxLength"/>; each segment keeps 300 ms before its
/// start (the first syllable). Nothing here keeps audio beyond the segment it returns. Pure.
/// </summary>
public sealed class EnergyVad
{
    public const int Rate = 16000, Frame = 480;   // 30 ms
    public const int StartFrames = 3;
    public static readonly TimeSpan EndSilence = TimeSpan.FromMilliseconds(800);
    public static readonly TimeSpan MaxLength = TimeSpan.FromSeconds(30);
    public static readonly TimeSpan MinLength = TimeSpan.FromMilliseconds(300);
    public const int PreRollFrames = 10;           // 300 ms
    public const double MinRms = 180, Ratio = 3.0;

    private readonly int _endFrames = (int)(EndSilence.TotalMilliseconds / 30);
    private readonly int _maxSamples;
    private readonly short[] _frame = new short[Frame];
    private int _fill;
    private double _floor = 200;
    private int _voiced, _quiet;
    private bool _inSpeech;
    private double _rms1, _rms2, _loudest;
    private readonly Queue<short[]> _pre = new();
    private readonly List<short> _speech = [];

    public EnergyVad(TimeSpan? maxLength = null) => _maxSamples = (int)((maxLength ?? MaxLength).TotalSeconds * Rate);

    /// <summary>Speech is going on now (the listening ring may show it).</summary>
    public bool InSpeech => _inSpeech;
    public double Floor => _floor;
    /// <summary>All samples ever fed (a reset does not start it again).</summary>
    public long Fed { get; private set; }

    /// <summary>The loudest 90 ms since the last call, speech or not: a number for her log, so a voice too quiet for
    /// <see cref="MinRms"/> shows.</summary>
    public double TakeLoudest()
    {
        var l = _loudest;
        _loudest = _rms1 = _rms2 = 0;
        return l;
    }

    /// <summary>Feeds samples; returns each segment that ended inside them.</summary>
    public IReadOnlyList<SpeechSegment> Feed(ReadOnlySpan<short> samples)
    {
        List<SpeechSegment>? done = null;
        foreach (var s in samples)
        {
            Fed++;
            _frame[_fill++] = s;
            if (_fill < Frame) continue;
            _fill = 0;
            if (OnFrame(_frame) is { } seg) (done ??= []).Add(seg);
        }
        return (IReadOnlyList<SpeechSegment>?)done ?? [];
    }

    /// <summary>Ends a segment now (the hotkey's second press, the end of a test file); null when no speech is going on.</summary>
    public SpeechSegment? Flush()
    {
        if (!_inSpeech) { _pre.Clear(); _voiced = 0; return null; }
        return Close(capped: false);
    }

    public void Reset()
    {
        _pre.Clear();
        _speech.Clear();
        _inSpeech = false;
        _voiced = _quiet = _fill = 0;
        _loudest = _rms1 = _rms2 = 0;
    }

    public static double Rms(ReadOnlySpan<short> frame)
    {
        double sum = 0;
        foreach (var v in frame) sum += (double)v * v;
        return Math.Sqrt(sum / Math.Max(1, frame.Length));
    }

    private SpeechSegment? OnFrame(short[] frame)
    {
        double rms = Rms(frame);
        _loudest = Math.Max(_loudest, Math.Min(rms, Math.Min(_rms1, _rms2)));   // three frames together: a click is not a voice
        (_rms1, _rms2) = (rms, _rms1);
        bool voice = rms > Math.Max(MinRms, _floor * Ratio);
        if (!voice) _floor = rms < _floor ? _floor * 0.7 + rms * 0.3 : _floor * 0.98 + rms * 0.02;   // quickly down, slowly up
        _floor = Math.Clamp(_floor, 30, 4000);
        var copy = (short[])frame.Clone();
        if (!_inSpeech)
        {
            _pre.Enqueue(copy);
            while (_pre.Count > PreRollFrames + StartFrames) _pre.Dequeue();
            _voiced = voice ? _voiced + 1 : 0;
            if (_voiced < StartFrames) return null;
            _inSpeech = true;
            _quiet = 0;
            foreach (var f in _pre) _speech.AddRange(f);
            _pre.Clear();
            return null;
        }
        _speech.AddRange(copy);
        _quiet = voice ? 0 : _quiet + 1;
        if (_speech.Count >= _maxSamples) return Close(capped: true);
        if (_quiet >= _endFrames) return Close(capped: false);
        return null;
    }

    private SpeechSegment? Close(bool capped)
    {
        var samples = _speech.ToArray();
        _speech.Clear();
        _inSpeech = false;
        _voiced = _quiet = 0;
        if (!capped)
        {
            // the trailing silence goes (it is not his words), keeping 200 ms
            int keep = Math.Max(0, samples.Length - Math.Max(0, (_endFrames - 7) * Frame));
            samples = samples[..keep];
        }
        return samples.Length >= MinLength.TotalSeconds * Rate ? new SpeechSegment(samples, capped, Fed) : null;
    }
}
