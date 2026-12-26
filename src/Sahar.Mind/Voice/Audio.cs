using System.Runtime.InteropServices;
using Sahar.Core.Mind.Voice;

namespace Sahar.Mind.Voice;

/// <summary>
/// 0.23 her microphone: winmm waveIn at 16 kHz mono PCM16 (Windows converts from the device's own format), 100 ms
/// buffers, read on its own thread and handed to <see cref="Heard"/>. Opened only while she listens (always, with the
/// wake word on; only while the hotkey listens otherwise). The audio stays in memory; nothing here writes or logs it.
/// Beside each block comes the same moment without the maker's effects (<see cref="RawMic"/>), when the microphone has it.
/// </summary>
internal sealed unsafe partial class Mic : IDisposable
{
    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEFORMATEX { public ushort Tag, Channels; public uint Rate, BytesPerSec; public ushort Align, Bits, Extra; }

    [StructLayout(LayoutKind.Sequential)]
    private struct WAVEHDR { public nint Data; public uint BufferLength, BytesRecorded; public nint User; public uint Flags, Loops; public nint Next, Reserved; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WAVEINCAPSW { public ushort Mid, Pid; public uint DriverVersion; public fixed char Name[32]; public uint Formats; public ushort Channels, Reserved; }

    [LibraryImport("winmm.dll")] private static partial uint waveInGetNumDevs();
    [LibraryImport("winmm.dll", EntryPoint = "waveInGetDevCapsW")] private static partial uint waveInGetDevCaps(nuint id, WAVEINCAPSW* caps, uint size);
    [LibraryImport("winmm.dll")] private static partial uint waveInOpen(nint* h, uint device, WAVEFORMATEX* format, nint callback, nint instance, uint flags);
    [LibraryImport("winmm.dll")] private static partial uint waveInPrepareHeader(nint h, WAVEHDR* hdr, uint size);
    [LibraryImport("winmm.dll")] private static partial uint waveInUnprepareHeader(nint h, WAVEHDR* hdr, uint size);
    [LibraryImport("winmm.dll")] private static partial uint waveInAddBuffer(nint h, WAVEHDR* hdr, uint size);
    [LibraryImport("winmm.dll")] private static partial uint waveInStart(nint h);
    [LibraryImport("winmm.dll")] private static partial uint waveInReset(nint h);
    [LibraryImport("winmm.dll")] private static partial uint waveInClose(nint h);
    [LibraryImport("kernel32.dll", EntryPoint = "CreateEventW")] private static partial nint CreateEvent(nint sa, int manual, int initial, nint name);
    [LibraryImport("kernel32.dll")] private static partial uint WaitForSingleObject(nint h, uint ms);
    [LibraryImport("kernel32.dll")] private static partial int CloseHandle(nint h);

    private const uint WAVE_MAPPER = 0xFFFFFFFF, CALLBACK_EVENT = 0x50000, WHDR_DONE = 1;
    private const int Buffers = 4, BufferBytes = 3200;   // 100 ms each

    private SoundLoop? _loop;

    /// <summary>16 kHz mono samples, on the mic's own thread, and the untouched sound of the same moment (null: there is none);
    /// last, whether the laptop's speakers play into that one.</summary>
    public event Action<short[], short[]?, bool>? Heard;

    /// <summary>The microphones Windows lists (waveIn names, at most 31 characters each).</summary>
    public static IReadOnlyList<string> List()
    {
        var list = new List<string>();
        uint n = waveInGetNumDevs();
        for (uint i = 0; i < n && i < 32; i++)
        {
            WAVEINCAPSW caps;
            if (waveInGetDevCaps(i, &caps, (uint)sizeof(WAVEINCAPSW)) == 0) list.Add(new string(caps.Name).TrimEnd('\0').Trim());
        }
        return list;
    }

    private static uint Device(string? name) =>
        !string.IsNullOrWhiteSpace(name) && List().ToList().FindIndex(m => string.Equals(m, name, StringComparison.Ordinal)) is var i and >= 0 ? (uint)i : WAVE_MAPPER;

    /// <summary>26/12: Windows has the named microphone (or its default one) muted. Asked without opening it; not known counts as open.</summary>
    public static bool Muted(string? name) =>
        SoundDevices.Muted(Device(name) is var device && device == WAVE_MAPPER ? SoundDevices.Default(SoundDevices.Capture) : SoundDevices.OfWaveIn(device));

    /// <summary>Opens the named microphone (or Windows' default one) and starts reading; false when there is none.</summary>
    public bool Start(string? name)
    {
        if (Running) return true;
        uint device = Device(name);
        var fmt = new WAVEFORMATEX { Tag = 1, Channels = 1, Rate = 16000, BytesPerSec = 32000, Align = 2, Bits = 16, Extra = 0 };
        nint done = CreateEvent(0, 0, 0, 0), wave;
        if (waveInOpen(&wave, device, &fmt, done, 0, CALLBACK_EVENT) != 0) { CloseHandle(done); return false; }
        var headers = (WAVEHDR*)NativeMemory.AllocZeroed((nuint)(sizeof(WAVEHDR) * Buffers));
        var memory = (byte*)NativeMemory.AllocZeroed((nuint)(BufferBytes * Buffers));
        for (int b = 0; b < Buffers; b++)
        {
            headers[b].Data = (nint)(memory + b * BufferBytes);
            headers[b].BufferLength = BufferBytes;
            waveInPrepareHeader(wave, &headers[b], (uint)sizeof(WAVEHDR));
            waveInAddBuffer(wave, &headers[b], (uint)sizeof(WAVEHDR));
        }
        // the one he chose stays; Windows' default one is followed, as waveIn follows it by itself
        var chosen = device == WAVE_MAPPER ? null : SoundDevices.OfWaveIn(device);
        var rawMic = new OnDefault<RawMic>(() => device == WAVE_MAPPER ? SoundDevices.Default(SoundDevices.Capture) : chosen, RawMic.Open);
        var speakers = new OnDefault<SpeakerMeter>(() => SoundDevices.Default(SoundDevices.Render), SpeakerMeter.Open);
        rawMic.Now(Environment.TickCount64);   // it takes a moment: his first words do not wait for it
        speakers.Now(Environment.TickCount64);
        nint h = wave;
        _loop = new SoundLoop(me => Loop(me, h, done, headers, rawMic, speakers), () =>
        {
            rawMic.Dispose();
            speakers.Dispose();
            waveInReset(h);
            for (int b = 0; b < Buffers; b++) waveInUnprepareHeader(h, &headers[b], (uint)sizeof(WAVEHDR));
            waveInClose(h);
            NativeMemory.Free(headers);
            NativeMemory.Free(memory);
            CloseHandle(done);
        });
        if (waveInStart(h) != 0) { Stop(); return false; }
        return true;
    }

    private void Loop(SoundLoop me, nint wave, nint done, WAVEHDR* headers, OnDefault<RawMic> rawMic, OnDefault<SpeakerMeter> speakers)
    {
        while (me.On)
        {
            WaitForSingleObject(done, 200);
            for (int b = 0; b < Buffers && me.On; b++)
            {
                if ((headers[b].Flags & WHDR_DONE) == 0) continue;
                int got = (int)headers[b].BytesRecorded / 2;
                if (got > 0)
                {
                    var samples = new short[got];
                    new ReadOnlySpan<short>((void*)headers[b].Data, got).CopyTo(samples);
                    var raw = rawMic.Now(Environment.TickCount64);
                    if (raw?.Read() == false) { rawMic.Lost(); raw = null; }
                    try { Heard?.Invoke(samples, raw?.Sound.Beside(got, Playing(speakers)), raw?.Sound.Played == true); } catch (Exception e) { MindLog.Write($"ear: mic handler error {e.GetType().Name}"); }
                }
                headers[b].Flags &= ~WHDR_DONE;
                headers[b].BytesRecorded = 0;
                if (me.On) waveInAddBuffer(wave, &headers[b], (uint)sizeof(WAVEHDR));
            }
        }
    }

    /// <summary>The laptop's speakers give a sound now, hers or a video's. Without a meter: no.</summary>
    private static bool Playing(OnDefault<SpeakerMeter> speakers)
    {
        if (speakers.Now(Environment.TickCount64) is not { } meter) return false;
        float peak = meter.Peak();
        if (peak < 0) speakers.Lost();
        return peak > SpeakerMeter.Quiet;
    }

    public bool Running => _loop is { On: true };

    /// <summary>May come from inside <see cref="Heard"/>: the loop then ends after it.</summary>
    public void Stop() => _loop?.Stop();

    public void Dispose() => Stop();
}

/// <summary>Windows' sound devices by their ids (MMDevice API through function pointers, nothing by reflection).</summary>
internal static unsafe partial class SoundDevices
{
    [LibraryImport("winmm.dll")] private static partial uint waveInMessage(nuint device, uint message, void* a, nuint b);
    [LibraryImport("ole32.dll")] private static partial int CoInitializeEx(nint reserved, uint coinit);
    [LibraryImport("ole32.dll")] private static partial int CoCreateInstance(Guid* clsid, nint outer, uint context, Guid* iid, nint* obj);
    [LibraryImport("ole32.dll")] private static partial void CoTaskMemFree(void* p);

    public const int Render = 0, Capture = 1;   // EDataFlow
    private const uint InstanceId = 0x811, InstanceIdSize = 0x812;   // DRV_QUERYFUNCTIONINSTANCEID, …SIZE

    public static nint Slot(nint obj, int i) => ((nint*)*(nint*)obj)[i];
    public static void Release(ref nint obj) { if (obj != 0) Marshal.Release(obj); obj = 0; }

    /// <summary>The id of a waveIn device; null when it gives none.</summary>
    public static string? OfWaveIn(uint device)
    {
        uint size = 0;
        if (waveInMessage(device, InstanceIdSize, &size, 0) != 0 || size is <= 2 or >= 2048) return null;
        char* id = stackalloc char[(int)size / 2 + 1];
        return waveInMessage(device, InstanceId, id, size) == 0 ? new string(id) : null;
    }

    /// <summary>The id of Windows' default device for this direction; null when there is none.</summary>
    public static string? Default(int flow)
    {
        nint enumerator = 0, endpoint = 0;
        try
        {
            if (Enumerator(&enumerator) < 0 || ((delegate* unmanaged[Stdcall]<nint, int, int, nint*, int>)Slot(enumerator, 4))(enumerator, flow, 0 /* eConsole */, &endpoint) < 0) return null;
            char* id = null;
            if (((delegate* unmanaged[Stdcall]<nint, char**, int>)Slot(endpoint, 5))(endpoint, &id) < 0) return null;   // GetId
            var name = new string(id);
            CoTaskMemFree(id);
            return name;
        }
        finally { Release(ref endpoint); Release(ref enumerator); }
    }

    /// <summary>One interface of the device with this id, to be released.</summary>
    public static int Activate(string? id, Guid iid, nint* got)
    {
        nint enumerator = 0, endpoint = 0;
        try
        {
            int hr = Enumerator(&enumerator);
            if (hr < 0) return hr;
            fixed (char* name = id ?? "") hr = ((delegate* unmanaged[Stdcall]<nint, char*, nint*, int>)Slot(enumerator, 5))(enumerator, name, &endpoint);   // GetDevice
            return hr < 0 ? hr : ((delegate* unmanaged[Stdcall]<nint, Guid*, uint, void*, nint*, int>)Slot(endpoint, 3))(endpoint, &iid, 0x17, null, got);
        }
        finally { Release(ref endpoint); Release(ref enumerator); }
    }

    /// <summary>The device is muted, or its level stands at zero (IAudioEndpointVolume).</summary>
    public static bool Muted(string? id)
    {
        nint volume = 0;
        if (id is null || Activate(id, new("5CDF2C82-841E-4546-9722-0CF74078229A"), &volume) < 0) return false;
        int muted = 0;
        float level = 1;
        ((delegate* unmanaged[Stdcall]<nint, int*, int>)Slot(volume, 15))(volume, &muted);     // GetMute
        ((delegate* unmanaged[Stdcall]<nint, float*, int>)Slot(volume, 9))(volume, &level);     // GetMasterVolumeLevelScalar
        Release(ref volume);
        return muted != 0 || level <= 0;
    }

    private static int Enumerator(nint* got)
    {
        CoInitializeEx(0, 0 /* COINIT_MULTITHREADED */);
        Guid clsid = new("BCDE0395-E52F-467C-8E3D-C4579291692E"), devices = new("A95664D2-9614-4F35-A746-DE8DB63617E6");
        return CoCreateInstance(&clsid, 0, 0x17, &devices, got);
    }
}

/// <summary>
/// The same microphone without the maker's effects: WASAPI shared with AUDCLNT_STREAMOPTIONS_RAW, 16 kHz mono PCM16. On his
/// laptop Windows lists echo cancelling, noise suppression and automatic gain on every ordinary stream (waveIn too) and none
/// on a raw one. Read on the mic's thread; a microphone without a raw way, or one that stops, gives nothing here and she
/// hears as before.
/// </summary>
internal sealed unsafe class RawMic : IDisposable
{
    private static int _said;   // a microphone without a raw way is asked every few seconds: one line for it
    private nint _client, _capture;

    /// <summary>What it gave, waiting for the filtered sound of the same moment.</summary>
    public RawSound Sound { get; } = new();

    /// <summary>The raw way of the microphone with this id; null when it has none.</summary>
    public static RawMic? Open(string? id)
    {
        var mic = new RawMic();
        int hr = mic.Start(id);
        if (hr >= 0 || hr != _said) MindLog.Write(FormattableString.Invariant($"ear: raw mic {(hr >= 0 ? "on" : "none")} (0x{hr:x8})"));
        _said = hr;
        if (hr >= 0) return mic;
        mic.Dispose();
        return null;
    }

    private int Start(string? id)
    {
        Guid client2 = new("726778CD-F60A-4EDA-82DE-E47610CD78AA"), capture = new("C8ADBD64-E71E-48A0-A4DE-185C395CD317");
        nint client = 0, got = 0;
        int hr = SoundDevices.Activate(id, client2, &client);
        if (hr < 0) return hr;
        _client = client;
        int* properties = stackalloc int[4] { 16, 0, 0, 1 /* AUDCLNT_STREAMOPTIONS_RAW */ };
        hr = ((delegate* unmanaged[Stdcall]<nint, void*, int>)SoundDevices.Slot(client, 16))(client, properties);
        if (hr < 0) return hr;
        ushort* format = stackalloc ushort[9] { 1, 1, 16000, 0, 32000, 0, 2, 16, 0 };   // WAVEFORMATEX
        // shared, one second of buffer; Windows converts from the device's own format (AUTOCONVERTPCM | SRC_DEFAULT_QUALITY)
        hr = ((delegate* unmanaged[Stdcall]<nint, int, uint, long, long, void*, Guid*, int>)SoundDevices.Slot(client, 3))(client, 0, 0x88000000, 10_000_000, 0, format, null);
        if (hr < 0) return hr;
        hr = ((delegate* unmanaged[Stdcall]<nint, Guid*, nint*, int>)SoundDevices.Slot(client, 14))(client, &capture, &got);
        if (hr < 0) return hr;
        _capture = got;
        return ((delegate* unmanaged[Stdcall]<nint, int>)SoundDevices.Slot(client, 10))(client);   // Start
    }

    /// <summary>Takes what came since the last read; false when the microphone is gone.</summary>
    public bool Read()
    {
        while (true)
        {
            byte* data;
            uint frames, flags;
            int hr = ((delegate* unmanaged[Stdcall]<nint, byte**, uint*, uint*, ulong*, ulong*, int>)SoundDevices.Slot(_capture, 3))(_capture, &data, &frames, &flags, null, null);
            if (hr != 0 || frames == 0) return hr >= 0;
            Sound.Add((flags & 2 /* AUDCLNT_BUFFERFLAGS_SILENT */) != 0 ? new short[frames] : new ReadOnlySpan<short>(data, (int)frames));
            ((delegate* unmanaged[Stdcall]<nint, uint, int>)SoundDevices.Slot(_capture, 4))(_capture, frames);
        }
    }

    public void Dispose()
    {
        if (_client != 0) ((delegate* unmanaged[Stdcall]<nint, int>)SoundDevices.Slot(_client, 11))(_client);   // Stop
        SoundDevices.Release(ref _capture);
        SoundDevices.Release(ref _client);
    }
}

/// <summary>How loud Windows' speakers are now (IAudioMeterInformation, the bar beside their volume): a number, never a sound.</summary>
internal sealed unsafe class SpeakerMeter : IDisposable
{
    /// <summary>Under it nobody hears anything (-60 dB).</summary>
    public const float Quiet = 0.001f;
    private nint _meter;

    public static SpeakerMeter? Open(string? id)
    {
        nint meter = 0;
        return SoundDevices.Activate(id, new("C02216F6-8C67-4B5B-9D00-D008E73E0064"), &meter) < 0 ? null : new SpeakerMeter { _meter = meter };
    }

    /// <summary>0 to 1; negative when the device is gone.</summary>
    public float Peak()
    {
        float peak = 0;
        return ((delegate* unmanaged[Stdcall]<nint, float*, int>)SoundDevices.Slot(_meter, 3))(_meter, &peak) < 0 ? -1 : peak;
    }

    public void Dispose() => SoundDevices.Release(ref _meter);
}

/// <summary>0.23 her voice out: a WAV played from memory (winmm PlaySound, async); <see cref="Stop"/> silences it at once.</summary>
internal static unsafe partial class Player
{
    [LibraryImport("winmm.dll", EntryPoint = "PlaySoundW")] private static partial int PlaySound(byte* sound, nint module, uint flags);
    private const uint SND_ASYNC = 0x1, SND_NODEFAULT = 0x2, SND_MEMORY = 0x4, SND_PURGE = 0x40;
    private static GCHandle _playing;
    private static readonly object Gate = new();

    /// <summary>Starts playing; the bytes stay pinned until the next play or stop.</summary>
    public static bool Play(byte[] wav)
    {
        lock (Gate)
        {
            StopLocked();
            _playing = GCHandle.Alloc(wav, GCHandleType.Pinned);
            return PlaySound((byte*)_playing.AddrOfPinnedObject(), 0, SND_ASYNC | SND_NODEFAULT | SND_MEMORY) != 0;
        }
    }

    public static void Stop() { lock (Gate) StopLocked(); }

    private static void StopLocked()
    {
        PlaySound(null, 0, SND_PURGE);
        if (_playing.IsAllocated) _playing.Free();
    }
}
