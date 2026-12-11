using System.Globalization;
using Sahar.Core.Jobs;
using Sahar.Core.Mind;
using Sahar.Core.Mind.Download;
using Sahar.Core.Mind.Learn;
using Sahar.Core.Mind.Learn.Readers;
using Sahar.Core.Mind.Life;
using Sahar.Core.Mind.Memory;
using Sahar.Core.Mind.Protocol;
using Sahar.Core.Mind.Runtime;
using Sahar.Core.Settings;

namespace Sahar.Mind.Learn;

/// <summary>
/// 0.28 «مهاراتي» in her Mind: her library, her skills, the reading and the study. The engine says when (<c>life</c> op study);
/// reading runs here in the background, outside a turn (a chat never starts an hour of listening over) — only pictures and
/// scanned pages need her brain and are read inside the study. Each helper file is said with its size before it comes.
/// Sends <c>learn</c>: say (a line of hers), reading (a reading began: the engine may pause it), read (it ended, with «busy»
/// when it could not be kept), progress. Logs codes and counts.
/// </summary>
internal sealed class StudyHost : IDisposable
{
    private readonly Action<MindMsg> _send;
    private readonly Func<ILlm> _llm;
    private readonly Func<LifeContext> _context;
    private readonly bool _testMode;
    private readonly CancellationTokenSource _quit = new();
    private readonly SourceReader _reader;
    private readonly PageFetcher _pages;
    private readonly HelperFile _embedFile, _ytDlp;
    private readonly EmbedHost _embed;
    private readonly Voice.WhisperHost _ear = new();   // her study's own: «سحر» never waits behind a recording
    private readonly object _gate = new();
    private Task _reading = Task.CompletedTask, _studying = Task.CompletedTask, _fetching = Task.CompletedTask;
    private (string Id, CancellationTokenSource Cts)? _read;
    private readonly HashSet<string> _started = new(StringComparer.Ordinal);   // «عم أدرس» said once

    public StudyHost(Action<MindMsg> send, Func<ILlm> llm, Func<LifeContext> context,
        Func<byte[], CancellationToken, Task<string?>> look, bool testMode)
    {
        (_send, _llm, _context, _testMode) = (send, llm, context, testMode);
        var test = TestHosts.FromEnvironment(testMode);
        _pages = new PageFetcher(PageFetcher.CreateHandler(PageFetcher.SystemResolve, test), PageFetcher.SystemResolve, test);
        var dl = new Downloader(new SocketsHttpHandler { AllowAutoRedirect = false }, () => DateTimeOffset.Now, FreeBytes);
        HelperFile Helper(HelperPin pin, string folder) => new(pin, folder, (p, progress, ct) => dl.RunResumingAsync(p, progress, ct, HelperFile.Patience), p => Say("announce", LearnText.Announce(p)), () => DateTimeOffset.Now);
        _embedFile = Helper(HelperPin.Embedding, MindPaths.Models);
        _ytDlp = Helper(HelperPin.YtDlp, Path.Combine(MindPaths.Runtime, "tools"));
        _embed = new EmbedHost(_embedFile, testMode, _quit.Token);
        _reader = new SourceReader(_pages, _ear, look, async ct =>
            _testMode ? null : await _ytDlp.EnsureAsync(null, ct) == "ok" ? _ytDlp.FullPath : null);
        if (Library.Sweep() is > 0 and var n) MindLog.Write(FormattableString.Invariant($"learn: swept {n}"));
    }

    public Library Library { get; } = Library.Open(MindPaths.Learn, KeyWrap.Default);

    public SkillStore Skills { get; } = SkillStore.Open(MindPaths.Learn, KeyWrap.Default, () => DateTimeOffset.Now, JournalStore.Open(MindPaths.Life, KeyWrap.Default));

    /// <summary>2هـ-1: what each page she reads is told to (its raw text scanned and counted; it changes nothing).</summary>
    public Action<Sahar.Core.Security.InboundScan, string>? PageSeen { set => _pages.Seen = value; }

    /// <summary>Reading or fetching: she does not leave under it.</summary>
    public bool Busy => !_reading.IsCompleted || !_fetching.IsCompleted;

    private void Say(string kind, string line) => _send(new MindMsg { T = "learn", Op = "say", Kind = kind, Text = line });

    /// <summary>His page changed something, or «محلي فقط» was turned on: a reading of what he deleted, or of a link, stops.</summary>
    public void Poke()
    {
        StopRead();
        Begin();
    }

    private void StopRead()
    {
        lock (_gate)
            if (_read is { } r && (Library.Find(r.Id) is not { } s || Waits(s))) r.Cts.Cancel();
    }

    /// <summary>0.32.0 «محلي فقط» as it is now; settings that cannot be read count as on.</summary>
    private static bool LocalOnly => WebRule.LocalOnlyNow(SettingsStore.DefaultPath) != false;

    private static bool Waits(Source s) => StudyRunner.WaitsForNet(s, localOnly: true) && LocalOnly;   // the file is read only for a link

    /// <summary>0.30 a page he watches: the same walls as a page he gave her to study; only fingerprints of its lines go back.</summary>
    public async Task LookAsync(string id, string url)
    {
        string? marks = null;
        try
        {
            if (!LocalOnly && UrlGuard.PublicHost(url) && await _pages.HtmlAsync(url, _quit.Token) is { } html) marks = Sahar.Core.Mind.Initiative.WatchRules.Marks(ArticleText.From(html).Text);
        }
        catch (Exception e) when (e is not OutOfMemoryException) { MindLog.Write($"watch: {e.GetType().Name}"); }
        _send(new MindMsg { T = "watch", Id = id, Ok = marks is { Length: > 0 }, Data = marks });
    }

    /// <summary>His game, his film, a call or a low battery: the reading waits (a recording goes on where it stopped).</summary>
    public void Pause()
    {
        lock (_gate)
            if (_read is { } r) { MindLog.Write("learn: reading waits"); r.Cts.Cancel(); }
    }

    /// <summary>On «hello» and whenever his page changed something: pieces that still have no vector get theirs.</summary>
    public void Begin()
    {
        lock (_gate)
        {
            if (!_fetching.IsCompleted || _testMode) return;
            _fetching = Task.Run(async () =>
            {
                try
                {
                    if (!Library.All().Any(s => s.Done > 0 && Library.Unindexed(s.Id).Count > 0)) return;
                    if (!_embed.Ready && LocalOnly) return;   // 0.32.0: no download
                    if (!_embed.Ready && await _embedFile.EnsureAsync(null, _quit.Token) is var got && got != "ok") { MindLog.Write($"learn: search model {got}"); return; }
                    await Runner(_ => Task.FromResult(ReadResult.Bad(ReadCode.Unreadable))).IndexAsync(_quit.Token);
                }
                catch (OperationCanceledException) { }
                catch (Exception e) { MindLog.Write($"learn: index failed ({e.GetType().Name})"); }
            });
        }
    }

    /// <summary>A link from his chat: into her library (a page's own title names it once it is read). Her answer.</summary>
    public string Add(string link)
    {
        var code = Library.GiveLink(link, DateTimeOffset.Now);
        MindLog.Write($"learn: link {code}");
        if (code == "already") return LearnText.AlreadyThere;
        if (code != Library.Given) return LearnText.NotKept;
        _send(new MindMsg { T = "learn", Op = "added" });   // the engine looks at once
        return LearnText.Added(new Uri(link).Host);
    }

    private static bool Waiting(Source s) => s.State is SourceState.Queued or SourceState.Studying;

    /// <summary>She may study it now: a link waits while «محلي فقط» is on (it stays in the queue, never failed).</summary>
    private static bool Open(Source s) => Waiting(s) && !Waits(s);

    /// <summary>Needs her brain to be read: a picture, or a PDF whose text is missing.</summary>
    private static bool ByEyes(Source s) => s.Kind == SourceKind.Picture || (s.Kind == SourceKind.Pdf && s.Problem == ReadCode.Scanned);

    /// <summary>One study, as far as it goes before something else needs her. The reply ends the engine's job.</summary>
    public async Task<MindMsg> StudyAsync(MindMsg req, Func<CancellationToken, Task> warm, CancellationToken ct)
    {
        MindMsg Done(bool ok, string? error = null) => new()
        {
            T = "life-done", Id = req.Id, Op = "study", Ok = ok, Error = error,
            Data = "{\"left\":" + Library.All().Count(Open).ToString(CultureInfo.InvariantCulture) + "}",
        };
        StopRead();   // a link, if «محلي فقط» was turned on meanwhile
        var all = Library.All();
        var open = all.Where(Open).ToList();
        if (open.Count == 0) return all.Any(Waiting) ? Done(false, "local-only") : Done(true);   // never «ok, next» over a link that waits
        FetchSearchModel();
        foreach (var s in open.Where(s => s.Chunks == 0 && !ByEyes(s)).Take(1)) Read(s);
        if (open.FirstOrDefault(s => s.Chunks > 0 || ByEyes(s)) is not { } now) return Done(false, "reading");
        if (First(now.Id)) Say("started", LearnText.Started(now.Label));
        var study = Runner((s, c) => s.Kind == SourceKind.Pdf ? _reader.ScanAsync(s.Ref, Pages(s, inStudy: true), c) : _reader.ReadAsync(s, Pages(s, inStudy: true), c), warm).RunAsync(now.Id, ct);
        _studying = study;
        var o = await study;
        End(now.Id, o.Code, o.Quiz);
        // only her brain's own failure, or a disk that keeps nothing, rests the queue: one bad file never holds the next back
        return Done(o.Code is not (LifeRunner.BadOutput or StudyRunner.Busy), o.Code == StudyRunner.Busy ? "not-kept" : o.Code == LifeRunner.BadOutput ? o.Code : null);
    }

    private bool First(string id)
    {
        lock (_started) return _started.Add(id);
    }

    private Kept Pages(Source s, bool inStudy) => new(() => Library.ReadSoFar(s.Id), parts =>
    {
        Library.SetReadSoFar(s.Id, parts);
        if (inStudy) Progress(s, StudyRunner.Reading);   // a page took a minute: she is alive
    }, minutes => { if (minutes > 3) Say("listening", LearnText.Listening(s.Label, minutes)); });

    private StudyRunner Runner(Func<Source, CancellationToken, Task<ReadResult>> read, Func<CancellationToken, Task>? warm = null) =>
        new(_llm(), _embed.Study, Library, Skills, read, _context, Random.Shared, Progress, MindLog.Write) { Warm = warm };

    private StudyRunner Runner(Func<Source, Task<ReadResult>> read) => Runner((s, _) => read(s));

    private void Progress(Source s, string phase) => _send(new MindMsg
    {
        T = "learn", Op = "progress", Phase = phase,
        Data = FormattableString.Invariant($"{{\"done\":{s.Done},\"total\":{s.Chunks}}}"),
    });

    private void End(string id, string code, int? quiz)
    {
        if (code is "gone" or StudyRunner.Busy) return;
        var label = Library.Find(id)?.Label ?? "";
        lock (_started) _started.Remove(id);
        Say(code == "ok" ? "done" : "failed", code == "ok" ? LearnText.Done(label, quiz ?? 0) : LearnText.Failed(label, code));
    }

    /// <summary>The search model, once, in the background: a study never waits for it.</summary>
    private void FetchSearchModel()
    {
        lock (_gate)
        {
            if (_testMode || !_fetching.IsCompleted) return;
            _fetching = Task.Run(async () =>
            {
                try
                {
                    if (_embed.Ready || LocalOnly) return;   // 0.32.0 «محلي فقط»: no download
                    var r = await _embedFile.EnsureAsync(null, _quit.Token);
                    MindLog.Write($"learn: search model {r}");
                    if (r == "ok") await Runner(_ => Task.FromResult(ReadResult.Bad(ReadCode.Unreadable))).IndexAsync(_quit.Token);
                }
                catch (Exception e) when (e is OperationCanceledException or IOException or HttpRequestException or UnauthorizedAccessException) { MindLog.Write($"learn: search model stopped ({e.GetType().Name})"); }
            });
        }
    }

    private void Read(Source s)
    {
        lock (_gate)
        {
            if (!_reading.IsCompleted) return;
            var cts = CancellationTokenSource.CreateLinkedTokenSource(_quit.Token);
            _read = (s.Id, cts);
            _reading = Task.Run(async () =>
            {
                _send(new MindMsg { T = "learn", Op = "reading" });
                string? error = null;
                try
                {
                    var start = Library.BeginRead(s.Id);   // 0.32.0: its try is on disk before the file is opened
                    bool kept = start != ReadStart.Busy;
                    if (kept)
                        try
                        {
                            var r = start == ReadStart.Go ? await _reader.ReadAsync(s, Pages(s, inStudy: false), cts.Token) : ReadResult.Bad(ReadCode.Unreadable);
                            MindLog.Write($"learn: read {s.Kind} {r.Code} pieces={r.Pieces.Count}{(start == ReadStart.TooMany ? " (too many tries)" : "")}");
                            if (r.Code == ReadCode.Scanned) kept &= Library.Update(s.Id, x => x with { Problem = ReadCode.Scanned });   // her eyes read it in the study
                            else if (r.Code != ReadCode.Ok || Chunker.Split(r.Pieces) is not { Count: > 0 } pieces)
                            {
                                var code = r.Code == ReadCode.Ok ? ReadCode.Empty : r.Code;
                                kept &= Library.Update(s.Id, x => x with { State = SourceState.Failed, Problem = code });
                                if (kept) End(s.Id, code, null);
                            }
                            else if ((kept &= Library.SetPieces(s.Id, pieces)) && r.Title is { Length: > 0 } title && s.Kind is SourceKind.Web or SourceKind.YouTube)
                                Library.Update(s.Id, x => x with { Label = LifeParse.Cut(Skill.Line(title), 120) });
                        }
                        finally { if (start == ReadStart.Go) Library.EndRead(s.Id); }
                    if (!kept && Library.Find(s.Id) is not null) error = StudyRunner.Busy;   // a full disk: not every minute
                }
                catch (OperationCanceledException) { }
                catch (Exception e)
                {
                    MindLog.Write($"learn: read failed ({e.GetType().Name})");
                    if (Library.Update(s.Id, x => x with { State = SourceState.Failed, Problem = ReadCode.Unreadable })) End(s.Id, ReadCode.Unreadable, null);
                    else error = StudyRunner.Busy;
                }
                finally
                {
                    lock (_gate) _read = null;
                    cts.Dispose();
                    // queued behind this very task's end: the next look may start the next reading
                    _ = Task.Run(async () => { await _reading; if (!_quit.IsCancellationRequested) _send(new MindMsg { T = "learn", Op = "read", Error = error }); });
                }
            });
        }
    }

    private static long FreeBytes(string dir)
    {
        try { return new DriveInfo(Path.GetPathRoot(dir)!).AvailableFreeSpace; }
        catch (Exception) { return long.MaxValue; }
    }

    public void Dispose()
    {
        _quit.Cancel();
        // 0.32.0: a clean quit lets a reading end (its try is taken back); one that hangs is left, and counts.
        Task.WaitAny(Task.WhenAll(_reading, _studying), Task.Delay(TimeSpan.FromSeconds(2)));
        _ear.Stop();
        _embed.Dispose();
    }

    /// <summary>What her library gives one chat line.</summary>
    /// <summary>Her search model's host: «شو بتعرفي عن…» / «انسي إنو…» by meaning use it too.</summary>
    internal EmbedHost Embed => _embed;

    public Task<LibraryContext> ForAsync(string line, CancellationToken ct) => LibraryContext.ForAsync(line, Library, Skills, _embed.Chat, ct);
}
