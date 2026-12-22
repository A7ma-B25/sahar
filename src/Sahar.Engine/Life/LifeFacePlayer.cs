using Sahar.Core.Brain;
using Sahar.Core.Life;
using Sahar.Engine.Diagnostics;
using Sahar.Engine.Host;
using Windows.System;

namespace Sahar.Engine.Life;

/// <summary>
/// 0.25 «حياتها»: her life faces (the owner's sheets E3 #51–75, E4 #91–99) on her. Every 2 s it reads the moment
/// (<see cref="Read"/>) and asks Core <see cref="LifeFaces"/>: a moment (an occasion, the time of day, the weather, a song
/// that ended) shows for its seconds — only while no event's face is showing — and is written in the day's diary
/// (faces.json, keys and dates only); what plays in front of him (a video, a game, a podcast, reading) is her face while it
/// lasts, below her heart's. Occasions give her heart «occasion» (joy and love). Off in test mode (a test asks for a
/// face by name). Logs the face's key only.
/// </summary>
internal sealed class LifeFacePlayer : IDisposable
{
    private readonly Director _director;
    private readonly DispatcherQueueTimer _timer;
    private readonly string _path;
    private readonly FaceDiary _diary;
    private string? _moment, _sticky;
    private DateTimeOffset _momentUntil;
    private DateTimeOffset? _musicSince, _songEndedAt;
    private bool _songEnded;

    /// <summary>The moment now (null: none); the brain's events still come first (Director).</summary>
    public Func<LifeNow?> Read { get; set; } = () => null;
    public Action<string> Feel { get; set; } = _ => { };
    public bool Enabled { get; set; } = true;

    public LifeFacePlayer(DispatcherQueue ui, Director director, string path, DateOnly? firstDay)
    {
        _director = director;
        _path = path;
        var json = Sahar.Core.Tools.HeldFile.Read(path, out _unread);
        if (_unread) Log.Write("faces.json could not be read: kept as it is, not saved over this run");
        _diary = FaceDiary.FromJson(json);
        if (_diary.Since is null) { _diary.Since = firstDay ?? DateOnly.FromDateTime(DateTime.Now); Save(); }
        director.Posted += OnPosted;
        director.LifeMoment = () => _moment;
        director.LifeSticky = () => _sticky;
        _timer = ui.CreateTimer();
        _timer.Interval = TimeSpan.FromSeconds(2);
        _timer.IsRepeating = true;
        _timer.Tick += (_, _) => Safe(Tick);
        _timer.Start();
    }

    public DateOnly? Since => _diary.Since;
    public string? Moment => _moment;
    public string? Sticky => _sticky;

    private static void Safe(Action a)
    {
        try { a(); }
        catch (Exception e) { Log.Write($"life faces error: {Sahar.Core.Diagnostics.LogRules.Describe(e)}"); }
    }

    /// <summary>Sheet E3 #74: music that played a minute or more and stopped — at most once in 10 minutes.</summary>
    private void OnPosted(EventKind k)
    {
        var now = DateTimeOffset.Now;
        if (k == EventKind.Music) _musicSince ??= now;
        else if (k == EventKind.MusicStop)
        {
            if (_musicSince is { } since && now - since >= TimeSpan.FromMinutes(1) &&
                (_songEndedAt is not { } last || now - last >= TimeSpan.FromMinutes(10))) _songEnded = true;
            _musicSince = null;
        }
    }

    private void Tick()
    {
        var now = DateTimeOffset.Now;
        if (_moment is not null && now >= _momentUntil)
        {
            _moment = null;
            _director.Refresh();
        }
        if (!Enabled) { SetSticky(null); return; }
        if (Read() is not { } n) { SetSticky(null); return; }
        if (_songEnded) n = n with { Media = n.Media with { SongEnded = true } };
        // What plays in front of him, on its own (a pending moment never hides it).
        var sticky = LifeFaces.Pick(n with { Active = false, FirstHello = false, Media = n.Media with { SongEnded = false } }, _diary);
        SetSticky(sticky is { Sticky: true } ? sticky.Key : null);
        if (_moment is not null || !_director.OwnFace) return;   // one at a time; never over an event's face
        if (LifeFaces.Pick(n, _diary) is { Sticky: false } f)
        {
            if (f.Key == "song-ended") { _songEnded = false; _songEndedAt = now; }
            Show(f, now);
        }
    }

    private void Show(LifeFace f, DateTimeOffset now)
    {
        _moment = f.Key;
        _momentUntil = now + TimeSpan.FromSeconds(f.Seconds);
        _diary.Mark(f.Key, DateOnly.FromDateTime(now.Date));
        Save();
        Log.Write($"life face: {f.Key}");
        if (f.Heart is { } ev) Feel(ev);
        _director.Refresh();
    }

    /// <summary>Sheet E4 #99: her very first hello (once ever), as she asks his name.</summary>
    public void FirstHello()
    {
        if (_diary.Ever("first-hello")) return;
        Show(new LifeFace("first-hello", LifeFaces.HelloSeconds, LifeFaces.HeartEvent), DateTimeOffset.Now);
    }

    /// <summary>Test mode: one face by name for some seconds (never written in the diary).</summary>
    public bool Force(string key, float seconds)
    {
        if (Array.IndexOf(LifeFaces.Keys, key) < 0 && Array.IndexOf(LifeFaces.ShowOnly, key) < 0) return false;
        _moment = key;
        _momentUntil = DateTimeOffset.Now + TimeSpan.FromSeconds(Math.Clamp(seconds, 1, 60));
        _director.Refresh();
        return true;
    }

    private void SetSticky(string? key)
    {
        if (key == _sticky) return;
        _sticky = key;
        if (key is not null) Log.Write($"life face: {key} (while it lasts)");
        _director.Refresh();
    }

    /// <summary>1أ: held by another program at her start: it stays as it is until her next one.</summary>
    private readonly bool _unread;

    private void Save()
    {
        if (_unread) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path + ".tmp", _diary.ToJson());
            File.Move(_path + ".tmp", _path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Write($"faces.json not saved: {e.GetType().Name}"); }
    }

    public void Dispose()
    {
        _timer.Stop();
        _director.Posted -= OnPosted;
    }
}
