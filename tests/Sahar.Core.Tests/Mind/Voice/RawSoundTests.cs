using Sahar.Core.Mind.Voice;

namespace Sahar.Core.Tests.Mind.Voice;

/// <summary>His laptop's microphone runs the maker's noise suppression before any program hears it. It opens late after a
/// silence and swallows the «س» of «سحر» (2026-12-24: 9 of his 20 recordings; her name heard in 6 of 10 with it, in none
/// to one of 9 without). The filtered sound still decides when he speaks; what her ear understands is the untouched one.</summary>
public sealed class RawSoundTests
{
    private static short[] Silence(double seconds) => new short[(int)(seconds * EnergyVad.Rate)];

    private static short[] Tone(double seconds, double amp = 4000, double hz = 220) =>
        [.. Enumerable.Range(0, (int)(seconds * EnergyVad.Rate)).Select(i => (short)(amp * Math.Sin(2 * Math.PI * hz * i / EnergyVad.Rate)))];

    /// <summary>«سحر» with its first letter: 100 ms of high hiss, then the voice. The filter leaves silence for the hiss.</summary>
    private static (short[] Filtered, short[] Raw) Name(double after = 1)
    {
        short[] s = Tone(0.1, 500, 5500), voice = Tone(0.6);
        return ([.. Silence(0.5), .. Silence(0.1), .. voice, .. Silence(after)], [.. Tone(0.5, 40, 100), .. s, .. voice, .. Tone(after, 40, 100)]);
    }

    /// <summary>How much of the sound changes sign from sample to sample: a hiss does, a voice and a hum do not.</summary>
    private static bool Hiss(ReadOnlySpan<short> sound)
    {
        for (int at = 0; at + 800 <= sound.Length; at += 400)
        {
            var part = sound.Slice(at, 800);
            int turns = 0;
            for (int i = 1; i < part.Length; i++) if ((part[i] ^ part[i - 1]) < 0) turns++;
            if (turns > 300 && EnergyVad.Rms(part) > 200) return true;
        }
        return false;
    }

    private static void Hear(WakeEar ear, short[] samples, short[] raw, bool hers = false, bool played = false)
    {
        for (int at = 0; at < samples.Length; at += 1600)
        {
            int n = Math.Min(1600, samples.Length - at);
            ear.Hear(samples.AsSpan(at, n), hers, raw.AsSpan(at, n), played);
        }
    }

    [Fact]
    public void TheFirstLetterTheFilterSwallowed_ReachesHerEar()
    {
        var (filtered, raw) = Name();
        var ear = new WakeEar();
        Hear(ear, filtered, raw);
        var piece = ear.Next()!;
        Assert.False(Hiss(piece.Samples));                       // what every program gets
        Assert.True(Hiss(piece.Heard));                          // what her ear understands
        Assert.Equal(piece.Samples.Length, piece.Heard.Length);
    }

    /// <summary>His recording of 24/12: in 7 sentences of 20 the filter opened 0.2 to 1.4 s after he began, and «سحر» was gone before
    /// the piece started. Her ear goes back over the untouched sound to his first word.</summary>
    [Fact]
    public void TheFilterOpenedLate_HerEarGoesBackToHisFirstWord()
    {
        var ear = new WakeEar();
        Hear(ear, [.. Silence(2), .. Tone(0.6), .. Silence(1)], [.. Tone(1, 40, 300), .. Tone(1.6), .. Tone(1, 40, 300)]);
        var piece = ear.Next()!;
        double back = (piece.Heard.Length - piece.Samples.Length) / (double)EnergyVad.Rate;
        Assert.InRange(back, 0.8, 1.0);                          // the piece starts at 1.7 s, he at 1.0 s, and 200 ms before that
    }

    [Theory]
    [InlineData(3000, 1000)]   // a fan that never stops is not his first word
    [InlineData(40, 1000)]     // a quiet room
    public void NothingToGoBackTo_ThePieceIsAsLongAsEver(double amp, double hz)
    {
        var vad = new EnergyVad();
        var piece = Assert.Single(vad.Feed([.. Silence(3), .. Tone(0.6), .. Silence(1)], [.. Tone(3, amp, hz), .. Tone(0.6), .. Tone(1, amp, hz)]));
        Assert.Equal(piece.Samples.Length, piece.Heard.Length);
    }

    /// <summary>Words with 100 ms between them, as a voice in the untouched sound.</summary>
    private static short[] Talk(int words) => [.. Enumerable.Range(0, words).SelectMany(_ => (short[])[.. Tone(0.3), .. Tone(0.1, 40, 300)])];

    /// <summary>Review of 0.42.0: a television across the room. The filter keeps it out, the untouched sound has it, and two seconds of it
    /// went before his words, so her name was past the end of what is checked.</summary>
    [Fact]
    public void TalkThatWasThereAllAlong_IsNotHisFirstWord()
    {
        var piece = Assert.Single(new EnergyVad().Feed([.. Silence(3.2), .. Tone(0.6), .. Silence(1)], [.. Talk(8), .. Tone(0.6), .. Tone(1, 40, 300)]));
        Assert.Equal(piece.Samples.Length, piece.Heard.Length);
    }

    /// <summary>The microphone has just opened (his key) and he speaks at once: there is no silence before him to find, and he is there.</summary>
    [Fact]
    public void HeSpeaksAsTheMicrophoneOpens_HisFirstWordIsThere()
    {
        var piece = Assert.Single(new EnergyVad().Feed([.. Silence(1), .. Tone(0.6), .. Silence(1)], [.. Tone(0.2, 40, 300), .. Talk(2), .. Tone(0.6), .. Tone(1, 40, 300)]));
        Assert.InRange((piece.Heard.Length - piece.Samples.Length) / (double)EnergyVad.Rate, 0.6, 0.8);
    }

    /// <summary>What is checked for her name is 2.5 s from where the filter opened, and all that was put before it.</summary>
    [Fact]
    public void TheCheckForHerName_GrowsByWhatCameBefore()
    {
        var ear = new WakeEar();
        Hear(ear, [.. Silence(2), .. Tone(4), .. Silence(1)], [.. Tone(1, 40, 300), .. Tone(5), .. Tone(1, 40, 300)]);
        var piece = ear.Next()!;
        Assert.True(piece.Before > EnergyVad.Rate * 0.8);
        Assert.Equal(piece.Heard[..(piece.Before + EnergyVad.Rate * 5 / 2)], piece.Head(TimeSpan.FromSeconds(2.5)));
        Assert.Equal(piece.Heard, piece.Head(TimeSpan.FromSeconds(9)));
    }

    /// <summary>A breath cut at its length limit goes on in the next piece: nothing of it is heard twice.</summary>
    [Fact]
    public void AfterACutPiece_NothingComesTwice()
    {
        var vad = new EnergyVad(TimeSpan.FromSeconds(2));
        var pieces = vad.Feed([.. Silence(1), .. Tone(3.5), .. Silence(1)], [.. Tone(1, 40, 300), .. Tone(3.5), .. Tone(1, 40, 300)]);
        Assert.Equal(2, pieces.Count);
        Assert.Equal(pieces[1].Samples.Length, pieces[1].Heard.Length);
    }

    /// <summary>The untouched sound carries the desk's and the fan's rumble, louder than a far voice: her ear does not need it.</summary>
    [Fact]
    public void TheRumbleUnderHisVoice_IsTakenOut()
    {
        var vad = new EnergyVad();
        var piece = Assert.Single(vad.Feed([.. Silence(1), .. Tone(0.6), .. Silence(1)], [.. Tone(1, 1500, 50), .. Tone(0.6, 4000, 600), .. Tone(1, 1500, 50)]));
        Assert.True(EnergyVad.Rms(piece.Heard.AsSpan(1600, 1600)) < 120, $"{EnergyVad.Rms(piece.Heard.AsSpan(1600, 1600)):0}");
        Assert.True(piece.Heard.Max() > 3500);                   // his voice stays
    }

    [Fact]
    public void TheFilteredSound_StillDecidesWhenHeSpeaks()
    {
        var vad = new EnergyVad();                               // a loud fan the filter removes: no piece
        Assert.Empty(vad.Feed(Silence(3), Tone(3, 3000, 120)));
        Assert.False(vad.InSpeech);
    }

    [Fact]
    public void HisRequestAfterHerName_IsHandedOnUntouchedToo()
    {
        var (filtered, raw) = Name();
        var ear = new WakeEar();
        Hear(ear, filtered, raw);
        var name = ear.Next()!;
        var (more, moreRaw) = Name();
        Hear(ear, more, moreRaw);
        Assert.Equal(ear.Carry(name).Length, ear.CarryRaw(name).Length);
        Assert.False(Hiss(ear.Carry(name)));
        Assert.True(Hiss(ear.CarryRaw(name)));
    }

    [Fact]
    public void ABreathLongerThanThePiece_ComesUntouchedWhole()
    {
        var ear = new WakeEar();
        Hear(ear, [.. Silence(0.4), .. Tone(8)], [.. Silence(0.3), .. Tone(0.1, 500, 5500), .. Tone(8)]);
        var piece = ear.Next()!;
        Assert.True(piece.Capped);
        Assert.Equal(ear.Carry(piece).Length, ear.CarryRaw(piece).Length);
        Assert.True(Hiss(ear.CarryRaw(piece)));
    }

    /// <summary>Review of 0.42.0: a request in one breath longer than a piece, and the filter opened late. The two sounds were
    /// handed on with two lengths, so the untouched one was thrown away, and the start of the request with it.</summary>
    [Theory]
    [InlineData(1.0)]
    [InlineData(1.8)]
    public void ALongBreathTheFilterOpenedLateOn_IsHandedOnFromHisFirstWord(double late)
    {
        var ear = new WakeEar();
        Hear(ear, [.. Silence(3), .. Tone(8)], [.. Tone(3 - late, 40, 300), .. Tone(8 + late)]);
        var piece = ear.Next()!;
        Assert.True(piece.Capped);
        Assert.True(piece.Heard.Length > piece.Samples.Length + EnergyVad.Rate / 2);
        short[] carry = ear.Carry(piece), raw = ear.CarryRaw(piece);
        Assert.Equal(raw.Length, carry.Length);
        var heard = Assert.Single(new EnergyVad().Feed([.. carry, .. Silence(1)], [.. raw, .. Tone(1, 40, 300)])).Heard;
        Assert.InRange(heard.Length / (double)EnergyVad.Rate, late + 8.2, late + 8.6);   // his voice, and a little around it
    }

    /// <summary>Review of 0.42.0: a video from the laptop's own speakers is in the untouched sound only, and reached the understanding with
    /// his request. Her name is found in that one all the same (measured with a video: 11 of 20, and 3 in the filtered one).</summary>
    [Theory]
    [InlineData(1)]     // «سحر» and his request in one breath
    [InlineData(8)]     // and longer than a piece
    public void WhileTheSpeakersPlay_HerNameIsFromTheUntouchedSound_AndHisWordsFromTheFilteredOne(double seconds)
    {
        var ear = new WakeEar();
        short[] voice = Tone(seconds), video = Tone(seconds + 2, 1500, 5500);
        Hear(ear, [.. Silence(1), .. voice, .. Silence(1)], [.. video.Zip((short[])[.. Tone(1, 40, 300), .. voice, .. Tone(1, 40, 300)], (a, b) => (short)(a + b))], played: true);
        var piece = ear.Next()!;
        Hear(ear, Silence(0.5), Tone(0.5, 1500, 5500), played: true);   // while it is checked
        Assert.True(piece.Played);
        Assert.True(Hiss(piece.Head(TimeSpan.FromSeconds(2.5))));
        Assert.False(Hiss(piece.Said));
        Assert.Equal(ear.Carry(piece), ear.CarryRaw(piece));
        Assert.False(Hiss(ear.CarryRaw(piece)));
    }

    /// <summary>«سحر» and his request in one breath, then more while it is checked: the piece and what is handed on hold all of it.</summary>
    [Fact]
    public void WhileTheSpeakersPlay_OneBreathAndWhatFollows_AreBothThere()
    {
        var ear = new WakeEar();
        Hear(ear, [.. Silence(1), .. Tone(2), .. Silence(1)], Tone(4, 1500, 5500), played: true);
        var piece = ear.Next()!;
        Hear(ear, [.. Tone(1.5), .. Silence(1)], Tone(2.5, 1500, 5500), played: true);
        var more = Assert.Single(new EnergyVad().Feed(ear.Carry(piece), ear.CarryRaw(piece)));
        Assert.InRange(piece.Said.Length / (double)EnergyVad.Rate, 2, 2.6);
        Assert.InRange(more.Said.Length / (double)EnergyVad.Rate, 1.5, 2.1);
    }

    /// <summary>The video ended a moment before he spoke, or never was: nothing changes for him.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void TheSpeakersAreSilentWhenHeSpeaks_HisWordsAreUntouched(bool before)
    {
        var (filtered, raw) = Name();
        var ear = new WakeEar();
        Hear(ear, Silence(1), Tone(1, 1500, 5500), played: before);
        Hear(ear, Silence(1), Tone(1, 40, 300));
        Hear(ear, filtered, raw);
        var piece = ear.Next()!;
        Assert.False(piece.Played);
        Assert.True(Hiss(piece.Said));
    }

    [Fact]
    public void AMicrophoneWithoutARawWay_IsHeardAsBefore()
    {
        var vad = new EnergyVad();
        var piece = Assert.Single(vad.Feed([.. Silence(0.5), .. Tone(0.6), .. Silence(1)]));
        Assert.Equal(piece.Samples, piece.Heard);
    }

    // ---- the two streams side by side ----

    private static short[] Count(int from, int n) => [.. Enumerable.Range(from, n).Select(i => (short)(i % 30000))];

    [Fact]
    public void Beside_GivesTheSameMoment_BlockAfterBlock()
    {
        var side = new RawSound();
        Assert.Null(side.Beside(1600));                          // nothing yet: the filtered sound is used
        side.Add(Count(0, 1600 + RawSound.Lead));
        Assert.Equal(Count(0, 1600), side.Beside(1600));
        side.Add(Count(1600 + RawSound.Lead, 1600));
        Assert.Equal(Count(1600, 1600), side.Beside(1600));
    }

    /// <summary>A microphone may open its raw way and give nothing but zeros: she must go on hearing the filtered sound.</summary>
    [Fact]
    public void Beside_ADeadRawWay_IsNoSound()
    {
        var side = new RawSound();
        side.Add(new short[1600 + RawSound.Lead]);
        Assert.Null(side.Beside(1600));
        side.Add(Count(500, 1600));                              // it woke up: from here on it counts
        Assert.NotNull(side.Beside(1600));
    }

    [Fact]
    public void WhileTheSpeakersPlay_AndHalfASecondAfter_ItIsSaid()
    {
        var side = new RawSound();
        side.Add(Count(0, 1600 + RawSound.Lead));
        Assert.False(side.Played);
        for (int i = 0; i <= 5; i++)
        {
            Assert.Equal(Count(i * 1600, 1600), side.Beside(1600, playing: i == 0));   // her name is still looked for in it
            Assert.Equal(i < 5, side.Played);
            side.Add(Count((i + 1) * 1600 + RawSound.Lead, 1600));
        }
    }

    [Fact]
    public void Beside_StartsAtTheNewestMoment_WhenRawOpenedFirst()
    {
        var side = new RawSound();
        side.Add(Count(0, 9000));
        Assert.Equal(Count(9000 - 1600 - RawSound.Lead, 1600), side.Beside(1600));
    }

    [Fact]
    public void Beside_AfterABreak_FindsItsPlaceAgain()
    {
        var side = new RawSound();
        side.Add(Count(0, 1600 + RawSound.Lead));
        side.Beside(1600);
        Assert.Null(side.Beside(1600));                          // the raw stream stopped for a moment: the filtered sound
        side.Add(Count(5000, 1600 + RawSound.Lead));
        Assert.Equal(Count(5000, 1600), side.Beside(1600));
        side.Add(Count(9000, RawSound.Most + 3200));             // the other one stopped: old sound is not handed on
        Assert.Equal(Count(9000 + RawSound.Most + 1600 - RawSound.Lead, 1600), side.Beside(1600));
    }
}
