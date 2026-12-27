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
/// What he says while a piece is checked is kept in memory and is his request when it was her name (<see cref="WakeEar"/>).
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
    // 0.34.1: the larger model he downloads himself, for his words when Groq cannot be reached (her name stays on the small one: fast)
    private readonly WhisperHost _whisperBig;
    private readonly GroqEar _groq = new();
    private readonly WakeEar _waiting = new();
    private readonly EnergyVad _listenVad = new();
    private readonly object _gate = new();
    private readonly CancellationTokenSource _quit = new();
    private readonly SemaphoreSlim _feeds = new(1, 1);   // test files one after another, never interleaved
    private int _pendingFeeds;
    private bool Feeding => Volatile.Read(ref _pendingFeeds) > 0;
    private string _phase = EarPhase.Off;
    private bool _wakeOn, _forceWake, _localTest, _slowTest;
    private bool Checking { get { lock (_gate) return _waiting.Checking; } }
    private long _listenSamples, _quietSamples;
    private TimeSpan _listenFor = ListenFor;
    private long _hold, _deaf;   // 0.29: how long one word after her name waits for more; the first moments after her own voice
    private bool _follow;        // 0.29: listening on without her name (silence, noise and failures end it without a word)
    private long _echo;          // her own voice may still be in the room: only the filtered sound, which has it taken out
    private readonly List<SpeechSegment> _said = [];   // his words that ended in the sound kept from the check, while he still talks
    // 25/12 «الإملاء بأي مكان»: his words for the field he is in, whole, pauses and all; not a request to her
    private bool _dictating, _spoke;
    private long _taken, _still;
    private readonly List<short[]> _dictated = [];
    private bool _testMuted, _wasMuted;
    private long _sinceMuteLook;
    private VoiceStore? _store;
    private VoiceLexicon? _lexicon;
    private int _wakes, _groqSent, _localHeard = -1, _checks;

    public EarHost(Func<SaharSettings> settings, Action<MindMsg> send, Func<string?> key, VoiceHost voice, bool testMode, Func<Task<string?>> card)
    {
        (_settings, _send, _key, _voice, _testMode) = (settings, send, key, voice, testMode);
        _whisperBig = new WhisperHost(big: true, card);
        _mic.Heard += OnAudio;
    }

    /// <summary>The wake word is on, he is dictating, or her hearing file is on its way (the Mind stays up while it is).</summary>
    public bool On => _wakeOn || _dictating || _whisper.DownloadState == "downloading";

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
            case "off": _wakeOn = false; lock (_gate) if (_phase is EarPhase.Waiting or EarPhase.Missing or EarPhase.MicError || Following) Rest(); break;
            case "wake": Wake(); break;
            case "dictate": Dictate(); break;
            case "follow":
                lock (_gate)
                {
                    // what is being checked goes on: «سحر …» said over her last words is still his call
                    if (_phase != EarPhase.Waiting || _voice.Speaking || !OpenMic()) break;
                    Listen("follow");
                    (_follow, _listenFor, _deaf) = (true, TalkOn.Window, EnergyVad.Rate * 3 / 10);
                }
                break;
            case "stop": lock (_gate) if (Following) { MindLog.Write("ear: talking on ended (quiet or off)"); Back(); } break;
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
            case "mute" when _testMode: _testMuted = m.Kind == "on"; break;
        }
    }

    /// <summary>Listening without her name now (nothing sent yet). Under the gate.</summary>
    private bool Following => _follow && _phase == EarPhase.Listening;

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
                FetchModel();
                return;
            }
            if (!OpenMic()) { Phase(EarPhase.MicError); return; }
            _waiting.Reset();
            Phase(EarPhase.Waiting);
        }
    }

    /// <summary>The real microphone (never in test mode: the test pipe feeds a file).</summary>
    private bool OpenMic() => _testMode || _mic.Running || _mic.Start(_settings().VoiceMic);

    private bool Muted => _testMode ? _testMuted : Mic.Muted(_settings().VoiceMic);

    /// <summary>26/12: once a minute while she waits for «سحر», away from the microphone's thread: a muted one gives silence, not an error.
    /// The engine decides when he is told.</summary>
    private void LookAtMute()
    {
        try
        {
            bool muted = Muted;
            lock (_gate)
            {
                if (_phase != EarPhase.Waiting || (!muted && !_wasMuted)) return;
                if (muted != _wasMuted) MindLog.Write($"ear: the microphone is {(muted ? "muted" : "open again")} in Windows");
                _wasMuted = muted;
                _send(new MindMsg { T = "ear-mute", Ok = muted });
            }
        }
        catch (Exception e) { MindLog.Write($"ear: mute not read ({e.GetType().Name})"); }
    }

    /// <summary>No listening any more: the mic closes (wake word off).</summary>
    private void Rest()
    {
        _mic.Stop();
        _waiting.Reset();
        _listenVad.Reset();
        Phase(EarPhase.Off);
    }

    /// <summary>After listening: back to waiting for «سحر», or to rest.</summary>
    private void Back()
    {
        _follow = false;
        _listenVad.Reset();
        _said.Clear();
        if (_wakeOn) { _waiting.Reset(); Phase(EarPhase.Waiting); }
        else Rest();
    }

    /// <summary>His hotkey: silence her if she talks; send what she heard if she listens; else listen now.</summary>
    private void Wake()
    {
        if (_voice.Speaking) { _voice.Stop(); MindLog.Write("ear: stopped her talking (hotkey)"); return; }
        lock (_gate)
        {
            if (_dictating) { if (_phase == EarPhase.Listening) EndDictation(); return; }   // his other key: the dictation ends, nothing goes to her
            if (_phase == EarPhase.Listening)
            {
                bool nothing = _said.Count == 0 && !_listenVad.InSpeech;
                if (_follow && nothing) { Listen("hotkey"); return; }   // «كبسة: بسمعك», not a close
                _follow = false;   // his key: a failure is told, as after her name
                if (_listenVad.Flush() is { } seg) Understand(seg);
                else if (_said.Count > 0) Understand();
                else Back();
                return;
            }
            if (_phase == EarPhase.Understanding) return;
            if (Muted) { MindLog.Write("ear: hotkey, but the microphone is muted"); _send(new MindMsg { T = "heard", Ok = false, Error = EarPhase.Muted }); return; }
            if (!OpenMic()) { Phase(EarPhase.MicError); return; }
            Listen("hotkey");
        }
    }

    /// <summary>His dictation key: a press starts, a press ends and writes. What she was listening to for herself is dropped.</summary>
    private void Dictate()
    {
        if (_voice.Speaking) _voice.Stop();
        lock (_gate)
        {
            if (_dictating && _phase == EarPhase.Listening) { EndDictation(); return; }
            // what cannot begin is told at once, before he speaks for nothing
            if (_phase == EarPhase.Understanding) { if (!_dictating) NotNow("busy"); return; }   // his own dictation on its way: one press too many
            if (!_testMode && !_whisper.RuntimeReady) { NotNow("failed"); return; }
            if (!_testMode && !_whisper.ModelReady) { FetchModel(); NotNow("model"); return; }
            if (Muted) { NotNow(EarPhase.Muted); return; }
            if (!OpenMic()) { Phase(EarPhase.MicError); NotNow("mic"); return; }
            Listen("dictate");
            _dictated.Clear();
            (_dictating, _spoke, _taken, _still) = (true, false, 0, 0);
            var mine = ++_dictation;
            // by the clock too: a microphone that went away sends no sound to count
            _ = Task.Delay(Dictation.Longest + TimeSpan.FromSeconds(5), _quit.Token).ContinueWith(_ =>
            {
                lock (_gate) if (_dictating && _dictation == mine && _phase == EarPhase.Listening) EndDictation();
            }, TaskContinuationOptions.OnlyOnRanToCompletion);
        }
        if (_key() is not null) Ready();   // without a key Listen did it
    }

    private int _dictation;

    private void NotNow(string why) => _send(new MindMsg { T = "heard", Op = "dictate", Ok = false, Error = why });

    /// <summary>Her small ear's file, once; the wake word starts when it is there and wanted.</summary>
    private void FetchModel() => _ = Task.Run(async () =>
    {
        if (await _whisper.DownloadAsync(SendStatus, _quit.Token) && _wakeOn) StartWaiting();
    });

    /// <summary>25/12: her larger ear starts while he speaks: its loading is not waited for after his last word.</summary>
    private void Ready() => _ = Task.Run(async () =>
    {
        try { await _whisperBig.WarmAsync(_quit.Token); } catch (Exception e) { MindLog.Write($"ear: not ready ({e.GetType().Name})"); }
    });

    /// <summary>One piece of his dictation. Under the gate.</summary>
    private void TakeDown(short[] samples, short[]? raw)
    {
        _dictated.Add(raw ?? samples);
        _taken += samples.Length;
        bool speech = _listenVad.Feed(samples, raw).Count > 0 || _listenVad.InSpeech;
        _spoke |= speech;
        _still = speech ? 0 : _still + samples.Length;
        static TimeSpan Time(long n) => TimeSpan.FromSeconds(n / (double)EnergyVad.Rate);
        if (Dictation.After(Time(_taken), Time(_still), _spoke) != Dictation.Next.Go) EndDictation();   // nothing said: she tells him so
    }

    /// <summary>Under the gate.</summary>
    private void EndDictation()
    {
        short[] all = _spoke ? [.. _dictated.SelectMany(p => p)] : [];
        _dictated.Clear();
        _listenVad.Reset();
        Phase(EarPhase.Understanding, "dictate");
        _ = Task.Run(() => WriteDownAsync(all));
    }

    /// <summary>His dictation becomes text on this PC and goes to the field he is in: no recording is kept, nothing is learned, no word reaches a log.</summary>
    private async Task WriteDownAsync(short[] samples)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            string? heard = null;
            if (samples.Length > 0)
            {
                var wav = Wav.Write(samples);
                int limit = 30 + samples.Length / EnergyVad.Rate * 2;
                heard = await _whisperBig.TranscribeAsync(wav, Dictation.Prompt, null, _quit.Token, limitSeconds: limit) ?? await _whisper.TranscribeAsync(wav, Dictation.Prompt, null, _quit.Token, limitSeconds: limit);
                if (heard is null) { MindLog.Write("ear: dictation failed"); _send(new MindMsg { T = "heard", Op = "dictate", Ok = false, Error = "failed" }); return; }
            }
            var text = Dictation.Written(heard is null ? null : Lexicon.Fix(heard));
            MindLog.Write($"ear: dictation {(text is null ? "empty" : "written")} ({samples.Length / (EnergyVad.Rate / 10) / 10.0:0.0}s audio, {sw.ElapsedMilliseconds}ms)");
            _send(new MindMsg { T = "heard", Op = "dictate", Ok = text is not null, Text = text, Error = text is null ? "empty" : null, Kind = "local" });
        }
        catch (Exception e) { MindLog.Write($"ear: dictation failed ({e.GetType().Name})"); _send(new MindMsg { T = "heard", Op = "dictate", Ok = false, Error = "failed" }); }
        finally { lock (_gate) { _dictating = false; if (_phase == EarPhase.Understanding) Back(); } }
    }

    private void Listen(string why)
    {
        _listenVad.Reset();
        _said.Clear();
        _listenSamples = _hold = _deaf = 0;
        (_follow, _listenFor) = (false, ListenFor);
        Phase(EarPhase.Listening, why);
        if (_key() is null) Ready();   // his words will be understood here
    }

    private void OnAudio(short[] samples, short[]? raw = null, bool played = false)
    {
        lock (_gate)
        {
            if (_voice.Speaking) _echo = EnergyVad.Rate / 2;
            else if (_echo > 0) _echo -= samples.Length;
            if (_echo > 0) raw = null;
            switch (_phase)
            {
                case EarPhase.Waiting:
                    _waiting.Hear(samples, hers: _voice.Speaking, raw, played);
                    _quietSamples += samples.Length;
                    CheckNext();
                    if ((_sinceMuteLook += samples.Length) >= 60 * EnergyVad.Rate) { _sinceMuteLook = 0; _ = Task.Run(LookAtMute); }
                    // a voice too quiet to be cut as speech leaves this trace (numbers only, at most once a minute)
                    if (_quietSamples >= 60 * EnergyVad.Rate)
                    {
                        _quietSamples = 0;
                        if (_waiting.TakeLoudest() is > 90 and var loudest) MindLog.Write(FormattableString.Invariant($"ear: no piece in a minute (loudest {loudest:0}, floor {_waiting.Floor:0})"));
                    }
                    break;
                case EarPhase.Listening when _dictating: TakeDown(samples, played ? null : raw); break;
                case EarPhase.Listening:
                    if (_follow && _voice.Speaking) { Back(); break; }   // a reminder of hers started: she does not answer herself
                    if (_deaf > 0) { _deaf -= samples.Length; break; }   // the end of her own voice in the room
                    _listenSamples += samples.Length;
                    if (HearHim(samples, played ? null : raw)) break;   // a video from the speakers is not his request
                    if (_said.Count > 0 && !_listenVad.InSpeech && _listenSamples >= _hold) { Understand(); break; }   // what followed was too short to be words
                    if (!_listenVad.InSpeech && _said.Count == 0 && _listenSamples > _listenFor.TotalSeconds * EnergyVad.Rate)
                    {
                        MindLog.Write(FormattableString.Invariant($"ear: nothing said (loudest {_listenVad.TakeLoudest():0}, floor {_listenVad.Floor:0})"));
                        Back();
                    }
                    break;
            }
        }
    }

    /// <summary>His words, as they come; true when they ended and went to be understood.</summary>
    private bool HearHim(short[] samples, short[]? raw)
    {
        var ended = _listenVad.Feed(samples, raw);
        _said.AddRange(ended);
        if (ended.Count == 0 || _listenVad.InSpeech) return false;
        Understand();
        return true;
    }

    private void Understand(SpeechSegment? last = null)
    {
        short[] all = [.. _said.SelectMany(s => s.Said), .. last?.Said ?? []];
        _said.Clear();
        Phase(EarPhase.Understanding);
        bool follow = _follow;
        _ = Task.Run(() => UnderstandAsync(all, follow));
    }

    /// <summary>One check at a time; a piece that ends meanwhile waits for it. Under the gate.</summary>
    private void CheckNext()
    {
        if (_waiting.Next() is not { } seg) return;
        _quietSamples = 0;
        var (force, local, slow) = (_forceWake, _localTest, _slowTest);   // a test file's kind belongs to its own pieces
        _forceWake = _localTest = _slowTest = false;
        _ = Task.Run(() => CheckWakeAsync(seg, force, local, slow));
    }

    private async Task CheckWakeAsync(SpeechSegment seg, bool force, bool localTest, bool slow)
    {
        try
        {
            var sw = Stopwatch.StartNew();
            if (slow) await Task.Delay(3000, _quit.Token);   // test mode: as slow as whisper on a busy laptop
            Interlocked.Increment(ref _checks);
            var head = seg.Head(WakeWindow);
            string? text = null;
            if (!force || localTest) text = await _whisper.TranscribeAsync(Wav.Write(head), Sahar.Core.HerName.Plain, (int)WakeWindow.TotalMilliseconds + seg.Before * 1000 / EnergyVad.Rate, _quit.Token);
            if (localTest) _localHeard = text?.Length ?? -1;
            var hit = force ? new WakeWord.Hit(true, "") : WakeWord.Match(text);
            int waiting;
            bool stale;
            lock (_gate) (waiting, stale) = (_waiting.Waiting, _waiting.Stale);
            MindLog.Write(FormattableString.Invariant($"ear: checked (level {EnergyVad.Rms(seg.Samples):0}, {seg.Length.TotalSeconds:0.0}s, {sw.ElapsedMilliseconds}ms, {(hit.Woke ? "her name" : text is null ? "no text" : "other")}, {waiting} waiting)"));
            if (!hit.Woke || stale) return;
            Interlocked.Increment(ref _wakes);
            MindLog.Write($"ear: «{Sahar.Core.HerName.Plain}» heard locally ({sw.ElapsedMilliseconds}ms)");
            _voice.Stop();   // barge-in: her name stops her talking
            lock (_gate)
            {
                if ((_phase != EarPhase.Waiting && !Following) || _waiting.Stale) return;
                var next = TalkOn.After(hit, seg.Capped, seg.Played);
                if (next == WakeNext.SameBreath)
                {
                    Phase(EarPhase.Understanding, "same-breath");
                    _ = Task.Run(() => UnderstandAsync(seg.Said, follow: false));
                }
                else
                {
                    // what came after his call: kept while it was checked, then what her open ear already has
                    SpeechSegment[] open = !Following ? [] : _listenVad.Flush() is { } going ? [.. _said, going] : [.. _said];
                    short[] carry = [.. _waiting.Carry(seg), .. open.SelectMany(s => s.Beside)], carryRaw = [.. _waiting.CarryRaw(seg), .. open.SelectMany(s => s.Said)];
                    _waiting.Reset();
                    Listen("wake");
                    if (next == WakeNext.Short)
                    {
                        // «سحر وقفي», or a video spoke after her name: that may be all of it; a moment for more, then it goes as it is
                        _said.Add(seg);
                        _hold = (long)(TalkOn.Breath.TotalSeconds * EnergyVad.Rate);
                    }
                    if (carry.Length > 0) HearHim(carry, carryRaw);
                }
            }
        }
        catch (Exception e) { MindLog.Write($"ear: wake check failed ({e.GetType().Name})"); }
        finally { lock (_gate) { _waiting.Done(); if (_phase == EarPhase.Waiting) CheckNext(); } }
    }

    private async Task UnderstandAsync(short[] samples, bool follow)
    {
        var sw = Stopwatch.StartNew();
        try
        {
            var wav = Wav.Write(samples);
            void Keep()
            {
                try { Store.Save(wav, DateTimeOffset.Now); } catch (Exception e) { MindLog.Write($"ear: recording not kept ({e.GetType().Name})"); }
            }
            if (!follow) Keep();
            var prompt = Lexicon.Prompt();
            Interlocked.Increment(ref _groqSent);
            var (text, code) = await _groq.TranscribeAsync(wav, _key(), prompt, _quit.Token);
            string kind = "groq";
            if (string.IsNullOrWhiteSpace(text) && code != "ok")
            {
                text = await _whisperBig.TranscribeAsync(wav, prompt, null, _quit.Token) ?? await _whisper.TranscribeAsync(wav, prompt, null, _quit.Token);
                kind = "local";
            }
            if (string.IsNullOrWhiteSpace(text) || TalkOn.Noise(text, follow))
            {
                MindLog.Write($"ear: not understood ({(string.IsNullOrWhiteSpace(text) ? code : "noise")}, {sw.ElapsedMilliseconds}ms{(follow ? ", talking on" : "")})");
                if (follow) return;
                _send(new MindMsg { T = "heard", Ok = false, Error = !string.IsNullOrWhiteSpace(text) || code == "ok" ? "empty" : code });
                return;
            }
            if (follow) Keep();   // the room's noise is never kept
            if (TalkOn.OnlyName(text))
            {
                // only her name: she listens, as after «سحر» alone
                MindLog.Write("ear: only her name");
                lock (_gate) if (_phase == EarPhase.Understanding) Listen("wake");
                return;
            }
            if (WakeWord.Match(text) is { Woke: true, Rest.Length: > 0 } again) text = again.Rest;   // «سحر افتحي…» in one breath: her name is not the request
            try
            {
                if (!follow)   // it may be someone else in the room
                {
                    Lexicon.LearnTranscript(text);
                    Store.SaveLexicon(Lexicon);
                }
            }
            catch (Exception e) { MindLog.Write($"ear: learning not kept ({e.GetType().Name})"); }
            text = Lexicon.Fix(text);
            MindLog.Write($"ear: understood ({kind}, {samples.Length / (EnergyVad.Rate / 10) / 10.0:0.0}s audio, {sw.ElapsedMilliseconds}ms)");
            _send(new MindMsg { T = "heard", Ok = true, Text = text, Kind = kind, Op = follow ? "follow" : null });
        }
        catch (Exception e) { MindLog.Write($"ear: understand failed ({e.GetType().Name})"); if (!follow) _send(new MindMsg { T = "heard", Ok = false, Error = "failed" }); }
        finally { lock (_gate) if (_phase == EarPhase.Understanding) Back(); }
    }

    /// <summary>Test mode: a WAV file in place of the microphone. <paramref name="kind"/>: «wake» — the first piece of speech
    /// counts as «سحر»; «wake+local» — and local whisper still runs on it (its text's length is reported); «wake+slow» — its
    /// check takes 3 s and the rest of the file comes meanwhile, as he keeps talking; otherwise the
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
            for (int i = 0; i < 2400 && Checking; i++) await Task.Delay(25);
            lock (_gate)
            {
                _forceWake = kind is "wake" or "wake+local" or "wake+slow";
                _localTest = kind == "wake+local";
                _slowTest = kind == "wake+slow";
            }
            for (int at = 0; at < samples.Length; at += 1600)
            {
                OnAudio(samples[at..Math.Min(samples.Length, at + 1600)]);
                await Task.Delay(5);
                // the wake check runs between pieces, as with a live microphone (its 2.5 s are long past by then)
                for (int i = 0; i < 400 && kind != "wake+slow" && Checking; i++) await Task.Delay(25);
            }
            // silence after the file: the last words end, and an ear still listening gives up as with a live mic
            OnAudio(new short[(int)((ListenFor.TotalSeconds + 1) * EnergyVad.Rate)]);
            // what the file started (a check, his words to Groq) ends before the next file
            for (int i = 0; i < 2400 && (Checking || _phase == EarPhase.Understanding); i++) await Task.Delay(25);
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
        bool muted = false;
        try { muted = _phase == EarPhase.Waiting && Muted; } catch (Exception) { }
        var s = new VoiceStatus(muted ? EarPhase.Muted : _phase, _whisper.ModelReady && _whisper.RuntimeReady, _whisper.ModelBytes, _whisper.ModelReady ? _whisper.ModelBytes : _whisper.ModelDone,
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
        await _whisperBig.DisposeAsync();
    }
}
