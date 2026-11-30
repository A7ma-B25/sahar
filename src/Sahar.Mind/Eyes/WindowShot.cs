using System.Runtime.InteropServices;
using Sahar.Core.Imaging;

namespace Sahar.Mind.Eyes;

/// <summary>
/// 0.24 her eyes: one picture of one window — the one the engine checked and named — drawn by the window itself
/// (PrintWindow with PW_RENDERFULLCONTENT), so nothing of the desktop or another window is in it; made small at once and
/// kept in memory only (the full-size pixels never leave the GDI bitmap, which is freed before this returns). Null when
/// the window is gone, hidden, minimized, cloaked, no longer in front, empty or too big.
/// </summary>
internal static unsafe partial class WindowShot
{
    private const uint PW_RENDERFULLCONTENT = 0x2;
    private const int DWMWA_CLOAKED = 14;
    private static readonly nint PerMonitorV2 = -4;   // DPI_AWARENESS_CONTEXT_PER_MONITOR_AWARE_V2

    [StructLayout(LayoutKind.Sequential)] private struct RECT { public int Left, Top, Right, Bottom; }
    [StructLayout(LayoutKind.Sequential)]
    private struct BITMAPINFOHEADER
    {
        public uint BiSize; public int BiWidth, BiHeight; public ushort BiPlanes, BiBitCount; public uint BiCompression, BiSizeImage;
        public int BiXPelsPerMeter, BiYPelsPerMeter; public uint BiClrUsed, BiClrImportant;
    }

    [LibraryImport("user32.dll")] private static partial nint GetForegroundWindow();
    [LibraryImport("user32.dll")] private static partial int IsWindow(nint hwnd);
    [LibraryImport("user32.dll")] private static partial int IsWindowVisible(nint hwnd);
    [LibraryImport("user32.dll")] private static partial int IsIconic(nint hwnd);
    [LibraryImport("user32.dll")] private static partial int GetWindowRect(nint hwnd, RECT* r);
    [LibraryImport("user32.dll")] private static partial nint GetDC(nint hwnd);
    [LibraryImport("user32.dll")] private static partial int ReleaseDC(nint hwnd, nint dc);
    [LibraryImport("user32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static partial bool PrintWindow(nint hwnd, nint hdc, uint flags);
    [LibraryImport("user32.dll")] private static partial nint SetThreadDpiAwarenessContext(nint context);
    [LibraryImport("gdi32.dll")] private static partial nint CreateCompatibleDC(nint hdc);
    [LibraryImport("gdi32.dll")] private static partial int DeleteDC(nint hdc);
    [LibraryImport("gdi32.dll")] private static partial nint CreateDIBSection(nint hdc, BITMAPINFOHEADER* info, uint usage, void** bits, nint section, uint offset);
    [LibraryImport("gdi32.dll")] private static partial nint SelectObject(nint hdc, nint obj);
    [LibraryImport("gdi32.dll")] private static partial int DeleteObject(nint obj);
    [LibraryImport("dwmapi.dll")] private static partial int DwmGetWindowAttribute(nint hwnd, int attribute, void* value, int size);

    public enum Miss { None, Gone, Moved, Hidden, Empty }

    /// <summary>The window, made to fit <paramref name="maxSide"/>; <paramref name="miss"/> says why not.
    /// <paramref name="front"/>: it must still be the window in front (a glance; «شو عالشاشة؟» asked from her own chat
    /// names the window he was in front of just before).</summary>
    public static ThumbImage? Take(nint hwnd, int maxSide, bool front, out Miss miss)
    {
        miss = Miss.None;
        if (hwnd == 0 || IsWindow(hwnd) == 0) { miss = Miss.Gone; return null; }
        if (front && GetForegroundWindow() != hwnd) { miss = Miss.Moved; return null; }   // he moved on: never another window
        int cloaked = 0;
        if (IsWindowVisible(hwnd) == 0 || IsIconic(hwnd) != 0 || (DwmGetWindowAttribute(hwnd, DWMWA_CLOAKED, &cloaked, 4) == 0 && cloaked != 0))
        { miss = Miss.Hidden; return null; }
        var old = SetThreadDpiAwarenessContext(PerMonitorV2);   // real pixels, whatever this process's own awareness
        try
        {
            RECT r;
            if (GetWindowRect(hwnd, &r) == 0) { miss = Miss.Gone; return null; }
            int w = r.Right - r.Left, h = r.Bottom - r.Top;
            if (w < 16 || h < 16 || w > 8192 || h > 8192) { miss = Miss.Empty; return null; }
            var screen = GetDC(0);
            var dc = CreateCompatibleDC(screen);
            var info = new BITMAPINFOHEADER { BiSize = (uint)sizeof(BITMAPINFOHEADER), BiWidth = w, BiHeight = -h, BiPlanes = 1, BiBitCount = 32 };
            void* bits;
            var bmp = CreateDIBSection(dc, &info, 0, &bits, 0, 0);
            try
            {
                if (bmp == 0 || bits == null) { miss = Miss.Empty; return null; }
                var prev = SelectObject(dc, bmp);
                bool ok = PrintWindow(hwnd, dc, PW_RENDERFULLCONTENT);
                SelectObject(dc, prev);
                if (!ok) { miss = Miss.Empty; return null; }
                var span = new Span<byte>(bits, w * h * 4);
                bool any = false;
                for (int i = 0; i < span.Length; i += 4 * 97) if ((span[i] | span[i + 1] | span[i + 2]) != 0) { any = true; break; }
                if (!any) { miss = Miss.Empty; return null; }   // a black picture: nothing was drawn
                return Thumb.Downscale(span, w, h, maxSide);
            }
            finally
            {
                if (bmp != 0) DeleteObject(bmp);
                DeleteDC(dc);
                ReleaseDC(0, screen);
            }
        }
        finally { if (old != 0) SetThreadDpiAwarenessContext(old); }
    }
}
