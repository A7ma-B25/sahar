using System.Diagnostics;
using System.Text.Json;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Voice;
using Sahar.Core.Settings;

namespace Sahar.Mind.Voice;

/// <summary>
/// 0.23 Mark I-a «السمع بلا زر» (spec §10.1): with the wake word on, the microphone is open and an energy VAD cuts speech;
/// each piece's first 2.5 s go to local whisper only, and only «سحر» opens her ear — nothing leaves the PC before it.
/// Then his words (or the rest of the same breath) go to Groq's Whisper with his key and his learning file as the prompt,
/// local whisper when offline; the text goes to the engine as <c>heard</c>, which runs it as a voice turn. The hotkey
/// (<c>wake</c>) listens without the name: a press starts, a press sends, a press while she talks silences her. His words
/// after «سحر» are kept encrypted on this PC (<see cref="VoiceStore"/>) and teach the learning file; audio and text never
/// reach a log. Test mode never opens the microphone: a WAV from the test pipe is fed instead.
/// </summary>
internal sealed class EarHost : IAsyncDisposable
{
    public static readonly TimeSpan WakeWindow = TimeSpan.FromMilliseconds(2500);
    public static readonly TimeSpan ListenFor = TimeSpan.FromSeconds(8);

    private readonly Func<SaharSettings> _settings;
    private readonly Action<MindMsg> _send;
    private readonly Func<string?> _key;
    private readonly VoiceHost _voice;
    private readonly bool _testMode;
    private readonly Mic _mic = new();
    private readonly WhisperHost _whisper = new();
    private readonly GroqEar _groq = new();
    private readonly EnergyVad _wakeVad = new(TimeSpan.FromSeconds(6));
    private readonly EnergyVad _listenVad = new();
    private readonly object _gate = new();
    private readonly CancellationTokenSource _quit = new();
    private readonly SemaphoreSlim _feeds = new(1, 1);   // test files one after another, never interleaved
    private int _pendingFeeds;
    private bool Feeding => Volatile.Read(ref _pendingFeeds) > 0;
    private string _phase = EarPhase.Off;
    private bool _wakeOn, _checking, _forceWake, _localTest;
    private long _listenSamples;
    private VoiceStore? _store;
    private VoiceLexicon? _lexicon;
    private int _wakes, _groqSent, _localHeard = -1, _checks;

    public EarHost(Func<SaharSettings> settings, Action<MindMsg> send, Func<string?> key, VoiceHost voice, bool testMode)
    {
        (_settings, _send, _key, _voice, _testMode) = (settings, send, key, voice, testMode);
        _mic.Heard += OnAudio;
    }

    /// <summary>The wake word is on (the Mind stays up while it is).</summary>
    public bool On => _wakeOn;

    private VoiceStore Store => _store ??= new VoiceStore(new SecretBox(MindPaths.Voice, KeyWrap.Default));

    private VoiceLexicon Lexicon
    {
        get
        {
            if (_lexicon is null)
            {
                try { _lexicon = Store.Lexicon(); } catch (Exception) { _lexicon = new VoiceLexicon(); }
                _lexicon.AddName(_settings().UserName);
            }
            return _lexicon;
        }
    }

    public void Handle(MindMsg m)
    {
        switch (m.Op)
        {
            case "on": _wakeOn = true; StartWaiting(); break;
            case "off": _wakeOn = false; lock (_gate) if (_phase is EarPhase.Waiting or EarPhase.Missing or EarPhase.MicError) Rest(); break;
            case "wake": Wake(); break;
            case "stop": lock (_gate) if (_phase == EarPhase.Listening) Back(); break;
            case "status": SendStatus(); break;
            case "clear":
                try { MindLog.Write($"ear: recordings cleared ({Store.ClearRecordings()})"); } catch (Exception e) { MindLog.Write($"ear: clear failed ({e.GetType().Name})"); }
                SendStatus();
                break;
            case "correct" when m.Text is { } typed && m.Data is { } heard:
                try
                {
                    int n = Lexicon.LearnCorrection(heard, typed);
                    if (n > 0) Store.SaveLexicon(Lexicon);
                    MindLog.Write($"ear: learned {n} correction(s)");
                }
                catch (Exception e) { MindLog.Write($"ear: learning failed ({e.GetType().Name})"); }
                break;
            case "config": lock (_gate) if (_mic.Running) { _mic.Stop(); OpenMic(); } break;
            case "feed" when _testMode && m.Text is { } path: Feed(path, m.Kind); break;
        }
    }

    private void Phase(string phase, string? why = null)
    {
        if (_phase == phase && why is null) return;
        _phase = phase;
        MindLog.Write($"ear: {phase}{(why is null ? "" : " (" + why + ")")}");
        _send(new MindMsg { T = "ear-state", Phase = phase, Error = why });
    }

    private void StartWaiting()
    {
        lock (_gate)
        {
            if (_phase is EarPhase.Listening or EarPhase.Understanding) return;
            if (!_testMode && !_whisper.RuntimeReady) { Phase(EarPhase.Missing, "runtime"); return; }
            if (!_whisper.ModelReady && !_testMode)
            {
                Phase(EarPhase.Missing, "model");
                _ = Task.Run(async () =>
                {
                    if (await _whisper.DownloadAsync(SendStatus, _quit.Token) && _wakeOn) StartWaiting();
                });
                return;
            }
            if (!OpenMic()) { Phase(EarPhase.MicError); return; }
            _wakeVad.Reset();
            Phase(EarPhase.Waiting);
        }
    }

    /// <summary>The real microphone (never in test mode: the test pipe feeds a file).</summary>
    private bool OpenMic() => _testMode || _mic.Running || _mic.Start(_settings().VoiceMic);

    /// <summary>No listening any more: the mic closes (wake word off).</summary>
    private void Rest()
    {
        _mic.Stop();
        _wakeVad.Reset();
        _listenVad.Reset();
        Phase(EarPhase.Off);
    }

    /// <summary>After listening: back to waiting for «سحر», or to rest.</summary>
    private void Back()
    {
        _listenVad.Reset();
        if (_wakeOn) { _wakeVad.Reset(); Phase(EarPhase.Waiting); }
        else Rest();
    }

    /// <summary>His hotkey: silence her if she talks; send what she heard if she listens; else listen now.</summary>
    private void Wake()
    {
        if (_voice.Speaking) { _voice.Stop(); MindLog.Write("ear: stopped her talking (hotkey)"); return; }
        lock (_gate)
        {
            if (_phase == EarPhase.Listening)
            {
                if (_listenVad.Flush() is { } seg) { Phase(EarPhase.Understanding); _ = Task.Run(() => UnderstandAsync(seg.Samples)); }
                else Back();
                return;
            }
            if (_phase == EarPhase.Understanding) return;
            if (!OpenMic()) { Phase(EarPhase.MicError); return; }
            Listen("hotkey");
        }
    }

    private void Listen(string why)
    {
        _listenVad.Reset();
        _listenSamples = 0;
        Phase(EarPhase.Listening, why);
    }

    private void OnAudio(short[] samples)
    {
        lock (_gate)
        {
            switch (_phase)
            {
                case EarPhase.Waiting:
                    foreach (var seg in _wakeVad.Feed(samples))
                    {
                        if (_checking) continue;   // one check at a time: a piece that comes meanwhile is dropped
                        _checking = true;
                        var (force, local) = (_forceWake, _localTest);   // a test file's kind belongs to its own pieces
                        _forceWake = _localTest = false;
                        _ = Task.Run(() => CheckWakeAsync(seg, force, local));
                    }
                    break;
                case EarPhase.Listening:
                    _listenSamples += samples.Length;
                    if (_listenVad.Feed(samples) is [var heard, ..])
                    {
                        Phase(EarPhase.Understanding);
                        _ = Task.Run(() => UnderstandAsync(heard.Samples));
                    }
                    else if (!_listenVad.InSpeech && _listenSamples > ListenFor.TotalSeconds * EnergyVad.Rate) { MindLog.Write("ear: nothing said"); Back(); }
                    break;
            }
        }
    }

    private async Task CheckWakeAsync(SpeechSegment seg, bool force, bool localTest)
    {
        try
        {
            var sw = Stopwatch.StartNew();
            Interlocked.Increment(ref _checks);
            var head = seg.Samples.Length > WakeWindow.TotalSeconds * EnergyVad.Rate ? seg.Samples[..(int)(WakeWindow.TotalSeconds * EnergyVad.Rate)] : seg.Samples;
            string? text = null;
            if (!force || localTest) text = await _whisper.TranscribeAsync(Wav.Write(head), "سحر", (int)WakeWindow.TotalMilliseconds, _quit.Token);
            if (localTest) _localHeard = text?.Length ?? -1;
            var hit = force ? new WakeWord.Hit(true, "") : WakeWord.Match(text);
            if (!hit.Woke) return;
            Interlocked.Increment(ref _wakes);
            MindLog.Write($"ear: «سحر» heard locally ({sw.ElapsedMilliseconds}ms)");
            _voice.Stop();   // barge-in: her name stops her talking
            lock (_gate)
            {
                if (_phase != EarPhase.Waiting) return;
                if (hit.Rest.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length >= 2)
                {
                    Phase(EarPhase.Understanding, "same-breath");
                    _ = Task.Run(() => UnderstandAsync(seg.Samples));
                }
                else Listen("wake");
            }
        }
        catch (Exception e) { MindLog.Write($"ear: wake check failed ({e.GetType().Name})"); }
        finally { _checking = false; }
    }

    private async Task UnderstandAsync(short[] samples)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var wav = Wav.Write(samples);
            try { Store.Save(wav, DateTimeOffset.Now); } catch (Exception e) { MindLog.Write($"ear: recording not kept ({e.GetType().Name})"); }
            var prompt = Lexicon.Prompt();
            Interlocked.Increment(ref _groqSent);
            var (text, code) = await _groq.TranscribeAsync(wav, _key(), prompt, _quit.Token);
            string kind = "groq";
            if (string.IsNullOrWhiteSpace(text) && code != "ok")
            {
                text = await _whisper.TranscribeAsync(wav, prompt, null, _quit.Token);
                kind = "local";
            }
            if (string.IsNullOrWhiteSpace(text))
            {
                MindLog.Write($"ear: not understood ({code}, {sw.ElapsedMilliseconds}ms)");
                _send(new MindMsg { T = "heard", Ok = false, Error = code == "ok" ? "empty" : code });
                return;
            }
            if (WakeWord.Match(text) is { Woke: true } again) text = again.Rest;   // «سحر افتحي…» in one breath: her name is not the request
            if (string.IsNullOrWhiteSpace(text)) { _send(new MindMsg { T = "heard", Ok = false, Error = "empty" }); return; }
            try
            {
                Lexicon.LearnTranscript(text);
                Store.SaveLexicon(Lexicon);
            }
            catch (Exception e) { MindLog.Write($"ear: learning not kept ({e.GetType().Name})"); }
            text = Lexicon.Fix(text);
            MindLog.Write($"ear: understood ({kind}, {samples.Length / (EnergyVad.Rate / 10) / 10.0:0.0}s audio, {sw.ElapsedMilliseconds}ms)");
            _send(new MindMsg { T = "heard", Ok = true, Text = text, Kind = kind });
        }
        catch (Exception e) { MindLog.Write($"ear: understand failed ({e.GetType().Name})"); _send(new MindMsg { T = "heard", Ok = false, Error = "failed" }); }
        finally { lock (_gate) if (_phase == EarPhase.Understanding) Back(); }
    }

    /// <summary>Test mode: a WAV file in place of the microphone. <paramref name="kind"/>: «wake» — the first piece of speech
    /// counts as «سحر»; «wake+local» — and local whisper still runs on it (its text's length is reported); otherwise the
    /// real local check decides.</summary>
    private void Feed(string path, string? kind)
    {
        short[]? samples;
        try { samples = Wav.Mono16k(File.ReadAllBytes(path)); }
        catch (IOException) { samples = null; }
        if (samples is null) { MindLog.Write("ear: test file unreadable"); return; }
        Interlocked.Increment(ref _pendingFeeds);
        _ = Task.Run(async () =>
        {
            // CI 46415201808: two files fed at once interleaved their chunks (a silence cut his words in two)
            await _feeds.WaitAsync(_quit.Token);
            try
            {
            // a check still running from an earlier file finishes first (its piece is not this file's)
            for (int i = 0; i < 2400 && _checking; i++) await Task.Delay(25);
            lock (_gate)
            {
                _forceWake = kind is "wake" or "wake+local";
                _localTest = kind == "wake+local";
            }
            for (int at = 0; at < samples.Length; at += 1600)
            {
                OnAudio(samples[at..Math.Min(samples.Length, at + 1600)]);
                await Task.Delay(5);
                // the wake check runs between pieces, as with a live microphone (its 2.5 s are long past by then)
                for (int i = 0; i < 400 && _checking; i++) await Task.Delay(25);
            }
            // silence after the file: the last words end, and an ear still listening gives up as with a live mic
            OnAudio(new short[(int)((ListenFor.TotalSeconds + 1) * EnergyVad.Rate)]);
            // what the file started (a check, his words to Groq) ends before the next file
            for (int i = 0; i < 2400 && (_checking || _phase == EarPhase.Understanding); i++) await Task.Delay(25);
            }
            finally
            {
                _feeds.Release();
                Interlocked.Decrement(ref _pendingFeeds);
            }
        });
    }

    public void SendStatus()
    {
        int recs = 0, words = 0;
        long bytes = 0;
        try { recs = Store.Recordings().Count; bytes = Store.Bytes(); words = Lexicon.Data.Words.Count; } catch (Exception) { }
        IReadOnlyList<string> mics = [];
        try { if (!_testMode) mics = Mic.List(); } catch (Exception) { }
        var s = new VoiceStatus(_phase, _whisper.ModelReady && _whisper.RuntimeReady, _whisper.ModelBytes, _whisper.ModelReady ? _whisper.ModelBytes : _whisper.ModelDone,
            _whisper.ModelReady ? "done" : _whisper.DownloadState, recs, bytes, words, mics, _key() is not null);
        var json = JsonSerializer.Serialize(s, VoiceJson.Default.VoiceStatus);
        // test mode: the counters a stage checks (never text): wakes, pieces checked, sent to Groq, local text length
        if (_testMode) json = json[..^1] + FormattableString.Invariant($$$""","test":{"wakes":{{{_wakes}}},"checks":{{{_checks}}},"groq":{{{_groqSent}}},"local":{{{_localHeard}}},"spoken":{{{_voice.Spoken}}},"feeding":{{{(Feeding ? "true" : "false")}}}}}""");
        _send(new MindMsg { T = "voice-status", Data = json });
    }

    public async ValueTask DisposeAsync()
    {
        _quit.Cancel();
        _mic.Dispose();
        await _whisper.DisposeAsync();
    }
}
