using Sahar.Core.Mind;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Online;
using Sahar.Core.Mind.Voice;
using Sahar.Core.Text;
using Sahar.Mind;
using Sahar.Mind.Voice;


namespace Sahar.Mind
{
    // ponytail: WhisperHost only needs this to put whisper-server in a kill-on-close job; a dev console has no use for it.
    internal static class Native { public static void KillWithMe(nint process) { } public static string Downloads() => ""; }
}

// ear-check's engine: for each NN.wav prints one line of numbers, never any text (the sentence, the transcript, the key). The one exception is EAR_FORMS=1, a local-only diagnostic (off by default, never set by a script) that prints how her name was spelled (the first words heard) to stderr.
//   EarCheck <wav-folder> <sentences-file>
// level: median RMS of the voiced 30 ms frames; cut: the VAD cut a piece (at his mic's level); wake: local whisper on
// the piece's first 2.5 s (prompt «سحر») hears her name; wer_*: word error rate of the whole file against its sentence.
static class Program
{
    // the same two numbers as EarHost (WakeWindow, ListenFor); EarHost itself is not linked here
    static readonly TimeSpan WakeWindow = TimeSpan.FromMilliseconds(2500), ListenFor = TimeSpan.FromSeconds(8);

    static async Task<int> Main(string[] a)
    {
        if (a is ["record", var to, var lines, var from]) return Record(to, lines, int.Parse(from, System.Globalization.CultureInfo.InvariantCulture));
        if (a.Length != 2) { Console.Error.WriteLine("usage: EarCheck <wav-folder> <sentences-file>"); return 2; }
        var sentences = File.ReadAllLines(a[1]).Where(l => l.Trim().Length > 0).ToArray();
        string? key = null;
        try { key = new OnlineKeys(MindParts.SecretBox(MindPaths.Personal)).Get(ProviderProfiles.GroqId); } catch (Exception) { }
        var lex = new VoiceLexicon();
        try { lex = new VoiceStore(new SecretBox(MindPaths.Voice, KeyWrap.Default)).Lexicon(); } catch (Exception) { }
        var prompt = lex.Prompt();
        await using var whisper = new WhisperHost();
        var groq = new GroqEar();
        if (!whisper.RuntimeReady || !whisper.ModelReady) { Console.Error.WriteLine("local whisper is not ready (runtime or model files missing)"); return 3; }
        for (int i = 1; i <= sentences.Length; i++)
        {
            var path = Path.Combine(a[0], $"{i:00}.wav");
            if (!File.Exists(path)) { Console.WriteLine($"n={i} missing=1"); continue; }
            var bytes = File.ReadAllBytes(path);
            var pcm = Wav.Mono16k(bytes);
            if (pcm is null) { Console.WriteLine($"n={i} missing=1"); continue; }
            var (level, seg) = Capture(pcm);
            bool wake = false;
            if (seg is not null)
            {
                var head = seg.Samples.Length > WakeWindow.TotalSeconds * EnergyVad.Rate ? seg.Samples[..(int)(WakeWindow.TotalSeconds * EnergyVad.Rate)] : seg.Samples;
                var t = await whisper.TranscribeAsync(Wav.Write(head), "سحر", (int)WakeWindow.TotalMilliseconds, CancellationToken.None);
                wake = WakeWord.Match(t).Woke;
                // EAR_FORMS=1: the first two words the wake window heard (her name's spelling only), to grow WakeWord's table
                if (!wake && Environment.GetEnvironmentVariable("EAR_FORMS") == "1") Console.Error.WriteLine($"form n={i} {string.Join(' ', Words(t).Take(2))}");
            }
            var wav = Wav.Write(pcm);
            var local = await whisper.TranscribeAsync(wav, prompt, null, CancellationToken.None);
            var (g, _) = await groq.TranscribeAsync(wav, key, prompt, CancellationToken.None);
            if (Environment.GetEnvironmentVariable("EAR_FORMS") == "1") Console.Error.WriteLine($"name n={i} local={(WakeWord.Match(local).Woke ? 1 : 0)} groq={(g is not null && WakeWord.Match(g).Woke ? 1 : 0)} groq1={string.Join(' ', Words(g).Take(1))} local1={string.Join(' ', Words(local).Take(1))}");
            Console.WriteLine(FormattableString.Invariant($"n={i} level={level:0} cut={(seg is null ? 0 : 1)} wake={(wake ? 1 : 0)} wer_local={Wer(sentences[i - 1], local):0.00} wer_groq={(g is null ? "na" : Wer(sentences[i - 1], g).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))} cer_local={Cer(sentences[i - 1], local):0.00} cer_groq={(g is null ? "na" : Cer(sentences[i - 1], g).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture))}"));
        }
        return 0;
    }

    // record-two.ps1: each sentence once, kept twice (NN.wav as programs get the mic, NN.raw.wav without the maker's effects)
    static int Record(string dir, string file, int from)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        var sentences = File.ReadAllLines(file).Where(l => l.Trim().Length > 0).ToArray();
        TwoMics mics;
        try { mics = new TwoMics(); mics.Start(); mics.Stop(); }
        catch (Exception e) { Console.WriteLine(TwoMics.Why(e)); return 1; }
        Directory.CreateDirectory(dir);
        for (int i = from; i <= sentences.Length; i++)
        {
            Console.WriteLine($"\n[{i}/{sentences.Length}]  {sentences[i - 1]}");
            Console.Write("كبّس Enter، خود نفس، واحكي الجملة، وكبّس Enter كمان مرة: ");
            if (Console.ReadLine() is null) return 0;
            mics.Start();
            Console.ReadLine();
            var (processed, raw) = mics.Stop();
            if (Again(processed, raw) is { } why) { Console.WriteLine(why); i--; continue; }
            File.WriteAllBytes(Path.Combine(dir, $"{i:00}.wav"), Wav.Write(processed));
            File.WriteAllBytes(Path.Combine(dir, $"{i:00}.raw.wav"), Wav.Write(raw));
            Console.WriteLine("انحفظت.");
        }
        Console.WriteLine("\nالجمل خلصت. آخر شي: المايك بيضل مفتوح ثانيتين لفحص صغير، ما بينحفظ منو صوت.");
        Environment.SetEnvironmentVariable("SAHAR_MIND_HOME", dir);   // her log lines of this check stay beside the recordings
        try { MicCheck(dir); } catch (Exception e) { Console.WriteLine($"الفحص الصغير ما زبط (الرمز 0x{e.HResult:X8})، بس تسجيلاتك محفوظة."); }
        Console.WriteLine("خلصنا. التسجيلات ضلّت عاللابتوب بس.");
        return 0;
    }

    // a take that would teach nothing: no speech in it, or the name already begun when the mic opened
    static string? Again(short[] processed, short[] raw)
    {
        var (_, seg) = Capture(processed);
        if (raw.Length < EnergyVad.Rate / 2 || seg is null) return "ما سمعت حكي بهالتسجيلة. عيدها وقرّب شوي عالمايك.";
        return EnergyVad.Rms(processed.AsSpan(0, Math.Min(processed.Length, EnergyVad.Rate / 4))) > EnergyVad.MinRms ? "بلّشت قبل ما يفتح المايك. عيدها، وخود نفس بعد Enter." : null;
    }

    // At the end of his recording, by his hand: her own microphone class for two seconds. Do the untouched blocks come beside
    // the others? Numbers only, into mic.txt; the sound is not kept.
    static void MicCheck(string dir)
    {
        int blocks = 0, beside = 0, first = -1;
        double level = 0, raw = 0;
        using var mic = new Mic();
        mic.Heard += (s, r, _) =>
        {
            blocks++;
            level += EnergyVad.Rms(s);
            if (r is null) return;
            if (first < 0) first = blocks;
            if (r.Length == s.Length) { beside++; raw += EnergyVad.Rms(r); }
        };
        if (!mic.Start(null)) return;
        Thread.Sleep(2000);
        mic.Stop();
        File.WriteAllText(Path.Combine(dir, "mic.txt"), FormattableString.Invariant($"blocks={blocks} beside={beside} first={first} level={level / Math.Max(1, blocks):0.0}/{raw / Math.Max(1, beside):0.0}"));
    }

    // The app's own VAD, fed the file the way the test hook does (1600-sample chunks, then silence); the first piece it cuts.
    static (double Level, SpeechSegment? Seg) Capture(short[] pcm)
    {
        var rms = new List<double>();
        for (int at = 0; at + EnergyVad.Frame <= pcm.Length; at += EnergyVad.Frame) rms.Add(EnergyVad.Rms(pcm.AsSpan(at, EnergyVad.Frame)));
        var sorted = rms.Order().ToArray();
        double floor = sorted.Length == 0 ? 0 : sorted[(int)(sorted.Length * 0.95)] * 0.3;   // ponytail: "voiced" = above 30% of the file's loud end; a speech/noise split by eye is not worth more here
        var voiced = rms.Where(r => r >= floor && r > 0).Order().ToArray();
        double level = voiced.Length == 0 ? 0 : voiced[voiced.Length / 2];
        var vad = new EnergyVad();
        var segs = new List<SpeechSegment>();
        for (int at = 0; at < pcm.Length; at += 1600) segs.AddRange(vad.Feed(pcm.AsSpan(at, Math.Min(1600, pcm.Length - at))));
        segs.AddRange(vad.Feed(new short[(int)((ListenFor.TotalSeconds + 1) * EnergyVad.Rate)]));
        if (vad.Flush() is { } last) segs.Add(last);
        return (level, segs.FirstOrDefault());
    }

    // the project's Arabic folding, then punctuation dropped (whisper writes «سحر،» and «؟»; they are not words)
    static string[] Words(string? text) =>
        new string(ArabicFold.Fold(text).Select(c => char.IsLetterOrDigit(c) ? c : ' ').ToArray()).Split(' ', StringSplitOptions.RemoveEmptyEntries);

    // character error rate over the words joined without spaces: dialect spellings («دقايق»/«دقائق») cost a letter, not a word
    static double Cer(string reference, string? hyp) => Dist(string.Concat(Words(reference)).Select(c => c.ToString()).ToArray(), string.Concat(Words(hyp)).Select(c => c.ToString()).ToArray());

    // word-level edit distance / reference words
    static double Wer(string reference, string? hyp) => Dist(Words(reference), Words(hyp));

    static double Dist(string[] r, string[] h)
    {
        var d = new int[r.Length + 1, h.Length + 1];
        for (int i = 0; i <= r.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= h.Length; j++) d[0, j] = j;
        for (int i = 1; i <= r.Length; i++)
            for (int j = 1; j <= h.Length; j++)
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + (r[i - 1] == h[j - 1] ? 0 : 1));
        return r.Length == 0 ? 0 : (double)d[r.Length, h.Length] / r.Length;
    }
}
