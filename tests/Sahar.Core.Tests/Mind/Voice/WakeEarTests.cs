using Sahar.Core.Mind.Voice;

namespace Sahar.Core.Tests.Mind.Voice;

/// <summary>0.27 what he says while «سحر» is being checked is not lost: pieces wait their turn, and after the name his
/// words are handed on. Her own voice is never handed on as his request.</summary>
public sealed class WakeEarTests
{
    private static short[] Silence(double seconds) => new short[(int)(seconds * EnergyVad.Rate)];

    private static short[] Tone(double seconds, double amp = 4000)
    {
        var s = new short[(int)(seconds * EnergyVad.Rate)];
        for (int i = 0; i < s.Length; i++) s[i] = (short)(amp * Math.Sin(2 * Math.PI * 220 * i / EnergyVad.Rate));
        return s;
    }

    /// <summary>As the microphone gives it: 100 ms at a time.</summary>
    private static void Hear(WakeEar ear, short[] audio, bool hers = false)
    {
        for (int at = 0; at < audio.Length; at += 1600) ear.Hear(audio.AsSpan(at, Math.Min(1600, audio.Length - at)), hers);
    }

    private static double Seconds(int samples) => samples / (double)EnergyVad.Rate;
    private static IReadOnlyList<SpeechSegment> Cut(short[] audio) => new EnergyVad().Feed([.. audio, .. Silence(2)]);

    private static SpeechSegment Named(WakeEar ear)
    {
        Hear(ear, [.. Silence(0.5), .. Tone(0.6), .. Silence(1)]);
        return ear.Next()!;
    }

    [Fact]
    public void WhatHeSaysDuringTheCheck_IsHandedOn()
    {
        var ear = new WakeEar();
        var name = Named(ear);
        Hear(ear, [.. Tone(1.5), .. Silence(1)]);
        var said = Assert.Single(Cut(ear.Carry(name)));
        Assert.InRange(said.Length.TotalSeconds, 1.4, 2.2);
    }

    [Fact]
    public void HalfASentence_IsHandedOnToo()
    {
        var ear = new WakeEar();
        var name = Named(ear);
        Hear(ear, Tone(1));
        Assert.InRange(Seconds(ear.Carry(name).Length), 1, 1.4);   // and the rest comes live
    }

    [Fact]
    public void TheNameItself_IsNotHandedOn()
    {
        var ear = new WakeEar();
        var name = Named(ear);
        Assert.Empty(Cut(ear.Carry(name)));
    }

    [Fact]
    public void TheNameSaidDuringANoiseCheck_IsCheckedNext_AndItsRequestIsHandedOn()
    {
        var ear = new WakeEar();
        Named(ear);                                              // a noise
        Hear(ear, [.. Tone(0.5), .. Silence(1)]);                // «سحر»
        Hear(ear, [.. Tone(2), .. Silence(1)]);                  // his request
        Assert.Null(ear.Next());                                 // one check at a time
        ear.Done();
        var name = ear.Next()!;
        Assert.InRange(name.Length.TotalSeconds, 0.5, 1.1);
        Assert.InRange(Assert.Single(Cut(ear.Carry(name))).Length.TotalSeconds, 1.9, 2.6);
    }

    [Fact]
    public void NoNameInAny_NothingIsKept()
    {
        var ear = new WakeEar();
        Named(ear);
        Hear(ear, [.. Tone(0.5), .. Silence(1)]);
        ear.Done();
        Assert.NotNull(ear.Next());
        ear.Done();
        Assert.Null(ear.Next());
        Assert.Equal(0, ear.Kept);
        Hear(ear, Tone(1));
        Assert.Equal(0, ear.Kept);                               // nothing is being checked: nothing is kept
    }

    [Fact]
    public void ALongRoomTalk_WaitsWithALimit()
    {
        var ear = new WakeEar();
        Named(ear);
        for (int i = 0; i < 40; i++) Hear(ear, [.. Tone(0.6), .. Silence(1)]);
        Assert.True(ear.Kept <= WakeEar.MaxKept);
        Assert.Equal(WakeEar.MaxWaiting, ear.Waiting);
    }

    [Fact]
    public void HerOwnVoice_IsNeverHisRequest()
    {
        var ear = new WakeEar();
        var name = Named(ear);
        Hear(ear, [.. Tone(1.5), .. Silence(1)], hers: true);
        Assert.Empty(ear.Carry(name));
        Hear(ear, Tone(0.3));                                    // the last of her voice, still on its way from the speaker
        Assert.Empty(ear.Carry(name));
        Hear(ear, [.. Silence(0.5), .. Tone(1.2), .. Silence(1)]);   // she stopped: his words count
        Assert.InRange(Assert.Single(Cut(ear.Carry(name))).Length.TotalSeconds, 1.1, 1.8);
    }

    [Fact]
    public void HisNameCallOverHerVoice_IsStillChecked()
    {
        var ear = new WakeEar();
        Named(ear);
        Hear(ear, [.. Tone(0.5), .. Silence(1)], hers: true);
        ear.Done();
        Assert.NotNull(ear.Next());
    }

    [Fact]
    public void ABreathLongerThanThePiece_IsHandedOnWhole()
    {
        var ear = new WakeEar();
        Hear(ear, [.. Silence(0.3), .. Tone(8)]);                // cut at 6 s; he still talks
        var piece = ear.Next()!;
        Assert.True(piece.Capped);
        Assert.InRange(Seconds(ear.Carry(piece).Length), 7.9, 8.4);
    }

    [Fact]
    public void Reset_ForgetsEverything()
    {
        var ear = new WakeEar();
        var name = Named(ear);
        Hear(ear, [.. Tone(1), .. Silence(1)]);
        ear.Reset();
        Assert.Equal(0, ear.Kept);
        Assert.Equal(0, ear.Waiting);
        Assert.Empty(ear.Carry(name));
        ear.Done();
        Assert.Null(ear.Next());
    }

    /// <summary>Review, 2026-12-03: a name heard before a reset must not open her ear after it, with sound that followed no name.</summary>
    [Fact]
    public void ACheckFromBeforeAReset_IsStale_AndKeepsNothing()
    {
        var ear = new WakeEar();
        var name = Named(ear);
        Assert.False(ear.Stale);
        ear.Reset();
        Assert.True(ear.Stale);
        Hear(ear, Tone(2));
        Assert.Equal(0, ear.Kept);
        Assert.Empty(ear.Carry(name));
        ear.Done();
        Assert.False(ear.Stale);
    }

    [Fact]
    public void ASoundTooQuietToBeSpeech_ShowsAsANumber()
    {
        var ear = new WakeEar();
        Hear(ear, [.. Silence(1), .. Tone(1, amp: 200), .. Silence(1)]);   // RMS ≈ 141, below MinRms
        Assert.Null(ear.Next());
        Assert.InRange(ear.TakeLoudest(), 120, 160);
        Assert.Equal(0, ear.TakeLoudest());
    }
}
