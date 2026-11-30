using System.Runtime.InteropServices;

namespace Sahar.Engine.Hands;

/// <summary>0.23 the few Win32 calls her hands need beyond <see cref="Native"/> (input, power, known folders, the
/// panel's brightness, the speakers' volume). No delete call exists here (a Core test reads this folder).</summary>
internal static unsafe partial class HandsNative
{
    [StructLayout(LayoutKind.Sequential)]
    public struct KEYBDINPUT { public ushort Vk; public ushort Scan; public uint Flags; public uint Time; public nint Extra; }

    [StructLayout(LayoutKind.Explicit, Size = 40)]
    public struct INPUT
    {
        [FieldOffset(0)] public uint Type;
        [FieldOffset(8)] public KEYBDINPUT Ki;
    }

    public const uint INPUT_KEYBOARD = 1, KEYEVENTF_KEYUP = 0x2, KEYEVENTF_UNICODE = 0x4;

    [LibraryImport("user32.dll", SetLastError = true)] public static partial uint SendInput(uint count, INPUT* inputs, int size);
    [LibraryImport("user32.dll", SetLastError = true)] public static partial int LockWorkStation();
    [LibraryImport("powrprof.dll", SetLastError = true)] public static partial byte SetSuspendState(byte hibernate, byte force, byte wakeupEventsDisabled);
    [LibraryImport("shell32.dll")] public static partial int SHGetKnownFolderPath(Guid* id, uint flags, nint token, char** path);
    [LibraryImport("ole32.dll")] public static partial void CoTaskMemFree(void* p);
    [LibraryImport("user32.dll")] public static partial nint GetWindow(nint hwnd, uint cmd);
    [LibraryImport("user32.dll")] public static partial int IsZoomed(nint hwnd);
    [LibraryImport("user32.dll")] public static partial int BringWindowToTop(nint hwnd);
    [LibraryImport("user32.dll")] public static partial uint GetWindowThreadProcessId(nint hwnd, uint* pid);
    [LibraryImport("kernel32.dll")] public static partial uint GetCurrentThreadId();
    [LibraryImport("user32.dll")] public static partial int AttachThreadInput(uint from, uint to, int attach);

    // ---- the laptop panel's brightness (\\.\LCD) and DDC/CI monitors (dxva2) ----
    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", SetLastError = true, StringMarshalling = StringMarshalling.Utf16)]
    public static partial nint CreateFile(string name, uint access, uint share, nint security, uint disposition, uint flags, nint template);
    [LibraryImport("kernel32.dll", SetLastError = true)]
    public static partial int DeviceIoControl(nint device, uint code, void* inBuf, uint inSize, void* outBuf, uint outSize, uint* returned, nint overlapped);
    [LibraryImport("kernel32.dll")] public static partial int CloseHandle(nint h);
    public const uint IOCTL_VIDEO_QUERY_SUPPORTED_BRIGHTNESS = 0x230494, IOCTL_VIDEO_QUERY_DISPLAY_BRIGHTNESS = 0x230498, IOCTL_VIDEO_SET_DISPLAY_BRIGHTNESS = 0x23049C;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    public struct PHYSICAL_MONITOR { public nint Handle; public fixed char Description[128]; }
    [LibraryImport("user32.dll")] public static partial nint MonitorFromWindow(nint hwnd, uint flags);
    [LibraryImport("dxva2.dll")] public static partial int GetNumberOfPhysicalMonitorsFromHMONITOR(nint monitor, uint* count);
    [LibraryImport("dxva2.dll")] public static partial int GetPhysicalMonitorsFromHMONITOR(nint monitor, uint count, PHYSICAL_MONITOR* monitors);
    [LibraryImport("dxva2.dll")] public static partial int GetMonitorBrightness(nint monitor, uint* min, uint* current, uint* max);
    [LibraryImport("dxva2.dll")] public static partial int SetMonitorBrightness(nint monitor, uint value);
    [LibraryImport("dxva2.dll")] public static partial int DestroyPhysicalMonitors(uint count, PHYSICAL_MONITOR* monitors);

    // ---- the speakers (IMMDeviceEnumerator → IMMDevice → IAudioEndpointVolume) ----
    [LibraryImport("ole32.dll")] public static partial int CoCreateInstance(Guid* clsid, nint outer, uint context, Guid* iid, nint* obj);
    [LibraryImport("ole32.dll")] public static partial int CoInitializeEx(nint reserved, uint coinit);
    public static readonly Guid MMDeviceEnumerator = new("BCDE0395-E52F-467C-8E3D-C4579291692E");
    public static readonly Guid IMMDeviceEnumerator = new("A95664D2-9614-4F35-A746-DE8DB63617E6");
    public static readonly Guid IAudioEndpointVolume = new("5CDF2C82-841E-4546-9722-0CF74078229A");

    public static readonly Guid FolderDownloads = new("374DE290-123F-4565-9164-39C4925E467B");

    public static string? KnownFolder(Guid id)
    {
        char* p = null;
        try { return SHGetKnownFolderPath(&id, 0, 0, &p) == 0 && p != null ? new string(p) : null; }
        finally { if (p != null) CoTaskMemFree(p); }
    }
}
