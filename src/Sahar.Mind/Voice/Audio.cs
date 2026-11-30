using System.Runtime.InteropServices;

namespace Sahar.Mind.Voice;

/// <summary>
/// 0.23 her microphone: winmm waveIn at 16 kHz mono PCM16 (Windows converts from the device's own format), 100 ms
/// buffers, read on its own thread and handed to <see cref="Heard"/>. Opened only while she listens (always, with the
/// wake word on; only while the hotkey listens otherwise). The audio stays in memory; nothing here writes or logs it.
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

    private nint _wave, _event;
    private WAVEHDR* _headers;
    private byte* _memory;
    private Thread? _thread;
    private volatile bool _running;

    /// <summary>16 kHz mono samples, on the mic's own thread.</summary>
    public event Action<short[]>? Heard;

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

    /// <summary>Opens the named microphone (or Windows' default one) and starts reading; false when there is none.</summary>
    public bool Start(string? name)
    {
        if (_running) return true;
        uint device = WAVE_MAPPER;
        if (!string.IsNullOrWhiteSpace(name) && List().ToList().FindIndex(m => string.Equals(m, name, StringComparison.Ordinal)) is var i and >= 0) device = (uint)i;
        var fmt = new WAVEFORMATEX { Tag = 1, Channels = 1, Rate = 16000, BytesPerSec = 32000, Align = 2, Bits = 16, Extra = 0 };
        _event = CreateEvent(0, 0, 0, 0);
        nint h;
        if (waveInOpen(&h, device, &fmt, _event, 0, CALLBACK_EVENT) != 0) { CloseHandle(_event); _event = 0; return false; }
        _wave = h;
        _headers = (WAVEHDR*)NativeMemory.AllocZeroed((nuint)(sizeof(WAVEHDR) * Buffers));
        _memory = (byte*)NativeMemory.AllocZeroed((nuint)(BufferBytes * Buffers));
        for (int b = 0; b < Buffers; b++)
        {
            _headers[b].Data = (nint)(_memory + b * BufferBytes);
            _headers[b].BufferLength = BufferBytes;
            waveInPrepareHeader(_wave, &_headers[b], (uint)sizeof(WAVEHDR));
            waveInAddBuffer(_wave, &_headers[b], (uint)sizeof(WAVEHDR));
        }
        _running = true;
        _thread = new Thread(Loop) { IsBackground = true, Name = "Sahar mic" };
        _thread.Start();
        if (waveInStart(_wave) != 0) { Stop(); return false; }
        return true;
    }

    private void Loop()
    {
        while (_running)
        {
            WaitForSingleObject(_event, 200);
            for (int b = 0; b < Buffers && _running; b++)
            {
                if ((_headers[b].Flags & WHDR_DONE) == 0) continue;
                int got = (int)_headers[b].BytesRecorded / 2;
                if (got > 0)
                {
                    var samples = new short[got];
                    new ReadOnlySpan<short>((void*)_headers[b].Data, got).CopyTo(samples);
                    try { Heard?.Invoke(samples); } catch (Exception e) { MindLog.Write($"ear: mic handler error {e.GetType().Name}"); }
                }
                _headers[b].Flags &= ~WHDR_DONE;
                _headers[b].BytesRecorded = 0;
                if (_running) waveInAddBuffer(_wave, &_headers[b], (uint)sizeof(WAVEHDR));
            }
        }
    }

    public bool Running => _running;

    public void Stop()
    {
        if (_wave == 0) return;
        _running = false;
        _thread?.Join(1000);
        waveInReset(_wave);
        for (int b = 0; b < Buffers; b++) waveInUnprepareHeader(_wave, &_headers[b], (uint)sizeof(WAVEHDR));
        waveInClose(_wave);
        _wave = 0;
        NativeMemory.Free(_headers);
        NativeMemory.Free(_memory);
        _headers = null;
        _memory = null;
        if (_event != 0) { CloseHandle(_event); _event = 0; }
    }

    public void Dispose() => Stop();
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
