using Sahar.Core.Activities;
using Sahar.Core.Art;
using Sahar.Core.Life;
using Sahar.Core.Settings;
using Sahar.Engine.Diagnostics;
using Windows.Graphics.Imaging;
using Windows.Media.Control;
using Windows.System;

namespace Sahar.Engine.Activities;

/// <summary>
/// Music (spec 0.13 §2): Windows' media sessions by their events (sessions, properties, playback, timeline; WinRT
/// calls off the UI thread), the most recently playing one that is not a video, its cover decoded at 64×64 for the tag
/// and the halo colour, the card's controls, and lyrics only after you said yes. Logs say "playing / paused / none".
/// </summary>
internal sealed class MediaSource
{
    private readonly DispatcherQueue _ui;
    private readonly ActivityHub _hub;
    private readonly Func<SaharSettings> _settings;
    private readonly Action<Func<SaharSettings, SaharSettings>> _save;
    private readonly string _lyricsDir;
    private readonly Dictionary<string, DateTimeOffset> _lastPlaying = [];
    private readonly HashSet<GlobalSystemMediaTransportControlsSession> _hooked = [];
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private Song? _song;
    private string? _logged;
    private LyricsView _lyricsView = LyricsView.Off;
    private IReadOnlyList<(TimeSpan At, string Line)> _lines = [];
    private string? _lyricsFor;
    private int _refreshGen;

    private sealed record Song(string Key, string Title, string Artist, string Album, string App, Pixels? Cover, Rgba? Colour, bool Playing,
        TimeSpan Position, DateTimeOffset Updated, TimeSpan End, DateTimeOffset? PausedAt);

    public MediaSource(DispatcherQueue ui, ActivityHub hub, Func<SaharSettings> settings, Action<Func<SaharSettings, SaharSettings>> save, string lyricsDir)
    {
        _ui = ui;
        _hub = hub;
        _settings = settings;
        _save = save;
        _lyricsDir = lyricsDir;
        hub.Pressed += (id, a) => Safe(() => { if (a?.Id == "music" || id.StartsWith("music-", StringComparison.Ordinal) || id.StartsWith("lyrics", StringComparison.Ordinal)) Press(id); });
        hub.CoverOf = a => a.Id == "music" && _song is { } s ? (s.Cover, s.Colour) : (null, null);
        _tick = ui.CreateTimer();
        _tick.Interval = TimeSpan.FromSeconds(1);
        _tick.Tick += (_, _) => Safe(Tick);
        // 0.17.2: the one media manager (Senses.MediaSessions) for her music sense too.
        Senses.MediaSessions.Manager.ContinueWith(task =>
        {
            if (task.Result is not { } m) { Log.Write("music: media controls unavailable"); return; }
            _manager = m;
            _manager.SessionsChanged += (_, _) => Changed();
            _manager.CurrentSessionChanged += (_, _) => Changed();
            Changed();
        }, TaskScheduler.Default);
    }

    private readonly DispatcherQueueTimer _tick;
    private volatile bool _listening, _tagOn;

    /// <summary>0.17.2: her music sense runs (sessions' events read) unless he hid her; the tag, its 1 s redraw and the
    /// cover only with «الموسيقى» on. <see cref="SessionsSeen"/> (music, video, browser) feeds her dance and quiet.</summary>
    public void Run(bool listening, bool tagOn)
    {
        bool was = _listening;
        _listening = listening;
        _tagOn = tagOn && listening;
        if (_tagOn) _tick.Start(); else { _tick.Stop(); Hide(); }
        if (listening && !was) Changed();
    }

    /// <summary>On the UI thread after each refresh: is music, a video, or a browser playing (no names).</summary>
    public event Action<bool, bool, bool>? SessionsSeen;

    /// <summary>Music is playing now (her headphones and sway, 0.13 §1.5).</summary>
    public bool Playing => _song is { Playing: true };
    /// <summary>0.25 (sheet E3 #71): what plays is a podcast (its words or its app; read in memory only).</summary>
    public bool PodcastPlaying => _song is { Playing: true } s && Sahar.Core.Life.PodcastHint.Is(s.Title, s.Artist, s.Album, s.App);
    /// <summary>The cover's colour, for her halo (null without a cover).</summary>
    public Rgba? Colour => _song?.Colour;
    public event Action? PlayingChanged;

    /// <summary>Events come many times a second while media plays: one refresh per 1 s quiet spell (0.17.2: was 300 ms),
    /// none while he hid her.</summary>
    private void Changed()
    {
        if (!_listening) return;
        Perf.Count("media.event");
        int n = Interlocked.Increment(ref _changes);
        Task.Delay(1000).ContinueWith(_ => { if (Volatile.Read(ref _changes) == n) _ = RefreshAsync(); }, TaskScheduler.Default);
    }

    private int _changes;

    /// <summary>Off the UI thread: every session's state, the pick, and the picked one's song.</summary>
    private async Task RefreshAsync()
    {
        int gen = Interlocked.Increment(ref _refreshGen);
        long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
        try
        {
            if (_manager is null || !_listening) return;
            var sessions = _manager.GetSessions().ToList();
            var infos = new List<SessionInfo>();
            var now = DateTimeOffset.Now;
            foreach (var s in sessions)
            {
                Hook(s);
                var info = s.GetPlaybackInfo();
                string app = s.SourceAppUserModelId ?? "";
                bool playing = info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
                lock (_lastPlaying) { if (playing) _lastPlaying[app] = now; }
                DateTimeOffset last;
                lock (_lastPlaying) last = _lastPlaying.GetValueOrDefault(app, DateTimeOffset.MinValue);
                infos.Add(new SessionInfo(app, playing, info?.PlaybackType == Windows.Media.MediaPlaybackType.Video, MediaEdges.IsBrowser(app), last));
            }
            bool anyMusic = infos.Any(i => i.Playing && !i.Video && !i.Browser), anyVideo = infos.Any(i => i.Playing && i.Video && !i.Browser),
                anyBrowser = infos.Any(i => i.Playing && i.Browser);
            _ui.TryEnqueue(() => Safe(() => SessionsSeen?.Invoke(anyMusic, anyVideo, anyBrowser)));
            int pick = MediaNow.Pick(infos);
            if (pick < 0) { _ui.TryEnqueue(() => Safe(() => Apply(null, null))); return; }
            var session = sessions[pick];
            var props = await session.TryGetMediaPropertiesAsync().AsTask();
            var timeline = session.GetTimelineProperties();
            string title = props?.Title ?? "", artist = props?.Artist ?? "", album = props?.AlbumTitle ?? "";
            string key = $"{infos[pick].App}\n{artist}\n{title}";
            Pixels? cover = _song?.Key == key ? _song.Cover : null;
            Rgba? colour = _song?.Key == key ? _song.Colour : null;
            if (cover is null && _tagOn && props?.Thumbnail is { } thumb)
            {
                try
                {
                    using var stream = await thumb.OpenReadAsync().AsTask();
                    var decoder = await BitmapDecoder.CreateAsync(stream).AsTask();
                    var data = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied,
                        new BitmapTransform { ScaledWidth = 64, ScaledHeight = 64, InterpolationMode = BitmapInterpolationMode.Fant },
                        ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage).AsTask();
                    var bytes = data.DetachPixelData();
                    cover = new Pixels(bytes, 64, 64);
                    colour = MediaNow.CoverColourOrNull(bytes);
                }
                catch (Exception e) { Log.Write($"music: cover not read ({e.GetType().Name})"); }
            }
            bool isPlaying = infos[pick].Playing;
            var song = new Song(key, title, artist, album, MediaNow.AppLabel(infos[pick].App), cover, colour, isPlaying,
                timeline?.Position ?? TimeSpan.Zero, timeline?.LastUpdatedTime ?? now, timeline?.EndTime ?? TimeSpan.Zero, null);
            if (gen != Volatile.Read(ref _refreshGen)) return;   // a newer refresh is on its way
            _ui.TryEnqueue(() => Safe(() => Apply(session, song)));
        }
        catch (Exception e) { Log.Write($"music: refresh failed ({e.GetType().Name})"); }
        finally { Perf.Counters.Time("media.refresh", System.Diagnostics.Stopwatch.GetElapsedTime(t0).TotalMilliseconds); }
    }

    private void Hook(GlobalSystemMediaTransportControlsSession s)
    {
        lock (_hooked)
        {
            if (!_hooked.Add(s)) return;
        }
        s.MediaPropertiesChanged += (_, _) => Changed();
        s.PlaybackInfoChanged += (_, _) => Changed();
        s.TimelinePropertiesChanged += (_, _) => { if (_lyricsView == LyricsView.Lines) Changed(); };   // 0.17.2: only for the lyrics' place
    }

    private void Apply(GlobalSystemMediaTransportControlsSession? session, Song? song)
    {
        bool wasPlaying = Playing;
        if (song is not null && _song is { } old && old.Key == song.Key && !song.Playing)
            song = song with { PausedAt = old.PausedAt ?? (old.Playing ? DateTimeOffset.Now : old.PausedAt) };
        else if (song is { Playing: false, PausedAt: null }) song = song with { PausedAt = DateTimeOffset.Now };
        _session = session;
        _song = song is { Title.Length: > 0 } ? song : null;
        var state = _song is null ? "none" : _song.Playing ? "playing" : "paused";
        if (state != _logged) { _logged = state; Log.Write($"music: session {state}"); }
        if (_song?.Key != _lyricsFor) { _lines = []; _lyricsFor = null; if (_lyricsView != LyricsView.Asking) _lyricsView = LyricsView.Off; }
        Show();
        PlayingChanged?.Invoke();   // playing, or a new cover (her halo): the listeners check what changed
    }

    private void Show()
    {
        if (_song is not { } s || !_tagOn) { Hide(); return; }
        var now = DateTimeOffset.Now;
        if (!s.Playing && s.PausedAt is { } at && !MediaNow.KeepPaused(at, now, _settings().MusicPausedKeep)) { Hide(); return; }
        var pos = MediaNow.Position(s.Position, s.Updated, now, s.Playing, s.End);
        float? progress = s.End > TimeSpan.Zero ? (float)(pos / s.End) : null;
        var a = s.Playing
            ? new Activity("music", ActivityKind.Music, s.Title, null, "notes", progress)
            : new Activity("music", ActivityKind.MusicPaused, s.Title, ActivityText.Paused, "notes");
        _hub.Set(a, Card);
        _shown = true;
    }

    /// <summary>Takes down only the tag this source hung (never another «music», e.g. a test's).</summary>
    private void Hide()
    {
        if (!_shown) return;
        _shown = false;
        _hub.Remove("music");
    }

    private bool _shown;

    private CardData? Card()
    {
        if (_song is not { } s) return null;
        var now = DateTimeOffset.Now;
        var pos = MediaNow.Position(s.Position, s.Updated, now, s.Playing, s.End);
        var (prev, line) = _lyricsView == LyricsView.Lines ? Lrc.At(_lines, pos) : (null, null);
        return new CardData(CardKind.Music, Music: new MusicCard(s.Title, s.Artist, s.App, s.Cover, s.Colour, s.Playing, pos, s.End, _lyricsView, prev, line));
    }

    private void Tick()
    {
        if (_song is null) return;
        Show();
        _hub.CardChanged();
    }

    private void Press(string id)
    {
        var s = _settings();
        switch (id)
        {
            case "music-prev": Control(x => x.TrySkipPreviousAsync()); break;
            case "music-next": Control(x => x.TrySkipNextAsync()); break;
            case "music-toggle": Control(x => x.TryTogglePlayPauseAsync()); break;
            case "lyrics":
                if (_lyricsView is LyricsView.Lines or LyricsView.Loading or LyricsView.None) _lyricsView = LyricsView.Off;
                else if (!s.LyricsConsented) _lyricsView = LyricsView.Asking;   // the inline question first (spec 0.13 §2)
                else
                {
                    if (!s.LyricsEnabled) _save(x => x with { LyricsEnabled = true });
                    Fetch();
                }
                break;
            case "lyrics-yes":
                _save(x => x with { LyricsEnabled = true, LyricsConsented = true });
                Log.Write("music: lyrics allowed");
                Fetch();
                break;
            case "lyrics-no":
                _lyricsView = LyricsView.Off;
                break;
        }
        _hub.CardChanged();
    }

    private void Control(Func<GlobalSystemMediaTransportControlsSession, Windows.Foundation.IAsyncOperation<bool>> op)
    {
        if (_session is not { } session) return;
        Task.Run(async () =>
        {
            try { await op(session).AsTask(); }
            catch (Exception e) { Log.Write($"music: control failed ({e.GetType().Name})"); }
        });
    }

    private void Fetch()
    {
        if (_song is not { } song) return;
        var s = _settings();   // read after the save above: the client still refuses without both switches
        _lyricsView = LyricsView.Loading;
        _lyricsFor = song.Key;
        var client = new LyricsClient(new HttpClientHandler(), _lyricsDir, () => Sahar.Core.Jobs.WebRule.NetAllowed(_settings()));
        client.GetAsync(song.Title, song.Artist, song.Album, song.End, s.LyricsEnabled, s.LyricsConsented).ContinueWith(t =>
        {
            _ui.TryEnqueue(() => Safe(() =>
            {
                if (_lyricsFor != song.Key) return;
                var r = t.IsCompletedSuccessfully ? t.Result : LyricsResult.Of(LyricsStatus.Failed);
                Log.Write($"music: lyrics {r.Status}");
                _lines = r.Lines;
                _lyricsView = r.Status == LyricsStatus.Found ? LyricsView.Lines : LyricsView.None;
                _hub.CardChanged();
            }));
        }, TaskScheduler.Default);
    }

    private static void Safe(Action a)
    {
        try { a(); }
        catch (Exception e) { Log.Error("music", e); }
    }
}
