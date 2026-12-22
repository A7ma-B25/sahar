using System.Runtime.InteropServices;

namespace Sahar.Mind;

/// <summary>The few Win32 calls the Mind needs: a kill-on-close Job Object, memory status, DXGI adapters.</summary>
internal static unsafe partial class Native
{
    [StructLayout(LayoutKind.Sequential)]
    private struct BasicLimit
    {
        public long PerProcessUserTimeLimit, PerJobUserTimeLimit;
        public uint LimitFlags;
        public nuint MinimumWorkingSetSize, MaximumWorkingSetSize;
        public uint ActiveProcessLimit;
        public nuint Affinity;
        public uint PriorityClass, SchedulingClass;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ExtendedLimit
    {
        public BasicLimit Basic;
        public ulong R1, R2, R3, W1, W2, W3;   // IO_COUNTERS
        public nuint ProcessMemoryLimit, JobMemoryLimit, PeakProcessMemoryUsed, PeakJobMemoryUsed;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MemoryStatusEx
    {
        public uint Length, MemoryLoad;
        public ulong TotalPhys, AvailPhys, TotalPageFile, AvailPageFile, TotalVirtual, AvailVirtual, AvailExtendedVirtual;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateJobObjectW", SetLastError = true)]
    private static partial nint CreateJobObject(nint attributes, nint name);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SetInformationJobObject(nint job, int infoClass, void* info, uint length);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool AssignProcessToJobObject(nint job, nint process);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GlobalMemoryStatusEx(MemoryStatusEx* status);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetSystemPowerStatus(byte* status);

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool IsProcessorFeaturePresent(uint feature);

    /// <summary>AVX2 as Windows reports it (PF_AVX2_INSTRUCTIONS_AVAILABLE): Avx2.IsSupported is false in an AOT
    /// build compiled for the x64 baseline (CI run 43502035930 printed avx2=False on an AVX2 runner).</summary>
    public static bool Avx2() => IsProcessorFeaturePresent(40) || System.Runtime.Intrinsics.X86.Avx2.IsSupported;

    /// <summary>ACLineStatus 0 = on battery.</summary>
    public static bool OnBattery()
    {
        byte* s = stackalloc byte[12];
        return GetSystemPowerStatus(s) && s[0] == 0;
    }

    [LibraryImport("dxgi.dll")]
    private static partial int CreateDXGIFactory1(Guid* riid, void** factory);

    private static nint _job;
    private static readonly Lock JobGate = new();

    /// <summary>Every child goes into one job that dies with the Mind (JOB_OBJECT_LIMIT_KILL_ON_JOB_CLOSE). Audit 2026-12-12:
    /// one job only, even when two children start at once (two jobs were made, one handle lost).</summary>
    public static void KillWithMe(nint process)
    {
        lock (JobGate)
        {
            if (_job == 0)
            {
                var job = CreateJobObject(0, 0);
                if (job == 0) return;
                var info = new ExtendedLimit { Basic = { LimitFlags = 0x2000 } };
                if (!SetInformationJobObject(job, 9, &info, (uint)sizeof(ExtendedLimit))) { CloseHandle(job); return; }
                _job = job;
            }
            AssignProcessToJobObject(_job, process);
        }
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CloseHandle(nint handle);

    [LibraryImport("shell32.dll")]
    private static partial int SHGetKnownFolderPath(Guid* id, uint flags, nint token, out nint path);

    [LibraryImport("ole32.dll")]
    private static partial void CoTaskMemFree(nint p);

    /// <summary>0.18: his Downloads folder (Known Folder, so a moved one is found), else %USERPROFILE%\Downloads.</summary>
    public static string Downloads()
    {
        var id = new Guid("374DE290-123F-4565-9164-39C4925E467B");   // FOLDERID_Downloads
        try
        {
            if (SHGetKnownFolderPath(&id, 0, 0, out var p) == 0 && p != 0)
            {
                try { if (Marshal.PtrToStringUni(p) is { Length: > 0 } s) return s; }
                finally { CoTaskMemFree(p); }
            }
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { }
        return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads");
    }

    /// <summary>1ب: what Windows can give now. Unknown = plenty (she never refuses for a number she could not read).</summary>
    public static long FreeRamMB()
    {
        var s = new MemoryStatusEx { Length = (uint)sizeof(MemoryStatusEx) };
        return GlobalMemoryStatusEx(&s) ? (long)(s.AvailPhys / (1024 * 1024)) : long.MaxValue;
    }

    public static long TotalRamMB()
    {
        var s = new MemoryStatusEx { Length = (uint)sizeof(MemoryStatusEx) };
        return GlobalMemoryStatusEx(&s) ? (long)(s.TotalPhys / (1024 * 1024)) : 0;
    }

    /// <summary>DXGI adapters: vendor, dedicated video memory (MB), software flag. Empty when DXGI is unavailable.</summary>
    public static List<(int Vendor, long DedicatedMB, bool Software, string Name)> Adapters()
    {
        var list = new List<(int, long, bool, string)>();
        var iid = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");   // IDXGIFactory1
        void* factory;
        try { if (CreateDXGIFactory1(&iid, &factory) < 0) return list; }
        catch (DllNotFoundException) { return list; }
        var fvt = *(void***)factory;
        var enumAdapters1 = (delegate* unmanaged[Stdcall]<void*, uint, void**, int>)fvt[12];
        byte* desc = stackalloc byte[320];
        for (uint i = 0; ; i++)
        {
            void* adapter;
            if (enumAdapters1(factory, i, &adapter) < 0) break;   // DXGI_ERROR_NOT_FOUND ends the list
            var avt = *(void***)adapter;
            var getDesc1 = (delegate* unmanaged[Stdcall]<void*, byte*, int>)avt[10];
            if (getDesc1(adapter, desc) >= 0)
            {
                var name = new string((char*)desc).TrimEnd('\0');
                int vendor = *(int*)(desc + 256);
                long dedicated = (long)*(nuint*)(desc + 272);
                uint flags = *(uint*)(desc + 304);
                list.Add((vendor, dedicated / (1024 * 1024), (flags & 2) != 0, name));
            }
            ((delegate* unmanaged[Stdcall]<void*, uint>)avt[2])(adapter);
        }
        ((delegate* unmanaged[Stdcall]<void*, uint>)fvt[2])(factory);
        return list;
    }
}
