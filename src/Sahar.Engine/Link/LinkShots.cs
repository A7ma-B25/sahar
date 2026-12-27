using System.Diagnostics;
using System.Runtime.InteropServices;
using Sahar.Core.Imaging;

namespace Sahar.Engine.Link;

/// <summary>
/// 0.21 «باب Claude» sahar_screenshot (spec §4): a PNG of one of her own windows only — her stage (body and menu), the
/// chat window and the settings window of her own Sahar.Settings.exe — drawn by the window itself (PrintWindow with
/// PW_RENDERFULLCONTENT), never read from the screen, so nothing of the desktop or another app is in it. Kept in memory;
/// never written to disk.
/// </summary>
internal static unsafe partial class LinkShots
{
    private const uint PW_RENDERFULLCONTENT = 0x2;
    public const string SurfaceClass = "SaharSurface", SettingsClass = "SaharSettingsWindow", ChatTitle = Sahar.Core.HerName.Pet;

    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool PrintWindow(nint hwnd, nint hdc, uint flags);
    [LibraryImport("gdi32.dll")] private static partial nint CreateCompatibleDC(nint hdc);
    [LibraryImport("gdi32.dll")] private static partial int DeleteDC(nint hdc);

    /// <summary>The PNG of <paramref name="hwnd"/>, or null (gone, hidden, empty, too big).</summary>
    public static byte[]? Capture(nint hwnd)
    {
        if (hwnd == 0 || Native.IsWindow(hwnd) == 0 || Native.IsWindowVisible(hwnd) == 0) return null;
        RECT r;
        if (Native.GetWindowRect(hwnd, &r) == 0) return null;
        int w = r.Right - r.Left, h = r.Bottom - r.Top;
        if (w <= 0 || h <= 0 || w > 8192 || h > 8192) return null;
        var screen = Native.GetDC(0);
        var dc = CreateCompatibleDC(screen);
        var info = new BITMAPINFOHEADER { BiSize = (uint)sizeof(BITMAPINFOHEADER), BiWidth = w, BiHeight = -h, BiPlanes = 1, BiBitCount = 32 };
        void* bits;
        var bmp = Native.CreateDIBSection(dc, &info, 0, &bits, 0, 0);
        try
        {
            if (bmp == 0 || bits == null) return null;
            var old = Native.SelectObject(dc, bmp);
            bool ok = PrintWindow(hwnd, dc, PW_RENDERFULLCONTENT);
            Native.SelectObject(dc, old);
            if (!ok) return null;
            var span = new Span<byte>(bits, w * h * 4);
            // A window drawn without alpha (GDI) leaves it 0 everywhere: then it is opaque.
            bool anyAlpha = false;
            for (int i = 3; i < span.Length; i += 4) if (span[i] != 0) { anyAlpha = true; break; }
            if (!anyAlpha) for (int i = 3; i < span.Length; i += 4) span[i] = 255;
            return Png.FromBgra(w, h, span);
        }
        finally
        {
            if (bmp != 0) Native.DeleteObject(bmp);
            DeleteDC(dc);
            Native.ReleaseDC(0, screen);
        }
    }

    private const uint WM_COPYDATA = 0x004A, SMTO_ABORTIFHUNG = 0x0002, SMTO_BLOCK = 0x0001;
    private const nint PageQuery = 0x5A2;   // the settings app's «which page is drawn?» (HostWindow)

    [StructLayout(LayoutKind.Sequential)]
    private struct COPYDATASTRUCT { public nint DwData; public uint CbData; public nint LpData; }

    [LibraryImport("user32.dll", EntryPoint = "SendMessageTimeoutW")]
    private static partial nint SendMessageTimeout(nint hwnd, uint msg, nint wParam, nint lParam, uint flags, uint timeoutMs, out nint result);

    /// <summary>0.21 review I5: the page the settings window draws now, asked of the window itself (null: none, drawing,
    /// no answer within 500 ms, or not one of the pages).</summary>
    public static string? SettingsPage(nint hwnd)
    {
        if (hwnd == 0) return null;
        var cd = new COPYDATASTRUCT { DwData = PageQuery };
        if (SendMessageTimeout(hwnd, WM_COPYDATA, 0, (nint)(&cd), SMTO_ABORTIFHUNG | SMTO_BLOCK, 500, out nint r) == 0) return null;
        var pages = Sahar.Core.Settings.SettingsBridge.Pages;
        return r >= 1 && r <= pages.Count ? pages[(int)r - 1] : null;
    }

    /// <summary>A top-level window of class <paramref name="cls"/> (and title, if given) whose process runs
    /// <paramref name="exe"/> — her own settings/surface host, never a look-alike of another program.</summary>
    public static nint FindOwned(string cls, string? title, string exe)
    {
        nint after = 0;
        for (int guard = 0; guard < 64; guard++)
        {
            nint h;
            fixed (char* c = cls)
            fixed (char* t = title)
                h = Native.FindWindowEx(0, after, c, title is null ? null : t);
            if (h == 0) return 0;
            after = h;
            uint pid;
            Native.GetWindowThreadProcessId(h, &pid);
            try
            {
                using var p = Process.GetProcessById((int)pid);
                if (string.Equals(p.MainModule?.FileName, exe, StringComparison.OrdinalIgnoreCase)) return h;
            }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        }
        return 0;
    }
}
