using Sahar.Core.Settings;
using Sahar.Engine.Diagnostics;

namespace Sahar.Engine.Host;

/// <summary>
/// A hidden window for system messages plus the notification-area icon; its right-click menu is her Porcelain tray
/// menu (0.16, Surfaces.TrayMenu).
/// The icon re-adds itself when Explorer restarts (TaskbarCreated). Power and session-lock messages
/// arrive here too and are passed on.
/// </summary>
internal sealed unsafe class Tray : IWindowHandler, IDisposable
{
    public const string Tip = $"{Sahar.Core.HerName.Shown} · {Sahar.Core.HerName.Latin}";
    private const uint CallbackMessage = 0x8001;          // WM_APP + 1
    private const uint WM_POWERBROADCAST = 0x0218, WM_WTSSESSION_CHANGE = 0x02B1, WM_INPUT = 0x00FF,
        WM_QUERYENDSESSION = 0x0011, WM_ENDSESSION = 0x0016, RIDEV_INPUTSINK = 0x100;
    private const uint WM_CONTEXTMENU = 0x007B, WM_RBUTTONUP = 0x0205, NIN_SELECT = 0x0400, WM_LBUTTONUP = 0x0202;
    private const uint NIM_ADD = 0, NIM_MODIFY = 1, NIM_DELETE = 2, NIM_SETVERSION = 4;
    private const uint NIF_MESSAGE = 0x1, NIF_ICON = 0x2, NIF_TIP = 0x4, NIF_SHOWTIP = 0x80;

    private readonly uint _taskbarCreated;
    private readonly nint _icon;
    private bool _added;

    public nint Hwnd { get; }
    public event Action? HideHour;
    /// <summary>Explorer started again (TaskbarCreated): a new taskbar is on top of the band (0.14.1).</summary>
    public event Action? TaskbarCreated;
    /// <summary>A registered global hotkey was pressed (its id).</summary>
    public event Action<int>? HotkeyPressed;
    /// <summary>A key went down or up (its virtual-key code only; for the screenshot keys). Nothing is kept.</summary>
    public event Action<int, bool>? KeyChanged;

    /// <summary>RAWINPUT (x64): a 24-byte header, then RAWKEYBOARD { MakeCode, Flags, Reserved, VKey, Message, Extra }.</summary>
    private static (int Vk, bool Down)? ReadKey(nint lParam)
    {
        const uint RID_INPUT = 0x10000003;
        byte* buffer = stackalloc byte[64];
        uint size = 64;
        if (Native.GetRawInputData(lParam, RID_INPUT, buffer, &size, 24) == unchecked((uint)-1) || size < 24 + 12) return null;
        if (*(uint*)buffer != 1 /* RIM_TYPEKEYBOARD */) return null;
        ushort flags = *(ushort*)(buffer + 24 + 2), vk = *(ushort*)(buffer + 24 + 6);
        return (vk, (flags & 1 /* RI_KEY_BREAK */) == 0);
    }
    /// <summary>The clipboard changed (WM_CLIPBOARDUPDATE).</summary>
    public event Action? ClipboardChanged;
    /// <summary>The weather item: turn on (asks for a city) or off.</summary>
    public event Action? WeatherClicked;
    /// <summary>The city the weather is on for (null = off).</summary>
    public string? WeatherCity { get; set; }

    /// <summary>"فرجيني حركاتك" (start) or "وقّف العرض" (stop) was chosen.</summary>
    public event Action? ShowToggled;
    /// <summary>Her show is running (the menu item then stops it).</summary>
    public bool ShowRunning { get; set; }
    public event Action? ShowNow;
    public event Action<ActivityLevel>? ActivityChosen;
    /// <summary>The level shown as checked in the menu.</summary>
    public ActivityLevel Activity { get; set; } = ActivityLevel.Medium;
    public event Action? Quit;
    /// <summary>«إعداداتي»: the settings app (0.12), shown only while it can be opened (hidden, not greyed out).</summary>
    public event Action? SettingsClicked;
    public Func<bool> SettingsAvailable { get; set; } = () => false;
    /// <summary>"مين أنا؟": she asks your name and whether you are a man or a woman again.</summary>
    public event Action? WhoAmI;
    /// <summary>27/12 «افحصي حالك».</summary>
    public event Action? SelfCheck;
    /// <summary>«دوّر على تحديث»: look for a newer version now.</summary>
    public event Action? CheckUpdate;
    /// <summary>0.15 T7 «ابعت سجلّي»: her logs in a zip on the Desktop.</summary>
    public event Action? SendLog;
    /// <summary>0.15 T8 «اسمح بتصويرها»: her windows in screen recordings, or not (the check shows it).</summary>
    public event Action? CaptureToggled;
    public bool AllowCapture { get; set; }
    public event Action? PowerChanged;
    public event Action<bool>? SessionLocked;
    /// <summary>Windows is shutting down, logging off or restarting for an update.</summary>
    public event Action? EndSession;
    private long _lastKeyTick;

    /// <summary>Time since the last real key press anywhere (Raw Input: a timestamp, never which key).</summary>
    public TimeSpan SinceKeyboard => _lastKeyTick == 0 ? TimeSpan.MaxValue : TimeSpan.FromMilliseconds(Environment.TickCount64 - _lastKeyTick);

    public Tray()
    {
        fixed (char* name = "TaskbarCreated") _taskbarCreated = Native.RegisterWindowMessage(name);
        Hwnd = Win.Create(this, Native.WS_EX_TOOLWINDOW, Native.WS_POPUP, default, "Sahar tray");
        Native.WTSRegisterSessionNotification(Hwnd, 0 /* this session */);
        var keyboard = new RAWINPUTDEVICE { UsagePage = 1, Usage = 6, Flags = RIDEV_INPUTSINK, HwndTarget = Hwnd };
        if (Native.RegisterRawInputDevices(&keyboard, 1, (uint)sizeof(RAWINPUTDEVICE)) == 0) Log.Write("keyboard raw input not registered");
        nint app = AppIcon();
        _icon = app != 0 ? app : MakeIcon();
        IconFromResource = app != 0;
        if (app == 0) Log.Write("tray icon: drawn (no icon resource in the exe)");
        Add();
        if (Native.AddClipboardFormatListener(Hwnd) == 0) Log.Write("clipboard listener not added");
    }

    private void Add()
    {
        var d = Data();
        d.UFlags = NIF_MESSAGE | NIF_ICON | NIF_TIP | NIF_SHOWTIP;
        d.UCallbackMessage = CallbackMessage;
        d.HIcon = _icon;
        Copy(TipText, d.SzTip, 128);
        // After a real Explorer restart the icon is gone and NIM_ADD works; if it still exists, refresh it.
        _added = Native.ShellNotifyIcon(NIM_ADD, &d) != 0 || Native.ShellNotifyIcon(NIM_MODIFY, &d) != 0;
        d.UVersion = 4;
        Native.ShellNotifyIcon(NIM_SETVERSION, &d);
        Log.Write(_added ? "tray icon added" : "tray icon not added (no taskbar yet?)");
    }

    /// <summary>Where Explorer shows the icon (or its overflow), or null when Explorer does not know it.</summary>
    public RECT? IconRect()
    {
        var id = new NOTIFYICONIDENTIFIER { CbSize = (uint)sizeof(NOTIFYICONIDENTIFIER), HWnd = Hwnd, UID = 1 };
        RECT r;
        return Native.Shell_NotifyIconGetRect(&id, &r) >= 0 ? r : null;
    }

    private NOTIFYICONDATAW Data() => new() { CbSize = (uint)sizeof(NOTIFYICONDATAW), HWnd = Hwnd, UID = 1 };

    /// <summary>The tooltip now: her name, and the update's last line under it (0.15.0 T6).</summary>
    public string TipText { get; private set; } = Tip;

    /// <summary>0.15.0 T6: the update's line under her name in the tooltip ("" or null: her name only). Kept when
    /// Explorer restarts.</summary>
    public void Status(string? line)
    {
        TipText = Sahar.Core.Update.UpdateText.Tip(line);
        if (!_added) return;
        var d = Data();
        d.UFlags = NIF_TIP | NIF_SHOWTIP;
        Copy(TipText, d.SzTip, 128);
        Native.ShellNotifyIcon(NIM_MODIFY, &d);
    }

    /// <summary>0.15.0 T6: a quiet tray notification (no sound; Windows holds it in quiet hours), for an answer you
    /// asked for while she is hidden and her bubble cannot be seen.</summary>
    public void Notify(string text)
    {
        if (!_added) return;
        const uint NIF_INFO = 0x10, NIIF_NOSOUND = 0x10, NIIF_RESPECT_QUIET_TIME = 0x80;
        var d = Data();
        d.UFlags = NIF_INFO;
        d.DwInfoFlags = NIIF_NOSOUND | NIIF_RESPECT_QUIET_TIME;
        Copy(text, d.SzInfo, 256);
        Copy(Tip, d.SzInfoTitle, 64);
        Native.ShellNotifyIcon(NIM_MODIFY, &d);
        Log.Write("tray: notification shown");
    }

    private static void Copy(string text, char* to, int size)
    {
        int n = Math.Min(text.Length, size - 1);
        text.AsSpan(0, n).CopyTo(new Span<char>(to, size));
        to[n] = '\0';
    }

    public nint? OnMessage(nint hwnd, uint msg, nuint wParam, nint lParam)
    {
        if (msg == _taskbarCreated && _taskbarCreated != 0)
        {
            Add();
            TaskbarCreated?.Invoke();
            return 0;
        }
        switch (msg)
        {
            case CallbackMessage:
                uint ev = (uint)(lParam & 0xFFFF);
                if (ev is WM_CONTEXTMENU or WM_RBUTTONUP) ShowMenu();
                else if (ev is NIN_SELECT or WM_LBUTTONUP) ShowNow?.Invoke();   // a click on the icon brings her back
                return 0;
            case 0x0312:   // WM_HOTKEY
                HotkeyPressed?.Invoke((int)wParam);
                return 0;
            case 0x031D:   // WM_CLIPBOARDUPDATE
                ClipboardChanged?.Invoke();
                return 0;
            case WM_INPUT:
                _lastKeyTick = Environment.TickCount64;
                if (KeyChanged is { } keys && ReadKey(lParam) is { } k) keys(k.Vk, k.Down);
                return null;   // DefWindowProc cleans up the input
            case WM_QUERYENDSESSION:
                Log.Write("session: ending");
                return 1;
            case WM_ENDSESSION:
                Log.Write(wParam != 0 ? "session: end" : "session: end cancelled");
                if (wParam != 0) EndSession?.Invoke();
                return 0;
            case WM_POWERBROADCAST:
                if (wParam == 4) Log.Write("power: suspend");                       // PBT_APMSUSPEND
                else if (wParam is 7 or 0x12) Log.Write("power: resume");           // PBT_APMRESUMESUSPEND / RESUMEAUTOMATIC
                PowerChanged?.Invoke();
                return 1;
            case WM_WTSSESSION_CHANGE:
                if (wParam == 7) SessionLocked?.Invoke(true);        // WTS_SESSION_LOCK
                else if (wParam == 8) SessionLocked?.Invoke(false);  // WTS_SESSION_UNLOCK
                return 0;
        }
        return null;
    }

    /// <summary>0.16: right-click opens her Porcelain tray menu (a surface) just above the icon, not a Windows menu
    /// (owner ruling 9: one language, her look). The point is the icon's top centre (the cursor when Explorer does not say).</summary>
    public event Action<System.Numerics.Vector2>? MenuAsked;
    /// <summary>«الحكي» and «الدرج» (0.16).</summary>
    public event Action? ChatClicked;
    public event Action? DrawerClicked;

    private void ShowMenu()
    {
        var p = Native.CursorPos();
        var at = new System.Numerics.Vector2(p.X, p.Y);
        if (IconRect() is { } r && r.Right > r.Left) at = new System.Numerics.Vector2((r.Left + r.Right) / 2f, r.Top);
        MenuAsked?.Invoke(at);
    }

    private const uint MF_STRING = 0, MF_SEPARATOR = 0x800, TPM_RETURNCMD = 0x100, TPM_RIGHTBUTTON = 0x2, TPM_BOTTOMALIGN = 0x20,
        TPM_LAYOUTRTL = 0x8000;

    /// <summary>Review C2: the items of her native fallback menu (when the surface host is not there): settings (when it
    /// can open), hide for an hour, quit — so she can always be closed.</summary>
    public IReadOnlyList<(string Id, string Label)> FallbackItems(bool english)
    {
        var items = new List<(string, string)>();
        if (SettingsAvailable()) items.Add(("settings", english ? "Settings" : Sahar.Core.Settings.Address.ToYou("إعداداتي")));
        items.Add(("hide", english ? "Hide for an hour" : Sahar.Core.Settings.Address.ToYou("خبّيني ساعة")));
        items.Add(("quit", english ? $"Quit {Sahar.Core.HerName.Latin}" : $"سكّري {Sahar.Core.HerName.Pet}"));
        return items;
    }

    /// <summary>Review C2: the plain Windows menu at <paramref name="at"/>, used only while her surface host is not
    /// connected. Blocks in its own loop until he picks or dismisses; the pick goes through <see cref="Pick"/>.</summary>
    public void ShowFallbackMenu(System.Numerics.Vector2 at, bool english)
    {
        var items = FallbackItems(english);
        nint menu = Native.CreatePopupMenu();
        try
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Id == "quit") Native.AppendMenu(menu, MF_SEPARATOR, 0, null);
                fixed (char* t = items[i].Label) Native.AppendMenu(menu, MF_STRING, (nuint)(i + 1), t);
            }
            Native.SetForegroundWindow(Hwnd);   // so a click away closes it
            Log.Write("tray: fallback menu");
            int cmd = Native.TrackPopupMenu(menu, TPM_RETURNCMD | TPM_RIGHTBUTTON | TPM_BOTTOMALIGN | (english ? 0 : TPM_LAYOUTRTL),
                (int)at.X, (int)at.Y, 0, Hwnd, 0);
            Native.PostMessage(Hwnd, 0 /* WM_NULL */, 0, 0);
            if (cmd >= 1 && cmd <= items.Count) Pick(items[cmd - 1].Id);
        }
        finally { Native.DestroyMenu(menu); }
    }

    /// <summary>A tray-menu item (a click in the menu, or the pipe in test mode).</summary>
    public bool Pick(string item)
    {
        switch (item)
        {
            case "calm": ActivityChosen?.Invoke(ActivityLevel.Calm); return true;
            case "medium": ActivityChosen?.Invoke(ActivityLevel.Medium); return true;
            case "lively": ActivityChosen?.Invoke(ActivityLevel.Lively); return true;
            case "hide": HideHour?.Invoke(); return true;
            case "folder": OpenFolder(); return true;
            case "show": ShowToggled?.Invoke(); return true;
            case "weather": WeatherClicked?.Invoke(); return true;
            case "who": WhoAmI?.Invoke(); return true;
            case "check": SelfCheck?.Invoke(); return true;
            case "update": CheckUpdate?.Invoke(); return true;
            case "chat": ChatClicked?.Invoke(); return true;
            case "drawer": DrawerClicked?.Invoke(); return true;
            case "quit": Quit?.Invoke(); return true;
            case "send-log": SendLog?.Invoke(); return true;
            case "capture": CaptureToggled?.Invoke(); return true;
            case "settings" when SettingsAvailable(): SettingsClicked?.Invoke(); return true;
            default: return false;
        }
    }

    /// <summary>Opens %LocalAppData%\Sahar (where engine.log lives) in Explorer, so the log is easy to send.</summary>
    private static void OpenFolder()
    {
        try
        {
            Directory.CreateDirectory(Log.Folder);
            fixed (char* verb = "open")
            fixed (char* path = Log.Folder)
                if (Native.ShellExecute(0, verb, path, null, null, 1 /* SW_SHOWNORMAL */) <= 32) Log.Write("open folder failed");
        }
        catch (Exception e) { Log.Write($"open folder failed: {Sahar.Core.Diagnostics.LogRules.Kind(e)}"); }
    }

    /// <summary>The app icon (tools/art/app_icon.py) at the small-icon size for this DPI: the exe's icon group
    /// (the C# compiler names it 32512), or 0.</summary>
    private static nint AppIcon()
    {
        const int SM_CXSMICON = 49, SM_CYSMICON = 50;
        return Native.LoadImage(Native.GetModuleHandle(null), 32512, 1 /* IMAGE_ICON */,
            Native.GetSystemMetrics(SM_CXSMICON), Native.GetSystemMetrics(SM_CYSMICON), 0);
    }

    /// <summary>The tray shows the app icon (test mode reports it); false = the drawn fallback.</summary>
    public bool IconFromResource { get; }

    /// <summary>Fallback when the exe has no icon: a lavender Sahar-coloured disc with two eyes.</summary>
    private static nint MakeIcon()
    {
        const int n = 32;
        var header = new BITMAPINFOHEADER { BiSize = (uint)sizeof(BITMAPINFOHEADER), BiWidth = n, BiHeight = -n, BiPlanes = 1, BiBitCount = 32 };
        void* bits;
        nint color = Native.CreateDIBSection(0, &header, 0, &bits, 0, 0);
        var px = (uint*)bits;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float dx = x + 0.5f - 16, dy = y + 0.5f - 16;
                float d = MathF.Sqrt(dx * dx + dy * dy);
                float a = Math.Clamp(14.5f - d, 0, 1);
                uint r = 0xF1, g = 0xEC, b = 0xFF;                       // Calm mid
                if (d > 9) { r = 0xC9; g = 0xB8; b = 0xFF; }              // Calm bud ring
                bool eye = (MathF.Abs(dx + 4.5f) < 1.6f || MathF.Abs(dx - 4.5f) < 1.6f) && MathF.Abs(dy) < 2.6f;
                if (eye) { r = 0x2A; g = 0x23; b = 0x50; }
                uint alpha = (uint)(a * 255);
                px[y * n + x] = (alpha << 24) | (r << 16) | (g << 8) | b;
            }
        nint mask = Native.CreateBitmap(n, n, 1, 1, null);
        var info = new ICONINFO { FIcon = 1, HbmMask = mask, HbmColor = color };
        nint icon = Native.CreateIconIndirect(&info);
        Native.DeleteObject(mask);
        Native.DeleteObject(color);
        return icon;
    }

    public void Dispose()
    {
        if (_added)
        {
            var d = Data();
            Native.ShellNotifyIcon(NIM_DELETE, &d);
        }
        Native.WTSUnRegisterSessionNotification(Hwnd);
        Native.DestroyIcon(_icon);
    }
}
