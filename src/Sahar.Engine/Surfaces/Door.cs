using Sahar.Core.Geometry;
using Sahar.Core.Surfaces;
using Sahar.Engine.Diagnostics;
using Sahar.Engine.Host;
using Windows.System;

namespace Sahar.Engine.Surfaces;

/// <summary>
/// The door (piece 1 of the first scene, approved 2026-12-31): he touches her, she opens, and he is inside her; she brings
/// herself back on Esc, on a touch, when he goes to another window, or when a face needs him. The page draws her where she
/// stands, says "open" and only then is her own drawing taken away; it says "home" when she stands there again and only then
/// does hers come back, so she is never gone and never twice. Whatever goes wrong ends in the same place: she is on his screen.
/// </summary>
internal sealed class Door : IDisposable
{
    public const string Surface = "door";
    private readonly SurfaceClient _client;
    private readonly Func<RectF> _body;
    private readonly Action<bool> _away;
    /// <summary>The way back takes two seconds: past this the page hangs, and hers comes back without it.</summary>
    private static readonly TimeSpan HomeBy = TimeSpan.FromSeconds(8);
    private readonly DispatcherQueueTimer _wait, _watch, _late;
    private RectF _stood;
    private int _seq;
    private bool _inside, _busy, _quiet;
    private string _mood = "calm";

    /// <summary>Test mode: a touch in any other stage opens nothing.</summary>
    public bool Enabled { get; set; } = true;
    /// <summary>Another thing of hers is on (her card, a panel, a game, hidden): a touch is only a touch.</summary>
    public Func<bool> Blocked { get; set; } = () => false;
    /// <summary>Her brain is working: the page draws 20 pictures a second, not 30.</summary>
    public Func<bool> Busy { get; set; } = () => false;
    /// <summary>How she is, in her heart's own word: what she does inside follows it.</summary>
    public Func<string> Mood { get; set; } = () => "calm";
    /// <summary>She must be quiet (the call to prayer, a call, do not disturb): her world makes no sound.</summary>
    public Func<bool> Quiet { get; set; } = () => false;
    /// <summary>Asked for (true) and over (false): she stays where she is meanwhile.</summary>
    public event Action<bool>? OpenChanged;
    public bool IsOpen { get; private set; }

    /// <param name="away">True: her own drawing goes (the page's is there). False: hers comes back.</param>
    public Door(DispatcherQueue ui, SurfaceClient client, Func<RectF> body, Action<bool> away)
    {
        _client = client;
        _body = body;
        _away = away;
        _wait = ui.CreateHeldTimer();
        _wait.IsRepeating = false;
        _wait.Tick += (_, _) => Open();
        _late = ui.CreateHeldTimer();
        _late.IsRepeating = false;
        _late.Interval = HomeBy;
        _late.Tick += (_, _) => { if (IsOpen) Log.Write("door: the page never came home"); Close(); };
        _watch = ui.CreateHeldTimer();
        _watch.Interval = TimeSpan.FromSeconds(1);
        _watch.Tick += (_, _) => { if (Busy() != _busy || Mood() != _mood || Quiet() != _quiet) Tell(b => b.B("busy", _busy = Busy()).S("mood", _mood = Mood()).B("quiet", _quiet = Quiet())); };
    }

    /// <summary>He touched her. <paramref name="wait"/>: a second click may still mean her menu.</summary>
    public void Touched(TimeSpan wait)
    {
        if (!Enabled || IsOpen || !_client.Connected || Blocked()) return;
        if (wait <= TimeSpan.Zero) { Open(); return; }
        _wait.Interval = wait;
        _wait.Start();
    }

    /// <summary>The second click came: it was not for the door.</summary>
    public void NotNow() => _wait.Stop();

    public void Open()
    {
        if (IsOpen || Blocked()) return;
        IsOpen = true;
        OpenChanged?.Invoke(true);
        var body = _stood = _body();
        var mon = Senses.Monitors.At(new System.Numerics.Vector2(body.X + body.Width / 2, body.Y + body.Height / 2));
        var (x, y, size) = DoorPlacement.Drawing(body, mon.BoundsF, mon.DpiScale);
        _busy = Busy();
        _mood = Mood();
        _quiet = Quiet();
        int seq = 0;
        seq = _client.Show(Surface, "door", "full", new JModel().N("x", x).N("y", y).N("size", size).B("busy", _busy).S("mood", _mood).B("quiet", _quiet), body, e => Heard(seq, e));
        _seq = seq;
        _watch.Start();
    }

    /// <summary>She brings herself back (the page plays it, then says "home").</summary>
    public void Leave()
    {
        if (!IsOpen) return;
        if (!_inside) { Close(); return; }   // still loading: nothing was taken over yet
        Tell(b => b.B("leave", true));
        _late.Start();
    }

    /// <summary>At once, without the way back (she is told to hide, or she is quitting).</summary>
    public void Close()
    {
        if (!IsOpen) return;
        _client.Hide(Surface, _seq);
        Over();
    }

    private void Tell(Func<JModel, JModel> say) => _client.Update(Surface, _seq, say(new JModel()));

    private void Heard(int seq, SurfaceEvent e)
    {
        if (seq != _seq) return;
        switch (e.Kind)
        {
            case "open" when IsOpen && !_inside:
                // While the page was reading her world he may have dragged her, or opened something of hers.
                var now = _body();
                if (Blocked() || MathF.Abs(now.X - _stood.X) + MathF.Abs(now.Y - _stood.Y) > now.Width / 10) { Close(); break; }
                _inside = true;
                _away(true);
                break;
            case "leaving": _late.Start(); break;
            case "home" when IsOpen:
                Over();   // hers first, then the window goes: she is never gone for a moment
                _client.Hide(Surface, seq);
                break;
            case "lost": Log.Write("door: her world could not be drawn"); break;
            case "closed" or "failed": Over(); break;
        }
    }

    private void Over()
    {
        if (!IsOpen) return;
        IsOpen = false;
        _watch.Stop();
        _late.Stop();
        if (_inside) { _inside = false; _away(false); }
        OpenChanged?.Invoke(false);
    }

    public string Describe() => $"open={(IsOpen ? "true" : "false")} inside={(_inside ? "true" : "false")}";

    public void Dispose() { _wait.Stop(); _watch.Stop(); _late.Stop(); }
}
