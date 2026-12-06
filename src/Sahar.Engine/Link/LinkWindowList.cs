using System.Runtime.InteropServices;
using Sahar.Core.Link;

namespace Sahar.Engine.Link;

/// <summary>
/// 0.21.1 sahar_windows: her own top-level windows only — those of this engine process, of her own Sahar.Settings.exe
/// (settings window, surfaces) and of the msedgewebview2.exe processes started under it. Every other process's window is
/// skipped before anything of it is read but its process id. Titles are read only for the engine's own windows (fixed
/// words); the rest are named by window class.
/// </summary>
internal static unsafe partial class LinkWindowList
{
    private const uint TH32CS_SNAPPROCESS = 0x2, LWA_ALPHA = 0x2;
    private const int GWL_EXSTYLE = -20;

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct PROCESSENTRY32W
    {
        public uint DwSize, CntUsage, Th32ProcessID;
        public nint Th32DefaultHeapID;
        public uint Th32ModuleID, CntThreads, Th32ParentProcessID;
        public int PcPriClassBase;
        public uint DwFlags;
        public fixed char SzExeFile[260];
    }

    [LibraryImport("kernel32.dll", SetLastError = true)] private static partial nint CreateToolhelp32Snapshot(uint flags, uint pid);
    [LibraryImport("kernel32.dll", SetLastError = true)] private static partial int Process32FirstW(nint snap, PROCESSENTRY32W* e);
    [LibraryImport("kernel32.dll", SetLastError = true)] private static partial int Process32NextW(nint snap, PROCESSENTRY32W* e);
    [LibraryImport("user32.dll")] private static partial int GetLayeredWindowAttributes(nint hwnd, uint* key, byte* alpha, uint* flags);

    /// <summary>pid → "engine" | "settings" | "webview" for her processes.</summary>
    private static Dictionary<uint, string> Hers(string settingsExe)
    {
        var self = (uint)Environment.ProcessId;
        var kinds = new Dictionary<uint, string> { [self] = "engine" };
        var parents = new Dictionary<uint, (uint Parent, string Exe)>();
        nint snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
        if (snap == 0 || snap == -1) return kinds;
        try
        {
            var e = new PROCESSENTRY32W { DwSize = (uint)sizeof(PROCESSENTRY32W) };
            for (int ok = Process32FirstW(snap, &e); ok != 0; ok = Process32NextW(snap, &e))
                parents[e.Th32ProcessID] = (e.Th32ParentProcessID, new string(e.SzExeFile));
        }
        finally { Native.CloseHandle(snap); }
        // Her settings app / surface host: the exe name first (cheap), then its full path (never a look-alike).
        foreach (var (pid, p) in parents)
            if (string.Equals(p.Exe, Path.GetFileName(settingsExe), StringComparison.OrdinalIgnoreCase) && string.Equals(PathOf(pid), settingsExe, StringComparison.OrdinalIgnoreCase))
                kinds[pid] = "settings";
        // Their WebView2 processes (the browser process is the host's child; its renderers and GPU process are its own).
        for (int depth = 0; depth < 4; depth++)
            foreach (var (pid, p) in parents)
                if (!kinds.ContainsKey(pid) && kinds.TryGetValue(p.Parent, out var k) && k is "settings" or "webview"
                    && string.Equals(p.Exe, "msedgewebview2.exe", StringComparison.OrdinalIgnoreCase))
                    kinds[pid] = "webview";
        return kinds;
    }

    private static string PathOf(uint pid)
    {
        nint h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, 0, pid);
        if (h == 0) return "";
        try
        {
            char* buffer = stackalloc char[1024];
            uint size = 1024;
            return Native.QueryFullProcessImageName(h, 0, buffer, &size) != 0 ? new string(buffer, 0, (int)size) : "";
        }
        finally { Native.CloseHandle(h); }
    }

    [StructLayout(LayoutKind.Sequential)] private struct PT { public int X, Y; }
    [LibraryImport("user32.dll")] private static partial int GetCursorPos(PT* p);
    [LibraryImport("user32.dll")] private static partial nint WindowFromPoint(PT p);
    [LibraryImport("user32.dll")] private static partial nint GetAncestor(nint hwnd, uint flags);

    /// <summary>0.23 bug 13: her windows plus where the pointer is and whose window is under it / in front (another app's
    /// only as «other», nothing of it read but its process id), for diagnosis on his laptop.</summary>
    public static string Text(string settingsExe)
    {
        PT cursor;
        if (GetCursorPos(&cursor) == 0) cursor = default;
        var (list, probe) = Read(settingsExe, cursor);
        return LinkWindows.Text(list, probe);
    }

    public static IReadOnlyList<LinkWindow> Read(string settingsExe) => Read(settingsExe, default).Windows;

    private static (IReadOnlyList<LinkWindow> Windows, LinkProbe Probe) Read(string settingsExe, PT cursor)
    {
        var hers = Hers(settingsExe);
        var list = new List<LinkWindow>();
        var roles = new Dictionary<nint, string>();
        int guard = 0, z = -1, othersAbove = 0, othersSoFar = 0;
        bool sawHerMouseWindow = false;
        char* cls = stackalloc char[64];
        char* t = stackalloc char[64];
        for (nint h = Native.GetTopWindow(0); h != 0 && guard++ < 8192; h = Native.GetWindow(h, 2 /* GW_HWNDNEXT */))
        {
            z++;
            uint pid = 0;
            Native.GetWindowThreadProcessId(h, &pid);
            if (!hers.TryGetValue(pid, out var kind))
            {
                if (Native.IsWindowVisible(h) != 0) othersSoFar++;   // another app's window: only counted, nothing of it read
                continue;
            }
            int n = Native.GetClassName(h, cls, 64);
            string? title = null;
            if (kind == "engine")
            {
                int m = Native.GetWindowText(h, t, 64);
                title = m > 0 ? new string(t, 0, m) : "";
            }
            RECT r;
            if (Native.GetWindowRect(h, &r) == 0) r = default;
            uint ex = (uint)(long)Native.GetWindowLongPtr(h, GWL_EXSTYLE);
            byte alpha = 255;
            uint key, flags;
            byte a;
            if ((ex & LinkWindows.Layered) != 0 && GetLayeredWindowAttributes(h, &key, &a, &flags) != 0 && (flags & LWA_ALPHA) != 0) alpha = a;
            uint style = (uint)(long)Native.GetWindowLongPtr(h, -16 /* GWL_STYLE */);
            string role = LinkWindows.Role(kind, title, n > 0 ? new string(cls, 0, n) : null);
            int cardW = 0, cardH = 0;
            if (role == "surface")
            {
                // Bug 1: a surface takes the mouse on its region (the card), not on its rect; report that, and what the card is.
                float dpi = Native.GetDpiForWindow(h) is var d and > 0 ? d / 96f : 1f;
                var card = Sahar.Core.Surfaces.SurfaceShadow.Bounds(r.Right - r.Left, r.Bottom - r.Top, dpi);   // card + tail + clasp
                (cardW, cardH) = (card.R - card.L + 2, card.B - card.T + 2);   // +2 px: the host and this read the DPI separately
                nint rgn = Native.CreateRectRgn(0, 0, 0, 0);
                try
                {
                    RECT box;
                    if (Native.GetWindowRgn(h, rgn) > 0 /* 0 = no region */ && Native.GetRgnBox(rgn, &box) > 0)
                        r = new RECT { Left = r.Left + box.Left, Top = r.Top + box.Top, Right = r.Left + box.Right, Bottom = r.Top + box.Bottom };
                }
                finally { Native.DeleteObject(rgn); }
            }
            bool under = cursor.X >= r.Left && cursor.X < r.Right && cursor.Y >= r.Top && cursor.Y < r.Bottom;
            var w = new LinkWindow(role,
                r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, Native.IsWindowVisible(h) != 0, alpha, ex,
                Z: z, Disabled: (style & 0x08000000 /* WS_DISABLED */) != 0, UnderCursor: under, CardWidth: cardW, CardHeight: cardH);
            roles[h] = w.Role;
            if (!sawHerMouseWindow && LinkWindows.TakesMouse(w)) { sawHerMouseWindow = true; othersAbove = othersSoFar; }
            list.Add(w);
        }
        string Whose(nint hwnd)
        {
            if (hwnd == 0) return "none";
            var root = GetAncestor(hwnd, 2 /* GA_ROOT */);
            if (roles.TryGetValue(root, out var role)) return role;
            uint pid = 0;
            Native.GetWindowThreadProcessId(root, &pid);
            return hers.ContainsKey(pid) ? "hers" : "other";
        }
        var probe = new LinkProbe(cursor.X, cursor.Y, Whose(WindowFromPoint(cursor)), Whose(Native.GetForegroundWindow()), othersAbove, z + 1);
        return (list, probe);
    }
}
