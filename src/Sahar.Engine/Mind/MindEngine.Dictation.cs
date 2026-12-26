using Sahar.Core.Settings;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Voice;
using Sahar.Engine.Diagnostics;

namespace Sahar.Engine.Mind;

// 25/12 «الإملاء بأي مكان» (idea 78): his dictation key in any program — a press, his words, a press — and they are written where he is. Her
// brain never sees them; no log holds them, and his clipboard is never touched.
internal sealed partial class MindEngine
{
    private static readonly TimeSpan Kept = TimeSpan.FromMinutes(2);

    private nint _dictateInto;                               // the window he was in at the first press; 0: no dictation
    private (string Text, bool Begun, DateTimeOffset At)? _unwritten;    // his words when he had left that window: the next press writes them where he is
    private (nint Window, DateTimeOffset At)? _wrote;        // what is dictated right after goes on, a space between

    /// <summary>He is dictating or his words are on their way: nothing of hers is said aloud into it.</summary>
    private bool Dictating => _dictateInto != 0;

    public void DictatePressed()
    {
        Log.Write("voice: dictation key");
        if (!(Dictating && Ear == EarPhase.Listening))
        {
            if (Ear == EarPhase.Understanding) return;   // what he said before is still being understood
            var here = Native.GetForegroundWindow();
            var kept = _unwritten;
            _unwritten = null;
            if (kept is { } u && DateTimeOffset.Now - u.At < Kept) { WriteHere(here, u.Text, u.Begun); return; }
            _dictateInto = here;
            if (Speaking) SendIfRunning(new MindMsg { T = "speak-stop" });
        }
        if (!Send(new MindMsg { T = "ear", Op = "dictate" })) OnDictated(new MindMsg { T = "heard", Op = "dictate", Ok = false, Error = "failed" });
    }

    private void OnDictated(MindMsg m)
    {
        var into = _dictateInto;
        _dictateInto = 0;
        if (m.Ok == true && m.Text is { Length: > 0 } text) { WriteHere(into, text); return; }
        Log.Write($"voice: dictation not written ({m.Error ?? "?"})");
        if (m.Error == EarPhase.Muted) _mutedNote.Told();
        Speech.Say(Address.ToYou(m.Error switch
        {
            "empty" => EarPhase.NoWords,
            "mic" => "ما قدرت افتح الميكروفون.",
            EarPhase.Muted => MutedNote.Line,
            "busy" => "لحظة، لسا عم افهم يلي قبلها. اكبس مرة تانية.",
            "model" => "عم نزّل ملف السمع أول (190 ميغا). بس يخلص، اكبس مرة تانية.",
            _ => "ما قدرت اكتب يلي حكيته. شوف أذني من «صوتي وسمعي» بالإعدادات.",
        }));
    }

    /// <summary><paramref name="begun"/>: the end of a sentence whose start is written already: as it is, to the letter.</summary>
    private void WriteHere(nint window, string text, bool begun = false)
    {
        if (Hands is not { } hands) return;
        var now = DateTimeOffset.Now;
        var written = !begun && _wrote is { } w && w.Window == window && now - w.At < Kept ? " " + text : text;
        _ = Task.Run(() =>
        {
            string? why;
            var rest = written;
            try { (why, rest) = hands.TypeHere(window, written); }
            catch (Exception e) { Log.Error("dictation", e); why = "failed"; }
            Ui.TryEnqueue(() => Safe(() =>
            {
                Log.Write($"voice: dictation {(why is null ? "written" : "not written (" + why + ")")} ({text.Length} chars)");   // never the words
                if (why is null) { _wrote = (window, DateTimeOffset.Now); return; }
                bool some = rest.Length < written.Length;
                if (why != "password") _unwritten = (some ? rest : text, begun || some, DateTimeOffset.Now);   // only what is not written yet
                Speech.Say(Address.ToYou(why switch
                {
                    "password" => "هي خانة كلمة سر، ما بكتب فيها.",
                    "moved" => "تركت المحل يلي كنت عم تملي فيه. ارجع عليه واكبس اختصار الإملاء، وبكتبها.",
                    _ => "ما قدرت اكتب هون. روح عالمحل يلي بدك ياه واكبس اختصار الإملاء، وبكتبها.",
                }));
            }));
        });
    }
}
