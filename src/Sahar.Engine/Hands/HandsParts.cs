using System.Diagnostics;
using Sahar.Engine.Diagnostics;

namespace Sahar.Engine.Hands;

/// <summary>An app of the Start menu: a shortcut file (.lnk / .url) or a packaged app's list entry.</summary>
internal sealed record StartApp(string Name, string? Shortcut, Windows.ApplicationModel.Core.AppListEntry? Entry);

/// <summary>0.23 app.open's only source (spec §5: «من قائمة برامج قائمة ابدأ بس، ولا مسار حر»): the shortcuts in both Start
/// menu Programs folders and the packaged apps of this user. Listed off the UI thread, kept 10 minutes.</summary>
internal static class StartMenu
{
    private static (DateTimeOffset At, IReadOnlyList<StartApp> Apps)? _cache;

    /// <summary>0.32.1: the last list made (maybe older than 10 minutes), or null before the first.</summary>
    public static IReadOnlyList<StartApp>? Last => _cache?.Apps;
    private static readonly string[] Skip = ["uninstall", "إلغاء التثبيت", "readme", "release notes", "help", "documentation", "license", "website"];

    public static async Task<IReadOnlyList<StartApp>> ListAsync()
    {
        if (_cache is { } c && DateTimeOffset.Now - c.At < TimeSpan.FromMinutes(10)) return c.Apps;
        var apps = await Task.Run(() =>
        {
            var list = new List<StartApp>();
            foreach (var root in new[] { Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), Environment.GetFolderPath(Environment.SpecialFolder.Programs) })
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                try
                {
                    foreach (var f in Directory.EnumerateFiles(root, "*", new EnumerationOptions { RecurseSubdirectories = true, MaxRecursionDepth = 3, IgnoreInaccessible = true }))
                    {
                        var ext = Path.GetExtension(f);
                        if (!ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) && !ext.Equals(".url", StringComparison.OrdinalIgnoreCase)) continue;
                        var name = Path.GetFileNameWithoutExtension(f).Trim();
                        if (name.Length == 0 || Skip.Any(s => name.Contains(s, StringComparison.OrdinalIgnoreCase))) continue;
                        list.Add(new StartApp(name, f, null));
                    }
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            }
            try
            {
                foreach (var pkg in new Windows.Management.Deployment.PackageManager().FindPackagesForUser(string.Empty))
                {
                    if (pkg.IsFramework || pkg.IsResourcePackage) continue;
                    IReadOnlyList<Windows.ApplicationModel.Core.AppListEntry> entries;
                    try { entries = pkg.GetAppListEntries(); } catch (Exception) { continue; }
                    foreach (var e in entries)
                    {
                        string? name;
                        try { name = e.DisplayInfo.DisplayName?.Trim(); } catch (Exception) { continue; }
                        if (string.IsNullOrEmpty(name) || name.StartsWith("ms-resource:", StringComparison.OrdinalIgnoreCase)) continue;
                        if (list.Any(a => string.Equals(a.Name, name, StringComparison.OrdinalIgnoreCase))) continue;
                        list.Add(new StartApp(name, null, e));
                    }
                }
            }
            catch (Exception e) { Log.Write($"hands: packaged apps not listed ({e.GetType().Name})"); }
            return (IReadOnlyList<StartApp>)list;
        });
        Log.Write($"hands: start menu {apps.Count} apps");
        _cache = (DateTimeOffset.Now, apps);
        return apps;
    }

    /// <summary>ShellExecute wants a single-threaded apartment (shell extensions): one short thread of its own.</summary>
    public static Task<bool> Sta(Func<bool> work)
    {
        var done = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var t = new Thread(() =>
        {
            try { done.TrySetResult(work()); }
            catch (Exception e) { done.TrySetException(e); }
        }) { IsBackground = true, Name = "Sahar hands" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
        return done.Task;
    }

    private static bool Open(string file) => Shell(file) > 32;

    /// <summary>ShellExecute «open»: its code (above 32 = opened).</summary>
    public static unsafe nint Shell(string file)
    {
        fixed (char* verb = "open")
        fixed (char* f = file)
            return Native.ShellExecute(0, verb, f, null, null, 1);
    }

    public static async Task<bool> LaunchAsync(StartApp app)
    {
        try
        {
            if (app.Entry is { } entry) return await entry.LaunchAsync();
            if (app.Shortcut is not { } file) return false;
            return await Sta(() => Open(file));
        }
        catch (Exception e) { Log.Write($"hands: launch failed ({e.GetType().Name})"); return false; }
    }
}

/// <summary>A running app's main window (its name only: the program's description or exe name, never a title).</summary>
internal sealed record RunningApp(string Name, uint Pid, nint Hwnd);

internal static unsafe class Apps
{
    /// <summary>The visible, unowned, not-tool, not-cloaked top-level windows of other programs (never hers).</summary>
    public static IReadOnlyList<RunningApp> Running()
    {
        var list = new List<RunningApp>();
        var names = new Dictionary<uint, string?>();
        uint self = (uint)Environment.ProcessId;
        int guard = 0;
        for (nint h = Native.GetTopWindow(0); h != 0 && guard++ < 4096; h = Native.GetWindow(h, 2 /* GW_HWNDNEXT */))
        {
            if (Native.IsWindowVisible(h) == 0 || HandsNative.GetWindow(h, 4 /* GW_OWNER */) != 0) continue;
            long ex = (long)Native.GetWindowLongPtr(h, -20);
            if ((ex & 0x80 /* WS_EX_TOOLWINDOW */) != 0) continue;
            if (Native.GetWindowTextLength(h) == 0) continue;   // only whether it has a title, never the title
            int cloaked = 0;
            if (Native.DwmGetWindowAttribute(h, 14 /* DWMWA_CLOAKED */, &cloaked, 4) == 0 && cloaked != 0) continue;
            uint pid;
            HandsNative.GetWindowThreadProcessId(h, &pid);
            if (pid == 0 || pid == self) continue;
            if (!names.TryGetValue(pid, out var name)) names[pid] = name = NameOf(pid);
            if (name is null) continue;
            list.Add(new RunningApp(name, pid, h));
        }
        return list;
    }

    private static string? NameOf(uint pid)
    {
        nint h = Native.OpenProcess(Native.PROCESS_QUERY_LIMITED_INFORMATION, 0, pid);
        if (h == 0) return null;
        string path;
        try
        {
            char* buffer = stackalloc char[1024];
            uint size = 1024;
            path = Native.QueryFullProcessImageName(h, 0, buffer, &size) != 0 ? new string(buffer, 0, (int)size) : "";
        }
        finally { Native.CloseHandle(h); }
        if (path.Length == 0) return null;
        var exe = Path.GetFileNameWithoutExtension(path);
        if (exe.StartsWith("Sahar.", StringComparison.OrdinalIgnoreCase) || exe.Equals("msedgewebview2", StringComparison.OrdinalIgnoreCase)) return null;
        return Describe(path) is { Length: > 0 } d ? d : exe;
    }

    /// <summary>The program file's own description («Telegram Desktop»), or "" when it has none.</summary>
    internal static string Describe(string path)
    {
        try
        {
            var d = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim();
            if (!string.IsNullOrEmpty(d) && d.Length <= 60) return d;
        }
        catch (Exception) { }
        return "";
    }

    /// <summary>Brings a window to the front (restored if minimized); true when it is in front now.</summary>
    public static bool Front(nint hwnd)
    {
        if (Native.IsIconic(hwnd) != 0) Native.ShowWindow(hwnd, 9 /* SW_RESTORE */);
        var fg = Native.GetForegroundWindow();
        uint fgThread = HandsNative.GetWindowThreadProcessId(fg, null), me = HandsNative.GetCurrentThreadId();
        bool attached = fgThread != 0 && fgThread != me && HandsNative.AttachThreadInput(me, fgThread, 1) != 0;
        try
        {
            HandsNative.BringWindowToTop(hwnd);
            Native.SetForegroundWindow(hwnd);
        }
        finally { if (attached) HandsNative.AttachThreadInput(me, fgThread, 0); }
        return Native.GetForegroundWindow() == hwnd;
    }
}

/// <summary>text.type and his dictation: text as Unicode key presses into the window in front (Enter for a new line).</summary>
internal static unsafe class Keyboard
{
    /// <summary>How many of its characters were written: it stops where <paramref name="window"/> is no longer in front.</summary>
    public static int Type(string text, nint window)
    {
        const int Piece = 32;
        var inputs = new List<HandsNative.INPUT>(Piece * 2);
        void Key(ushort vk, ushort scan, uint flags)
        {
            foreach (uint up in new uint[] { 0, HandsNative.KEYEVENTF_KEYUP })
                inputs.Add(new HandsNative.INPUT { Type = HandsNative.INPUT_KEYBOARD, Ki = new HandsNative.KEYBDINPUT { Vk = vk, Scan = scan, Flags = flags | up } });
        }
        for (int at = 0; at < text.Length; at += Piece)
        {
            if (Native.GetForegroundWindow() != window) return at;
            inputs.Clear();
            foreach (var ch in text.AsSpan(at, Math.Min(Piece, text.Length - at)))
            {
                if (ch == '\n') Key(0x0D, 0, 0);
                else if (ch == '\t') Key(0x09, 0, 0);
                else if (!char.IsControl(ch)) Key(0, ch, HandsNative.KEYEVENTF_UNICODE);
            }
            var arr = inputs.ToArray();
            if (arr.Length == 0) continue;
            fixed (HandsNative.INPUT* p = arr)
                if (HandsNative.SendInput((uint)arr.Length, p, sizeof(HandsNative.INPUT)) != arr.Length) return at;
            Thread.Sleep(5);
        }
        return text.Length;
    }
}

/// <summary>system.volume: the default speakers' master volume and mute (IAudioEndpointVolume, raw COM).</summary>
internal static unsafe class Speakers
{
    /// <summary>The volume after the change (0–100), or null when the speakers could not be reached.</summary>
    public static int? Apply(string op, int? level)
    {
        nint enumerator = 0, device = 0, volume = 0;
        try
        {
            HandsNative.CoInitializeEx(0, 2 /* COINIT_APARTMENTTHREADED */);
            var clsid = HandsNative.MMDeviceEnumerator;
            var iid = HandsNative.IMMDeviceEnumerator;
            if (HandsNative.CoCreateInstance(&clsid, 0, 0x17, &iid, &enumerator) < 0 || enumerator == 0) return null;
            var getDefault = (delegate* unmanaged[Stdcall]<nint, int, int, nint*, int>)Com.Slot(enumerator, 4);
            if (getDefault(enumerator, 0 /* eRender */, 0 /* eConsole */, &device) < 0 || device == 0) return null;
            var vid = HandsNative.IAudioEndpointVolume;
            var activate = (delegate* unmanaged[Stdcall]<nint, Guid*, uint, void*, nint*, int>)Com.Slot(device, 3);
            if (activate(device, &vid, 0x17, null, &volume) < 0 || volume == 0) return null;
            var setScalar = (delegate* unmanaged[Stdcall]<nint, float, Guid*, int>)Com.Slot(volume, 7);
            var getScalar = (delegate* unmanaged[Stdcall]<nint, float*, int>)Com.Slot(volume, 9);
            var setMute = (delegate* unmanaged[Stdcall]<nint, int, Guid*, int>)Com.Slot(volume, 14);
            float now = 0;
            getScalar(volume, &now);
            switch (op)
            {
                case "mute": setMute(volume, 1, null); break;
                case "unmute": setMute(volume, 0, null); break;
                case "up": setMute(volume, 0, null); setScalar(volume, Math.Min(1f, now + 0.1f), null); break;
                case "down": setScalar(volume, Math.Max(0f, now - 0.1f), null); break;
                case "set": setMute(volume, 0, null); setScalar(volume, Math.Clamp((level ?? 50) / 100f, 0f, 1f), null); break;
            }
            getScalar(volume, &now);
            return (int)Math.Round(now * 100);
        }
        catch (Exception) { return null; }
        finally
        {
            Com.Release(ref volume);
            Com.Release(ref device);
            Com.Release(ref enumerator);
        }
    }
}

/// <summary>system.brightness: the laptop panel (\\.\LCD's brightness IOCTLs), else a DDC/CI monitor (dxva2).</summary>
internal static unsafe class Screen
{
    public static bool Brightness(string op, int? level, nint nearWindow) => Panel(op, level) || External(op, level, nearWindow);

    private static int Target(string op, int now, int? level) => op switch
    {
        "up" => Math.Min(100, now + 10),
        "down" => Math.Max(0, now - 10),
        _ => Math.Clamp(level ?? now, 0, 100),
    };

    private static bool Panel(string op, int? level)
    {
        nint h = HandsNative.CreateFile(@"\\.\LCD", 0xC0000000 /* read|write */, 3, 0, 3 /* OPEN_EXISTING */, 0, 0);
        if (h == -1 || h == 0) return false;
        try
        {
            var levels = stackalloc byte[256];
            uint got = 0;
            if (HandsNative.DeviceIoControl(h, HandsNative.IOCTL_VIDEO_QUERY_SUPPORTED_BRIGHTNESS, null, 0, levels, 256, &got, 0) == 0 || got == 0) return false;
            var cur = stackalloc byte[3];
            uint got2 = 0;
            int now = HandsNative.DeviceIoControl(h, HandsNative.IOCTL_VIDEO_QUERY_DISPLAY_BRIGHTNESS, null, 0, cur, 3, &got2, 0) != 0 ? cur[1] : 50;
            int want = Target(op, now, level);
            byte best = levels[0];
            for (int i = 0; i < got; i++) if (Math.Abs(levels[i] - want) < Math.Abs(best - want)) best = levels[i];
            if (op == "up" && best <= now) for (int i = 0; i < got; i++) if (levels[i] > now) { best = levels[i]; break; }
            var set = stackalloc byte[3];
            set[0] = 3; set[1] = best; set[2] = best;   // DISPLAYPOLICY_BOTH, AC, DC
            return HandsNative.DeviceIoControl(h, HandsNative.IOCTL_VIDEO_SET_DISPLAY_BRIGHTNESS, set, 3, null, 0, &got, 0) != 0;
        }
        finally { HandsNative.CloseHandle(h); }
    }

    private static bool External(string op, int? level, nint nearWindow)
    {
        nint monitor = HandsNative.MonitorFromWindow(nearWindow, 2 /* MONITOR_DEFAULTTONEAREST */);
        uint count = 0;
        if (monitor == 0 || HandsNative.GetNumberOfPhysicalMonitorsFromHMONITOR(monitor, &count) == 0 || count == 0 || count > 8) return false;
        var monitors = stackalloc HandsNative.PHYSICAL_MONITOR[(int)count];
        if (HandsNative.GetPhysicalMonitorsFromHMONITOR(monitor, count, monitors) == 0) return false;
        try
        {
            bool any = false;
            for (int i = 0; i < count; i++)
            {
                uint min, cur, max;
                if (HandsNative.GetMonitorBrightness(monitors[i].Handle, &min, &cur, &max) == 0 || max <= min) continue;
                int pct = (int)((cur - min) * 100 / (max - min));
                int want = Target(op, pct, level);
                any |= HandsNative.SetMonitorBrightness(monitors[i].Handle, (uint)(min + (max - min) * want / 100)) != 0;
            }
            return any;
        }
        finally { HandsNative.DestroyPhysicalMonitors(count, monitors); }
    }
}
