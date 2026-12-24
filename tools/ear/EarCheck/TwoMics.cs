using System.Runtime.InteropServices;

namespace Sahar.Mind;

/// <summary>
/// The default microphone opened twice at the same moment (WASAPI shared, 16 kHz mono PCM16): as every program gets it
/// (Windows' «default» mode: on his laptop the maker's echo cancelling, noise suppression and gain run first), and raw
/// (AUDCLNT_STREAMOPTIONS_RAW: none of them). One sentence, two files of the same sound. Dev-only (record-two.ps1).
/// </summary>
internal sealed unsafe class TwoMics
{
    [DllImport("ole32")] private static extern int CoInitializeEx(nint reserved, uint coinit);
    [DllImport("ole32")] private static extern int CoCreateInstance(Guid* clsid, nint outer, uint context, Guid* iid, nint* obj);

    private static nint Slot(nint obj, int i) => ((nint*)*(nint*)obj)[i];
    private static void Check(int hr) { if (hr < 0) Marshal.ThrowExceptionForHR(hr); }

    private readonly nint[] _client = new nint[2], _capture = new nint[2];
    private readonly List<short>[] _heard = [[], []];
    private readonly ulong[] _first = new ulong[2];   // when each stream's first sample was heard (100 ns)
    private Thread? _thread;
    private volatile bool _on;

    /// <summary>How many samples raw began after the other (negative: before), and how often either stream broke.</summary>
    public long Gap { get; private set; }
    public int Breaks { get; private set; }

    /// <summary>What went wrong, in words he can act on.</summary>
    public static string Why(Exception e) => (uint)e.HResult switch
    {
        0x80070005 => "ويندوز مو سامح للبرامج تسمع المايك. افتح الإعدادات، الخصوصية والأمان، الميكروفون، وفعّل «السماح لتطبيقات سطح المكتب»، وجرّب مرة تانية.",
        0x80070490 => "ما لقيت مايك شغّال عالجهاز. وصّلو أو فعّلو من إعدادات الصوت، وجرّب مرة تانية.",
        0x88890027 => "هالمايك ما عندو طريق خام (بلا معالج المصنع)، فهالتسجيلة ما بتفيد. خبّرنا بس.",
        0x8889000A => "في برنامج تاني ماسك المايك لحالو. سكّرو وجرّب مرة تانية.",
        _ => $"المايك ما فتح (الرمز 0x{e.HResult:X8}). خبّرنا بالرمز.",
    };

    /// <summary>Opens both; an exception when the microphone has no raw mode or none is there.</summary>
    public TwoMics()
    {
        CoInitializeEx(0, 0);
        Guid clsid = new("BCDE0395-E52F-467C-8E3D-C4579291692E"), ienum = new("A95664D2-9614-4F35-A746-DE8DB63617E6"),
            iclient = new("726778CD-F60A-4EDA-82DE-E47610CD78AA"), icapture = new("C8ADBD64-E71E-48A0-A4DE-185C395CD317");
        nint enumerator = 0, device = 0;
        Check(CoCreateInstance(&clsid, 0, 0x17, &ienum, &enumerator));
        Check(((delegate* unmanaged<nint, int, int, nint*, int>)Slot(enumerator, 4))(enumerator, 1 /* eCapture */, 0 /* eConsole */, &device));
        byte* format = stackalloc byte[18];
        (*(ushort*)format, *(ushort*)(format + 2), *(uint*)(format + 4), *(uint*)(format + 8), *(ushort*)(format + 12), *(ushort*)(format + 14), *(ushort*)(format + 16)) = (1, 1, 16000, 32000, 2, 16, 0);
        int* props = stackalloc int[4];
        for (int raw = 0; raw < 2; raw++)
        {
            nint client = 0, capture = 0;
            Check(((delegate* unmanaged<nint, Guid*, uint, void*, nint*, int>)Slot(device, 3))(device, &iclient, 0x17, null, &client));
            (props[0], props[1], props[2], props[3]) = (16, 0, 0, raw);
            Check(((delegate* unmanaged<nint, void*, int>)Slot(client, 16))(client, props));
            // shared, 2 s of buffer, Windows converts from the device's own format
            Check(((delegate* unmanaged<nint, int, uint, long, long, void*, Guid*, int>)Slot(client, 3))(client, 0, 0x80000000 | 0x08000000, 20_000_000, 0, format, null));
            Check(((delegate* unmanaged<nint, Guid*, nint*, int>)Slot(client, 14))(client, &icapture, &capture));
            (_client[raw], _capture[raw]) = (client, capture);
        }
    }

    public void Start()
    {
        foreach (var l in _heard) l.Clear();
        _first[0] = _first[1] = 0;
        Breaks = 0;
        foreach (var c in _client) { ((delegate* unmanaged<nint, int>)Slot(c, 12))(c); Check(((delegate* unmanaged<nint, int>)Slot(c, 10))(c)); }
        _on = true;
        _thread = new Thread(() => { while (_on) { Read(); Thread.Sleep(20); } Read(); });
        _thread.Start();
    }

    private void Read()
    {
        for (int i = 0; i < 2; i++)
        {
            nint c = _capture[i];
            while (true)
            {
                byte* data; uint frames, flags; ulong at;
                if (((delegate* unmanaged<nint, byte**, uint*, uint*, ulong*, ulong*, int>)Slot(c, 3))(c, &data, &frames, &flags, null, &at) != 0 || frames == 0) break;
                if (_first[i] == 0) _first[i] = at;
                else if ((flags & 1) != 0) Breaks++;
                if ((flags & 2) != 0) _heard[i].AddRange(new short[frames]);
                else _heard[i].AddRange(new ReadOnlySpan<short>(data, (int)frames));
                ((delegate* unmanaged<nint, uint, int>)Slot(c, 4))(c, frames);
            }
        }
    }

    /// <summary>Both recordings from the same moment on: as programs get it, and raw.</summary>
    public (short[] Processed, short[] Raw) Stop()
    {
        _on = false;
        _thread?.Join();
        foreach (var c in _client) ((delegate* unmanaged<nint, int>)Slot(c, 11))(c);
        Gap = (long)(_first[1] - _first[0]) * 16000 / 10_000_000;
        var a = _heard[0].Skip((int)Math.Max(0, Gap)).ToArray();
        var b = _heard[1].Skip((int)Math.Max(0, -Gap)).ToArray();
        int n = Math.Min(a.Length, b.Length);
        return (a[..n], b[..n]);
    }
}
