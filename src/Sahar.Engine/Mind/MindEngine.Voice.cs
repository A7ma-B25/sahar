using System.Text;
using Sahar.Core.Chat;
using Sahar.Core.Mind.Eyes;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Voice;
using Sahar.Core.Protocol;
using Sahar.Core.Settings;
using Sahar.Engine.Diagnostics;

namespace Sahar.Engine.Mind;

// 0.23 Mark I-a: her ear and her voice on the engine side — the wake word's state (the «عم اسمع» face and ring), his
// words as a voice turn, her reply spoken sentence by sentence (voice follows voice), barge-in, her own lines aloud only
// when nothing says quiet. Audio never comes here: only phases, his text and her sentences.
internal sealed partial class MindEngine
{
    /// <summary>Where her ear is (EarPhase wire names).</summary>
    public string Ear { get; private set; } = EarPhase.Off;
    /// <summary>She is talking aloud now.</summary>
    public bool Speaking { get; private set; }
    /// <summary>Her ear changed (App shows the listening face and ring).</summary>
    public event Action<string>? EarChanged;
    /// <summary>His words after «سحر» (App runs them as a voice line).</summary>
    public Action<string>? VoiceLine { get; set; }
    /// <summary>The quiet senses her own lines aloud respect (App sets them).</summary>
    public Func<bool> VideoPlaying { get; set; } = () => false;
    public Func<bool> QuietHours { get; set; } = () => false;

    private bool _voiceNext;
    private string? _voiceTurn;
    private string? _written;   // the voice turn whose answer holds what she saw: it is written, and only EyesWords.Written is said
    private SentenceFeed? _feed;
    private (string Text, DateTimeOffset At)? _heard;
    private string _voiceStatus = "null";
    private int _sentencesSent;
    private string? _speakId;
    private string? _unsaid;                   // 25/12: the reply his dictation cut in on
    private string? _replyId;                  // 0.29: the last thing she said aloud to him (not a line of her own)
    private string? _spokenId;                 // what she finished saying last, by herself
    private bool _following;                   // her ear is open without her name
    private Windows.System.DispatcherQueueTimer? _followWatch;
    private readonly TalkOn _talk = new();
    private readonly MutedNote _mutedNote = new();

    partial void AttachVoice()
    {
        Received += m => Safe(() => OnVoice(m));
        SettingsChanged += s => Ui.TryEnqueue(() => Safe(() => ApplyVoice(s)));
        Ui.TryEnqueue(() => Safe(() => ApplyVoice(Settings())));
        // The settings page's «صوتها» (production): her ear's facts, «امسح التسجيلات».
        Pipe.Register("voice-status", _ =>
        {
            // Opening the page never starts her brain's process: with it off, the facts the engine can see itself.
            bool asked = SendIfRunning(new MindMsg { T = "ear", Op = "status" });   // the page's next poll reads the fresh facts
            var json = asked && _voiceStatus != "null" ? _voiceStatus : LocalVoiceStatus();
            return new PipeReply(true, "json64=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(json)) + $" ear={Ear} asked={(asked ? "true" : "false")}");
        });
        Pipe.Register("voice-clear", _ =>
        {
            Send(new MindMsg { T = "ear", Op = "clear" });
            Log.Write("voice: recordings cleared (his choice)");
            return new PipeReply(true, "ok=true");
        });
        if (TestMode)
        {
            // A WAV file in place of the microphone (kind: wake | wake+local | none), then her ear's state and counters.
            Pipe.Register("voice-feed", r =>
            {
                var path = r.Args?.GetValueOrDefault("path");
                if (string.IsNullOrEmpty(path) || !File.Exists(path)) return new PipeReply(false, "voice-feed needs an existing path");
                return new PipeReply(Send(new MindMsg { T = "ear", Op = "feed", Text = path, Kind = r.Args?.GetValueOrDefault("kind") }), "ok=true");
            });
            Pipe.Register("voice-mute", r => new PipeReply(Send(new MindMsg { T = "ear", Op = "mute", Kind = r.Args?.GetValueOrDefault("state") }), "ok=true"));
            Pipe.Register("voice-hotkey", _ => { HotkeyPressed(); return new PipeReply(true, VoiceDescribe()); });
            Pipe.Register("debug-voice", _ => { SendIfRunning(new MindMsg { T = "ear", Op = "status" }); return new PipeReply(true, VoiceDescribe()); });
            // What her hands would have done (test mode records instead of acting): kind:target lines, for the stage only.
            Pipe.Register("debug-hands", _ => new PipeReply(true, "record64=" + Convert.ToBase64String(Encoding.UTF8.GetBytes(string.Join('\n', Hands?.Record ?? [])))));
            // 25/12: his dictation really typed into the window in front (the stage's own text box), or refused; numbers only.
            Pipe.Register("hands-type", c =>
            {
                var text = Encoding.UTF8.GetString(Convert.FromBase64String(c.Args?.GetValueOrDefault("text64") ?? ""));
                nint window = c.Args?.ContainsKey("elsewhere") == true ? 1 : Native.GetForegroundWindow();
                var (why, left) = Task.Run(() => Hands!.TypeHere(window, text, real: true)).GetAwaiter().GetResult();
                return new PipeReply(true, $"why={why ?? "written"} left={left.Length}");
            });
        }
    }

    /// <summary>Her ear's facts without her brain's process: whether the pinned files are there, and the recordings'
    /// count and size on disk (their names only; nothing is opened). The Groq note is left to the live status.</summary>
    private string LocalVoiceStatus()
    {
        try
        {
            var pins = WhisperPins.Load();
            static bool Has(WhisperModelPin m)
            {
                var f = Path.Combine(Sahar.Core.Mind.MindPaths.Ear, m.File);
                return File.Exists(f) && new FileInfo(f).Length == m.Bytes;
            }
            bool runtime = File.Exists(Path.Combine(AppContext.BaseDirectory, "runtime", "whisper", "whisper-server.exe"));
            bool ready = runtime && Has(pins.Model) && Has(pins.Vad);
            var recs = Directory.Exists(Sahar.Core.Mind.MindPaths.Voice) ? new DirectoryInfo(Sahar.Core.Mind.MindPaths.Voice).GetFiles(VoiceStore.Prefix + "*.enc") : [];
            long total = pins.Model.Bytes + pins.Vad.Bytes;
            var s = new VoiceStatus(Ear, ready, total, ready ? total : 0, ready ? "done" : null, recs.Length, recs.Sum(f => f.Length), 0, [], GroqKey: true);
            return System.Text.Json.JsonSerializer.Serialize(s, VoiceJson.Default.VoiceStatus);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return "null"; }
    }

    private string VoiceDescribe() =>
        $"ear={Ear} speaking={(Speaking ? "true" : "false")} voiceTurn={_voiceTurn ?? "-"} sentences={_sentencesSent} json64={Convert.ToBase64String(Encoding.UTF8.GetBytes(_voiceStatus))}";

    /// <summary>The wake word on or off (on starts her brain's process and keeps it up; it downloads her ear first).</summary>
    private void ApplyVoice(SaharSettings s)
    {
        if (!s.VoiceFollow || !s.VoiceWake) EndFollow("off");
        if (s.VoiceWake) { Send(new MindMsg { T = "ear", Op = "on" }); SendIfRunning(new MindMsg { T = "ear", Op = "config" }); }
        else SendIfRunning(new MindMsg { T = "ear", Op = "off" });
    }

    /// <summary>His listening hotkey: stop her talking, or send what she heard, or listen now.</summary>
    public void HotkeyPressed()
    {
        if (Speaking) SendIfRunning(new MindMsg { T = "speak-stop" });
        Send(new MindMsg { T = "ear", Op = "wake" });
        Log.Write("voice: hotkey");
    }

    /// <summary>A voice line (App's chat path, after its fast path): her brain takes it as a «voice» turn.</summary>
    public bool TakeVoice(ChatCommand c, string text)
    {
        _voiceNext = true;
        try { return TakeChat(c, text); }
        finally { _voiceNext = false; }
    }

    /// <summary>Says a whole line aloud now (a fast-path reply to his voice, her «ما قدرت افهم»).</summary>
    public void SpeakLine(string text) => _replyId = SpeakAll(text);

    private string SpeakAll(string text)
    {
        var id = "v" + (++_turnSeq).ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (var s in new SentenceFeed().Final(text)) Speak(id, s);
        SendIfRunning(new MindMsg { T = "speak-end", Id = id });
        return id;
    }

    /// <summary>Her own line (a reminder, an initiative line) aloud — only with his voice set up and when nothing says
    /// quiet (hushed, fullscreen, a video, a call, his quiet hours, the adhan).</summary>
    public void SpeakOwn(string text)
    {
        if (!Settings().VoiceWake) return;
        if (!QuietNow()) SpeakAll(text);
    }

    private bool QuietNow() =>
        Dictating || !VoiceRoute.OwnLineAloud(Dnd.On, Director.Where != Sahar.Core.Brain.FullscreenWhere.None, VideoPlaying(), CameraMic.InUse, QuietHours(), Director.Adhan);

    /// <summary>0.29 «حكي متواصل»: she finished answering him aloud; her ear opens once more without her name.</summary>
    private void TalkOnNow(string? finished)
    {
        if (_replyId is null || _replyId != finished || _voiceTurn is not null) return;
        _replyId = null;
        if (!_talk.MayFollow(FollowOn, FollowQuiet())) return;
        _talk.Followed();
        SendIfRunning(new MindMsg { T = "ear", Op = "follow" });
    }

    private bool FollowOn => Settings() is { VoiceWake: true, VoiceFollow: true };

    /// <summary>Also when he hid her, the session is locked, or the Quran plays (its recitation is not his words).</summary>
    private bool FollowQuiet() => QuietNow() || Director.AskedHidden || Director.Quran || Quran.Playing || SessionLocked();

    /// <summary>While her ear is open without her name, the moment is looked at each second: a video, a call, fullscreen, hush,
    /// quiet hours, the adhan, the Quran, hidden, locked, or the switch off closes it.</summary>
    private void WatchFollow(bool on)
    {
        _following = on;
        if (!on) { _followWatch?.Stop(); return; }
        if (_followWatch is null)
        {
            _followWatch = Ui.CreateTimer();
            _followWatch.Interval = TimeSpan.FromSeconds(1);
            _followWatch.Tick += (_, _) => Safe(() => { if (!FollowOn || FollowQuiet()) EndFollow("quiet"); });
        }
        _followWatch.Start();
    }

    private void EndFollow(string why)
    {
        if (!_following) return;
        WatchFollow(false);
        SendIfRunning(new MindMsg { T = "ear", Op = "stop" });
        Log.Write($"voice: talking on ended ({why})");
    }

    private void Speak(string id, string sentence)
    {
        // her answer to what he asked before stays in writing, all of it: his microphone is open
        if (Dictating) _unsaid = id;
        if (_unsaid == id) { _replyId = null; return; }
        if (_speakId != id && Speaking) SendIfRunning(new MindMsg { T = "speak-stop" });
        _speakId = id;
        if (Send(new MindMsg { T = "speak", Id = id, Text = sentence })) _sentencesSent++;
    }

    /// <summary>Called by OnChat for a voice turn: her reply to it will be spoken.</summary>
    private void VoiceTurnStarted(string id)
    {
        if (Speaking) SendIfRunning(new MindMsg { T = "speak-stop" });   // his new words: her old reply stops
        _voiceTurn = id;
        _feed = new SentenceFeed();
    }

    /// <summary>His typed line right after a voice line that it sets right teaches her ear (the words only).</summary>
    private void MaybeCorrection(string typed)
    {
        if (_heard is not { } h) return;
        _heard = null;
        if (Corrections.IsCorrection(h.Text, typed, DateTimeOffset.Now - h.At))
            SendIfRunning(new MindMsg { T = "ear", Op = "correct", Text = typed, Data = h.Text });
    }

    private void OnVoice(MindMsg m)
    {
        switch (m.T)
        {
            case "ear-state" when m.Phase is { } phase:
                Ear = phase;
                if (m.Error is "wake" or "hotkey" or "same-breath") _talk.Named();
                WatchFollow(phase == EarPhase.Listening && m.Error == "follow");
                Log.Write($"voice: ear {phase}{(m.Error is { } why ? " (" + why + ")" : "")}");
                EarChanged?.Invoke(phase);
                break;
            case "ear-mute":   // 26/12: she waits for «سحر» and Windows has his microphone muted (or open again)
                if (!_mutedNote.Tell(m.Ok == true, QuietNow() || Idle.Away || SessionLocked() || Director.AskedHidden)) break;
                Log.Write("voice: told him the microphone is muted");
                Speech.Say(Address.ToYou(MutedNote.Line));
                break;
            case "speaking":
                Speaking = m.Phase == "on";
                if (!Speaking && m.Ok == true) { _spokenId = m.Id; TalkOnNow(m.Id); }
                break;
            case "voice-status" when m.Data is { Length: < 8192 } json:
                _voiceStatus = json;
                break;
            case "heard" when m.Op == "dictate": OnDictated(m); break;
            case "heard":
                if (m.Op == "follow" && (!FollowOn || FollowQuiet())) { Log.Write("voice: words dropped (quiet or off)"); break; }
                if (m.Ok == true && m.Text is { Length: > 0 } said)
                {
                    Log.Write($"voice: heard ({said.Length} chars, {m.Kind ?? "?"})");   // never the words
                    _heard = (said, DateTimeOffset.Now);
                    _talk.Heard(said);
                    VoiceLine?.Invoke(said);
                }
                else
                {
                    Log.Write($"voice: not understood ({m.Error ?? "?"})");
                    if (m.Error == EarPhase.Muted) _mutedNote.Told();
                    var line = Address.ToYou(m.Error switch { "empty" => EarPhase.NoWords, EarPhase.Muted => MutedNote.Line, _ => EarPhase.CouldNot });
                    Speech.Say(line);
                    if (m.Error is not ("offline" or "timeout" or "no-key")) SpeakLine(line);   // offline: text only, never a hang
                }
                break;
            case "partial" when m.Id is not null && m.Id == _voiceTurn && m.Id != _written && _feed is { } f && m.Text is { } partial:
                foreach (var s in f.Partial(partial)) Speak(m.Id, s);
                break;
            case "say" when m.Id is not null && m.Id == _voiceTurn && m.Final != false && _feed is { } f && m.Text is { } final:
                bool more = false;
                foreach (var s in m.Id == _written ? [EyesWords.Written] : f.Final(final)) { Speak(m.Id, s); more = true; }
                _replyId = m.Id;
                SendIfRunning(new MindMsg { T = "speak-end", Id = m.Id });
                _voiceTurn = null;
                _feed = null;
                if (!more && !Speaking && _spokenId == m.Id) TalkOnNow(m.Id);   // she had finished before its last words came
                break;
            case "error" when m.Id is not null && m.Id == _voiceTurn && m.Error != "timeout":
                if (ChatReply.ForError(m.Error) is { } err) SpeakLine(Address.ToYou(err));
                _voiceTurn = null;
                _feed = null;
                break;
        }
    }
}
