using System.Diagnostics;
using System.Globalization;
using System.Text;

namespace Sahar.Core.Link;

/// <summary>0.21.1: what one try at her link pipe found (Sahar.Link's side).</summary>
public enum LinkDial { Ok, Missing, Busy, Untrusted }

/// <summary>
/// 0.21.1 (the owner's laptop: Claude's app and its cloud bridge each started a Sahar.Link, and the later ones were told
/// «مسكّر» while the door was open): within one call Sahar.Link tries the pipe again for up to ~5 s; the last answer says
/// why it failed. An untrusted pipe is not tried again. A dial that throws counts as no pipe — never an exit.
/// </summary>
public static class LinkRetry
{
    public static readonly TimeSpan Budget = TimeSpan.FromSeconds(5), Step = TimeSpan.FromMilliseconds(250);

    public static async Task<LinkDial> RunAsync(Func<CancellationToken, Task<LinkDial>> dial, TimeSpan budget, TimeSpan step, CancellationToken ct)
    {
        var clock = Stopwatch.StartNew();
        while (true)
        {
            LinkDial r;
            try { r = await dial(ct); }
            catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested) { r = LinkDial.Missing; }
            if (r is LinkDial.Ok or LinkDial.Untrusted) return r;
            if (clock.Elapsed + step > budget) return r;
            await Task.Delay(step, ct);
        }
    }
}

/// <summary>
/// 0.21.1: the clients of her link pipe, engine side. The newest connection wins: when a new client connects while one
/// is served, the old one is handed back to be dropped and the new one is served — never two at once. The end of a
/// dropped client is not a leave (no «Claude طلع», no sign off); a real leave turns the sign off only after
/// <see cref="LeaveDebounce"/> without a new client.
/// </summary>
public sealed class LinkClients<T> where T : class
{
    public static TimeSpan LeaveDebounce { get; } = TimeSpan.FromSeconds(2);
    private readonly Lock _lock = new();
    private T? _served;

    public T? Served { get { lock (_lock) return _served; } }

    /// <summary>A client connected: it is served now; the one served before (to drop), or null.</summary>
    public T? Arrived(T client)
    {
        lock (_lock)
        {
            var old = _served;
            _served = client;
            return ReferenceEquals(old, client) ? null : old;
        }
    }

    /// <summary>A client's connection ended: true only when it was the served one (a real leave).</summary>
    public bool Left(T client)
    {
        lock (_lock)
        {
            if (!ReferenceEquals(_served, client)) return false;
            _served = null;
            return true;
        }
    }

    /// <summary>The door closed: the served client (to drop), and nobody is served.</summary>
    public T? Clear()
    {
        lock (_lock)
        {
            var old = _served;
            _served = null;
            return old;
        }
    }
}

/// <summary>One of her own top-level windows, as sahar_windows reports it (screen px).</summary>
public sealed record LinkWindow(string Role, int X, int Y, int Width, int Height, bool Visible, byte Alpha, uint ExStyle,
    int Z = -1, bool Disabled = false, bool UnderCursor = false, int CardWidth = 0, int CardHeight = 0);

/// <summary>0.23 bug 13 (clicks blocked on other apps — diagnose with the owner, no guessed fix): where the pointer is,
/// whose top-level window is under it and in front (hers by role, anyone else's only as «other»: nothing of it is read),
/// and how many windows of other apps lie above her topmost one that takes the mouse.</summary>
public sealed record LinkProbe(int CursorX, int CursorY, string Under, string Foreground, int OthersAboveHers, int TopLevelSeen);

/// <summary>
/// 0.21.1 sahar_windows (read): which of her own windows take the mouse — to find the one that blocks clicks on other apps.
/// Roles come from her own fixed titles (engine) or window classes (her settings/surface host and its WebView2): never
/// another window's title, never another app's window.
/// </summary>
public static class LinkWindows
{
    public const uint Transparent = 0x20, Layered = 0x80000, Topmost = 0x8, NoActivate = 0x8000000;
    public const int Max = 80;

    private static readonly Dictionary<string, string> EngineTitles = new(StringComparer.Ordinal)
    {
        ["Sahar"] = "overlay", ["Sahar spare"] = "overlay-spare", ["Sahar input"] = "input-body", ["Sahar input bubble"] = "input-bubble",
        ["Sahar input tag"] = "input-tag", ["Sahar menu"] = "menu", ["Sahar chat"] = "chat-field", ["Sahar game"] = "game",
        ["Sahar tray"] = "tray", ["Sahar knock"] = "knock",
    };

    /// <param name="proc">engine | settings (her Sahar.Settings.exe: settings window, surfaces) | webview (its msedgewebview2).</param>
    public static string Role(string proc, string? title, string? cls) => proc switch
    {
        "engine" when title is not null && EngineTitles.TryGetValue(title, out var r) => r,
        "engine" => "engine:" + Clean(cls),
        "settings" when cls == "SaharSettingsWindow" => "settings",
        "settings" when cls == "SaharSurface" => "surface",
        "settings" => "settings:" + Clean(cls),
        _ => "webview2:" + Clean(cls),
    };

    private static string Clean(string? cls)
    {
        var b = new StringBuilder();
        foreach (char c in cls ?? "")
            if (char.IsAsciiLetterOrDigit(c) || c is '_' or '.' or '-' or ':') { b.Append(c); if (b.Length >= 40) break; }
        return b.Length > 0 ? b.ToString() : "?";
    }

    public static bool TakesMouse(LinkWindow w) => w.Visible && (w.ExStyle & Transparent) == 0 && w.Alpha > 0 && w.Width > 0 && w.Height > 0;

    /// <summary>Bug 1: a visible surface whose hit area (its rect, or its region once it has one) is larger than its card:
    /// the transparent shadow margin takes clicks meant for the app under it.</summary>
    public static bool SurfaceOverhang(LinkWindow w, int cardWidth, int cardHeight) =>
        w.Role == "surface" && TakesMouse(w) && (w.Width > cardWidth || w.Height > cardHeight);

    public static string Line(LinkWindow w)
    {
        var flags = new List<string>();
        if ((w.ExStyle & Transparent) != 0) flags.Add("TRANSPARENT");
        if ((w.ExStyle & Layered) != 0) flags.Add("LAYERED");
        if ((w.ExStyle & Topmost) != 0) flags.Add("TOPMOST");
        if ((w.ExStyle & NoActivate) != 0) flags.Add("NOACTIVATE");
        string B(bool b) => b ? "true" : "false";
        var line = string.Create(CultureInfo.InvariantCulture,
            $"{w.Role} rect={w.X},{w.Y},{w.Width}x{w.Height} visible={B(w.Visible)} alpha={w.Alpha} flags={(flags.Count > 0 ? string.Join('|', flags) : "-")} mouse={B(TakesMouse(w))}");
        // 0.23 bug 13: its place in the z-order, whether it is disabled, whether the pointer is over it.
        if (w.Z >= 0) line += string.Create(CultureInfo.InvariantCulture, $" z={w.Z}");
        if (w.Disabled) line += " disabled=true";
        if (w.UnderCursor) line += " cursor=inside";
        if (w.CardWidth > 0 && SurfaceOverhang(w, w.CardWidth, w.CardHeight)) line += " overhang=true";
        return line;
    }

    /// <summary>A header, then the windows that take the mouse first (visible before hidden), at most <see cref="Max"/>.</summary>
    public static string Text(IReadOnlyList<LinkWindow> windows, LinkProbe? probe = null)
    {
        var sorted = windows.OrderByDescending(TakesMouse).ThenByDescending(w => w.Visible).Take(Max).ToList();
        var b = new StringBuilder(string.Create(CultureInfo.InvariantCulture, $"windows: {windows.Count} (take the mouse: {windows.Count(TakesMouse)})"));
        if (probe is { } p)
        {
            b.Append('\n').Append(string.Create(CultureInfo.InvariantCulture,
                $"cursor={p.CursorX},{p.CursorY} under={p.Under} foreground={p.Foreground} others-above-her={p.OthersAboveHers} top-level={p.TopLevelSeen}"));
            var covering = windows.Where(w => TakesMouse(w) && w.UnderCursor).Select(w => w.Role).ToList();
            b.Append('\n').Append("hers-under-cursor=").Append(covering.Count > 0 ? string.Join(',', covering) : "-");
        }
        foreach (var w in sorted) b.Append('\n').Append(Line(w));
        return b.ToString();
    }
}
