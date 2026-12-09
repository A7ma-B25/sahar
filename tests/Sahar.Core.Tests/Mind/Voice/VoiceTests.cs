using Sahar.Core.Expressions;
using Sahar.Core.Mind.Voice;

namespace Sahar.Core.Tests.Mind.Voice;

/// <summary>0.23 Mark I-a hearing and speaking, the pure parts: the energy VAD, «سحر», sentence-by-sentence speech with the
/// 300-character cap, when she talks aloud, the learning file and his corrections, WAV, the pins, the work faces.</summary>
public sealed class VoiceTests
{
    private static short[] Silence(double seconds) => new short[(int)(seconds * EnergyVad.Rate)];

    private static short[] Tone(double seconds, double amp = 4000, double hz = 220)
    {
        var s = new short[(int)(seconds * EnergyVad.Rate)];
        for (int i = 0; i < s.Length; i++) s[i] = (short)(amp * Math.Sin(2 * Math.PI * hz * i / EnergyVad.Rate));
        return s;
    }

    private static short[] Join(params short[][] parts) => parts.SelectMany(p => p).ToArray();

    // ---- VAD ----

    [Fact]
    public void Vad_Silence_GivesNothing()
    {
        var vad = new EnergyVad();
        Assert.Empty(vad.Feed(Silence(5)));
        Assert.Null(vad.Flush());
    }

    [Fact]
    public void Vad_OneUtterance_OneSegment_WithItsLeadIn()
    {
        var vad = new EnergyVad();
        var segs = vad.Feed(Join(Silence(1), Tone(1.2), Silence(1.5)));
        var seg = Assert.Single(segs);
        Assert.False(seg.Capped);
        Assert.InRange(seg.Length.TotalSeconds, 1.2, 1.9);
    }

    [Fact]
    public void Vad_AClick_IsNotSpeech()
    {
        var vad = new EnergyVad();
        Assert.Empty(vad.Feed(Join(Silence(1), Tone(0.05, 9000), Silence(2))));
    }

    [Fact]
    public void Vad_QuietHum_BelowTheFloor_IsNotSpeech()
    {
        var vad = new EnergyVad();
        Assert.Empty(vad.Feed(Join(Tone(3, amp: 120), Silence(1))));
    }

    [Fact]
    public void Vad_TwoUtterances_TwoSegments()
    {
        var vad = new EnergyVad();
        Assert.Equal(2, vad.Feed(Join(Silence(0.5), Tone(0.8), Silence(1.2), Tone(0.6, hz: 330), Silence(1.2))).Count);
    }

    [Fact]
    public void Vad_LongSpeech_IsCappedAtItsLimit()
    {
        var vad = new EnergyVad(TimeSpan.FromSeconds(3));
        var seg = Assert.Single(vad.Feed(Join(Silence(0.3), Tone(5))));
        Assert.True(seg.Capped);
        Assert.InRange(seg.Length.TotalSeconds, 2.9, 3.1);
    }

    [Fact]
    public void Vad_Flush_EndsSpeechNow()
    {
        var vad = new EnergyVad();
        Assert.Empty(vad.Feed(Join(Silence(0.3), Tone(1))));
        Assert.True(vad.InSpeech);
        Assert.NotNull(vad.Flush());
        Assert.False(vad.InSpeech);
    }

    // ---- «سحر» ----

    [Theory]
    [InlineData("سحر", true, "")]
    [InlineData("سَحَر، افتحي كروم", true, "افتحي كروم")]
    [InlineData("يا سحر شو الطقس", true, "شو الطقس")]
    [InlineData("ياسحر", true, "")]
    [InlineData("اه سحر وقفي", true, "وقفي")]
    [InlineData("Sahar, open chrome", true, "open chrome")]
    [InlineData(" سحر.", true, "")]
    [InlineData("انا بحب السحر", false, "")]
    [InlineData("سحرني هالفيلم", false, "")]
    [InlineData("قلتلك امبارح انو سحر بدها", false, "")]
    [InlineData("ستحار شو الطقس اليوم", true, "شو الطقس اليوم")]
    [InlineData("استحار حطي مؤقت", true, "حطي مؤقت")]
    [InlineData("تحار شغلي الموسيقى", true, "شغلي الموسيقى")]
    [InlineData("سحارو وقفي المؤقت", true, "وقفي المؤقت")]
    [InlineData("سحوره احكيلي شي", true, "احكيلي شي")]
    [InlineData("يا ستحار كيفك", true, "كيفك")]
    [InlineData("ستحاركيفك", true, "كيفك")]
    [InlineData("استحارشوا", true, "شوا")]
    [InlineData("ستحارك", false, "")]
    [InlineData("بتحار شو بدك", false, "")]
    [InlineData("ما تحار بشي", false, "")]
    [InlineData("حضرت سحوره", false, "")]
    [InlineData("تحارب الجيوش", false, "")]
    [InlineData("سحور رمضان طيب", false, "")]
    [InlineData("احتار شو اعمل", false, "")]
    [InlineData("انا بحب هاد ستحار", false, "")]
    [InlineData("", false, "")]
    public void Wake_HerNameAtTheStart(string heard, bool woke, string rest)
    {
        var hit = WakeWord.Match(heard);
        Assert.Equal(woke, hit.Woke);
        Assert.Equal(rest, hit.Rest);
    }

    // ---- speaking: sentence by sentence, 300 characters, then «الباقي مكتوب» ----

    [Fact]
    public void Speech_SentenceBySentence_AsTheWordsArrive()
    {
        var f = new SentenceFeed();
        Assert.Empty(f.Partial("فتحتلك"));
        Assert.Empty(f.Partial("فتحتلك البحث."));              // a full stop at the very end may still be «3.5»
        Assert.Equal(["فتحتلك البحث."], f.Partial("فتحتلك البحث. شو"));
        Assert.Empty(f.Partial("فتحتلك البحث. شو كمان"));
        Assert.Equal(["شو كمان بدك؟"], f.Final("فتحتلك البحث. شو كمان بدك؟"));
        Assert.Empty(f.Final("فتحتلك البحث. شو كمان بدك؟"));
    }

    [Fact]
    public void Speech_CappedAt300_ThenTheRestIsWritten()
    {
        var sentence = new string('ب', 90) + ".";
        var text = string.Join(" ", Enumerable.Repeat(sentence, 6));
        var f = new SentenceFeed();
        var said = f.Final(text);
        Assert.Equal(SentenceFeed.RestWritten, said[^1]);
        Assert.True(said.Take(said.Count - 1).Sum(s => s.Length) <= SentenceFeed.Cap);
        Assert.True(f.Capped);
        Assert.Empty(f.Final(text + " وكمان."));
    }

    [Fact]
    public void Speech_ALongFirstSentence_IsCutAtAWord()
    {
        var text = string.Join(" ", Enumerable.Repeat("كلمة", 100)) + ".";
        var said = new SentenceFeed().Final(text);
        Assert.Equal(2, said.Count);
        Assert.EndsWith("…", said[0]);
        Assert.True(said[0].Length <= SentenceFeed.Cap + 1);
        Assert.Equal(SentenceFeed.RestWritten, said[1]);
    }

    [Fact]
    public void Speech_ATruthfulFinalLine_ReplacesNothingAlreadySaid()
    {
        var f = new SentenceFeed();
        Assert.Equal(["تمام."], f.Partial("تمام. رح"));
        Assert.Empty(f.Final("ما وافقت، تمام."));   // a different line: what was said stays, nothing more

        var g = new SentenceFeed();
        Assert.Equal(["ما وافقت، تمام."], g.Final("ما وافقت، تمام."));   // nothing said yet: the final line
    }

    [Theory]
    [InlineData("فتحتلك البحث 🔎", "فتحتلك البحث")]
    [InlineData("**مهم** جداً", "مهم جداً")]
    [InlineData("شوف https://example.com/a?b=1 هون", "شوف الرابط مكتوب هون")]
    [InlineData("هيك:\n```\ncode\n```\nخلص", "هيك: خلص")]
    [InlineData("💜✨", "")]
    public void Speech_CleanedForTheEar(string text, string spoken) => Assert.Equal(spoken, SentenceFeed.ForEar(text));

    [Fact]
    public void VoiceFollowsVoice()
    {
        Assert.True(VoiceRoute.ReplyAloud(heardByVoice: true));
        Assert.False(VoiceRoute.ReplyAloud(heardByVoice: false));
        Assert.True(VoiceRoute.OwnLineAloud(false, false, false, false, false, false));
        Assert.False(VoiceRoute.OwnLineAloud(hushed: true, false, false, false, false, false));
        Assert.False(VoiceRoute.OwnLineAloud(false, fullscreen: true, false, false, false, false));
        Assert.False(VoiceRoute.OwnLineAloud(false, false, videoPlaying: true, false, false, false));
        Assert.False(VoiceRoute.OwnLineAloud(false, false, false, cameraMic: true, false, false));
        Assert.False(VoiceRoute.OwnLineAloud(false, false, false, false, quietHours: true, false));
        Assert.False(VoiceRoute.OwnLineAloud(false, false, false, false, false, adhan: true));
    }

    // ---- the learning file ----

    [Fact]
    public void Lexicon_LearnsHisWords_NamesAndCorrections_ForThePrompt()
    {
        var lex = new VoiceLexicon();
        lex.LearnTranscript("افتحي كروم وابحثي عن اللابتوبات");
        lex.LearnTranscript("افتحي كروم يا ستي");
        lex.AddName("غيث");
        Assert.Equal(1, lex.LearnCorrection("افتحي كروز", "افتحي كروم"));
        var prompt = lex.Prompt();
        Assert.StartsWith("سحر، غيث، كروم", prompt);
        Assert.Contains("افتحي", prompt);
        Assert.DoesNotContain("، يا،", prompt);   // small common words are not his vocabulary
        Assert.Equal("افتحي كروم", lex.Fix("افتحي كروز"));
    }

    [Fact]
    public void Lexicon_PromptIsBounded()
    {
        var lex = new VoiceLexicon();
        for (int i = 0; i < 500; i++) lex.LearnTranscript("كلمه" + i.ToString(System.Globalization.CultureInfo.InvariantCulture).Replace("0", "ا").Replace("1", "ب").Replace("2", "ت").Replace("3", "ث").Replace("4", "ج").Replace("5", "ح").Replace("6", "خ").Replace("7", "د").Replace("8", "ذ").Replace("9", "ر"));
        Assert.True(lex.Prompt().Length <= VoiceLexicon.PromptMax);
    }

    [Fact]
    public void Lexicon_SurvivesItsFile_AndGarbage()
    {
        var lex = new VoiceLexicon();
        lex.LearnTranscript("مرحبا سحر كيفك");
        lex.AddName("عمار");
        var back = VoiceLexicon.Parse(lex.Serialize());
        Assert.Equal(lex.Prompt(), back.Prompt());
        Assert.Equal("سحر", VoiceLexicon.Parse("{not json").Prompt());
        Assert.Equal("سحر", VoiceLexicon.Parse("""{"words":{"":5,"x":-3},"names":[""],"corrections":[{"heard":"","meant":"a","count":1}]}""").Prompt());
    }

    [Theory]
    [InlineData("افتحي كروز", "افتحي كروم", 30, true)]
    [InlineData("افتحي كروز", "افتحي كروم", 200, false)]
    [InlineData("افتحي كروم", "افتحي كروم", 10, false)]
    [InlineData("افتحي كروم", "شو الطقس اليوم بحلب", 10, false)]
    public void Corrections_OnlyALineSetRight_Soon(string heard, string typed, int seconds, bool yes) =>
        Assert.Equal(yes, Corrections.IsCorrection(heard, typed, TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Corrections_WordSwapsOnly()
    {
        Assert.Equal([("كروز", "كروم")], Corrections.Diff("افتحي كروز هلق", "افتحي كروم هلق"));
        Assert.Empty(Corrections.Diff("a b c d e", "v w x y z"));
    }

    // ---- WAV ----

    [Fact]
    public void Wav_RoundTrip_AndResample()
    {
        var tone = Tone(0.5);
        var wav = Wav.Write(tone);
        var info = Wav.Read(wav)!;
        Assert.Equal((16000, 1, 16), (info.Rate, info.Channels, info.Bits));
        Assert.Equal(0.5, info.Duration.TotalSeconds, 3);
        Assert.Equal(tone, Wav.Mono16k(wav));

        var stereo48 = new byte[44 + 48000 * 4];
        Wav.Write(new short[1]).AsSpan(0, 44).CopyTo(stereo48);
        System.Buffers.Binary.BinaryPrimitives.WriteInt16LittleEndian(stereo48.AsSpan(22), 2);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(stereo48.AsSpan(24), 48000);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(stereo48.AsSpan(40), 48000 * 4);
        Assert.Equal(16000, Wav.Mono16k(stereo48)!.Length);
        Assert.Null(Wav.Read("not a wav file at all"u8));
    }

    // ---- pins ----

    [Fact]
    public void Pins_EveryFileIsPinned()
    {
        var p = WhisperPins.Load();
        Assert.Equal("v1.9.2", p.WhisperCpp.Version);
        Assert.StartsWith("https://github.com/ggml-org/whisper.cpp/releases/download/v1.9.2/", p.WhisperCpp.Base);
        Assert.Matches("^[0-9a-f]{64}$", p.WhisperCpp.Asset.Sha256);
        foreach (var m in p.WhisperModels)
        {
            Assert.Matches("^[0-9a-f]{64}$", m.Sha256);
            Assert.Matches("^[0-9a-f]{40}$", m.Commit);
            Assert.True(m.Bytes > 0);
        }
        Assert.Equal("https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-small-q5_1.bin", WhisperPins.Url(p.Model).AbsoluteUri);
        Assert.True(p.Keeps("whisper-server.exe"));
        Assert.True(p.Keeps("ggml-cpu-haswell.dll"));
        Assert.False(p.Keeps("whisper-talk-llama.exe"));
        Assert.False(p.Keeps("SDL2.dll"));
    }

    [Fact]
    public void Pins_TheLargerEar_IsPinned_AndNeverTheDefault()
    {
        var p = WhisperPins.Load();
        var large = p.Large;
        Assert.NotNull(large);
        Assert.Equal((574_041_195L, "394221709cd5ad1f40c46e6031ca61bce88931e6e088c188294c6d5a55ffa7e2"), (large!.Bytes, large.Sha256));
        Assert.Equal("https://huggingface.co/ggerganov/whisper.cpp/resolve/5359861c739e955e79d9a303bcbc70fb988958b1/ggml-large-v3-turbo-q5_0.bin",
            WhisperPins.Url(large).AbsoluteUri);
        Assert.Equal("whisper-small-q5_1", p.Model.Id);   // he downloads the larger one himself; the small one stays the default
    }

    [Theory]
    [InlineData("ggml-large-v3-turbo-q5_0.bin", 574_041_195L, true)]
    [InlineData("ggml-large-v3-turbo-q5_0 (1).bin", 574_041_195L, true)]       // the browser's second copy
    [InlineData("GGML-LARGE-V3-TURBO-Q5_0.BIN", 574_041_195L, true)]
    [InlineData("ggml-large-v3-turbo-q5_0.bin", 574_041_194L, false)]          // unfinished or another file
    [InlineData("ggml-large-v3-turbo-q5_0.bin.crdownload", 574_041_195L, false)]
    [InlineData("ggml-large-v3-turbo-q5_0.bin.part", 574_041_195L, false)]
    [InlineData("ggml-large-v3-turbo.bin", 574_041_195L, false)]
    [InlineData("ggml-small-q5_1.bin", 574_041_195L, false)]
    public void TheLargerEar_IsFound_ByItsNameAndExactSize(string name, long size, bool found) =>
        Assert.Equal(found, EarFinder.Match(name, size, WhisperPins.Load().Large!));

    private static readonly WhisperModelPin Fake = new("whisper-large-v3-turbo-q5_0", "r", new string('0', 40), "ggml-large-v3-turbo-q5_0.bin", 5,
        Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData("hello"u8)));

    private static (string downloads, string ear) TwoDirs()
    {
        var root = Path.Combine(Path.GetTempPath(), "sahar-ear-" + Guid.NewGuid().ToString("N"));
        var d = Directory.CreateDirectory(Path.Combine(root, "dl")).FullName;
        return (d, Path.Combine(root, "ear"));
    }

    private static string? Sha(string f, ref int calls) { calls++; return Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(f))); }

    [Fact]
    public void TheLargerEar_HisGoodDownload_IsMovedIn_AndCheckedOnce()
    {
        var (dl, ear) = TwoDirs();
        File.WriteAllText(Path.Combine(dl, "ggml-large-v3-turbo-q5_0 (1).bin"), "hello");
        int calls = 0;
        var path = EarFinder.Resolve([dl], ear, Fake, f => Sha(f, ref calls));
        Assert.Equal(Path.Combine(ear, "ggml-large-v3-turbo-q5_0.bin"), path);
        Assert.False(File.Exists(Path.Combine(dl, "ggml-large-v3-turbo-q5_0 (1).bin")));
        Assert.Equal(path, EarFinder.Resolve([dl], ear, Fake, f => Sha(f, ref calls)));
        Assert.Equal(1, calls);   // the checked copy is not hashed again
    }

    [Fact]
    public void TheLargerEar_ABadFile_IsKept_NotUsed_AndNotHashedAgain()
    {
        var (dl, ear) = TwoDirs();
        File.WriteAllText(Path.Combine(dl, "ggml-large-v3-turbo-q5_0.bin"), "HELLO");
        int calls = 0;
        Assert.Null(EarFinder.Resolve([dl], ear, Fake, f => Sha(f, ref calls)));
        Assert.Null(EarFinder.Resolve([dl], ear, Fake, f => Sha(f, ref calls)));
        Assert.Equal(1, calls);
        Assert.True(File.Exists(Path.Combine(dl, "ggml-large-v3-turbo-q5_0.bin")));   // his file, never deleted
    }

    [Fact]
    public void TheLargerEar_NoneThere_OrStillOpen_IsNull()
    {
        var (dl, ear) = TwoDirs();
        int calls = 0;
        Assert.Null(EarFinder.Resolve([dl, Path.Combine(dl, "missing")], ear, Fake, f => Sha(f, ref calls)));
        File.WriteAllText(Path.Combine(dl, "ggml-large-v3-turbo-q5_0.bin"), "hello");
        Assert.Null(EarFinder.Resolve([dl], ear, Fake, _ => null));   // unreadable now: tried again later
        Assert.NotNull(EarFinder.Resolve([dl], ear, Fake, f => Sha(f, ref calls)));
    }

    // ---- her visible mind ----

    [Fact]
    public void WorkFaces_FollowTheTurn()
    {
        var t0 = DateTimeOffset.Parse("2026-11-30T10:00:00Z");
        var w = new WorkFlow();
        Assert.Equal(WorkState.Thinking, w.Start(t0));
        Assert.Equal(WorkState.Searching, w.Call("web.search"));
        Assert.Equal(WorkState.Thinking, w.Ran(ok: true, readOnly: false, declined: false));
        Assert.Null(w.Tick(t0.AddSeconds(5)));
        Assert.Equal(WorkState.Long, w.Tick(t0.AddSeconds(20)));
        Assert.Equal(WorkState.Done, w.End());

        w.Start(t0);
        Assert.Equal(WorkState.Asking, w.Ask());
        w.Ran(ok: false, readOnly: false, declined: true);
        Assert.Equal(WorkState.Stopped, w.End());

        w.Start(t0);
        Assert.Equal(WorkState.Reading, w.Call("file.find"));
        w.Ran(ok: true, readOnly: true, declined: false);
        Assert.Null(w.End());   // words only: her own face back

        w.Start(t0);
        Assert.Equal(WorkState.Running, w.Call("mcp.fake.echo"));
        Assert.Equal(WorkState.Stopped, w.End(cancelled: true));
    }
}

/// <summary>0.23 the kept recordings (encrypted, no expiry) and «امسح التسجيلات» (audio only; the learning stays).</summary>
public sealed class VoiceStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "sahar-voice-" + Guid.NewGuid().ToString("N"));

    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } }

    [Fact]
    public void Recordings_AreEncrypted_Counted_AndClearedWithoutTheLearning()
    {
        var box = new Sahar.Core.Mind.Memory.SecretBox(_dir, new Sahar.Core.Mind.Memory.TestKeyWrap());
        var store = new VoiceStore(box);
        var wav = Wav.Write(new short[16000]);
        var at = DateTimeOffset.Parse("2026-11-30T10:00:00Z");
        store.Save(wav, at);
        store.Save(wav, at.AddSeconds(1));
        var lex = new VoiceLexicon();
        lex.LearnTranscript("افتحي كروم");
        store.SaveLexicon(lex);

        Assert.Equal(2, store.Recordings().Count);
        Assert.True(store.Bytes() >= 2 * wav.Length);
        foreach (var f in Directory.EnumerateFiles(_dir, "rec-*"))
            Assert.False(File.ReadAllBytes(f).AsSpan().IndexOf("RIFF"u8) >= 0, "a recording is on disk in the clear");

        Assert.Equal(2, store.ClearRecordings());
        Assert.Empty(store.Recordings());
        Assert.Equal(0, store.Bytes());
        Assert.Contains("كروم", store.Lexicon().Prompt());   // the learning stays
    }
}

/// <summary>0.23: the UI stage's speech files (espeak-ng Arabic, 16 kHz) cut as a live microphone would be: «سحر», a pause,
/// then his request — two pieces; a request alone — one.</summary>
public sealed class VoiceFixtureTests
{
    private static short[] Load(string name) =>
        Wav.Mono16k(File.ReadAllBytes(Path.Combine(Sahar.Core.Tests.Mind.Hands.HandsTests.Repo(), "tests", "ui", "fixtures", name)))!;

    [Fact]
    public void TheWakeFile_IsTwoPieces_HerNameThenTheRequest()
    {
        var vad = new EnergyVad();
        var segs = vad.Feed(Load("voice-wake.wav")).Concat(vad.Feed(new short[EnergyVad.Rate * 2])).ToList();
        Assert.Equal(2, segs.Count);
        Assert.True(segs[0].Length < segs[1].Length, $"{segs[0].Length} / {segs[1].Length}");
        Assert.True(segs[0].Length < EarWindow);
    }

    [Fact]
    public void TheNamelessFile_IsOnePiece()
    {
        var vad = new EnergyVad();
        Assert.Single(vad.Feed(Load("voice-noname.wav")).Concat(vad.Feed(new short[EnergyVad.Rate * 2])));
    }

    private static readonly TimeSpan EarWindow = TimeSpan.FromSeconds(2.5);
}
