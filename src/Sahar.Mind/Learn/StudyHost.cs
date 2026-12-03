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

namespace Sahar.Mind.Learn;

/// <summary>
/// 0.28 «مهاراتي» in her Mind: her library, her skills, the reading and the study. The engine says when (<c>life</c> op study);
/// reading runs here in the background, outside a turn (a chat never starts an hour of listening over) — only pictures and
/// scanned pages need her brain and are read inside the study. Each helper file is said with its size before it comes.
/// Sends <c>learn</c>: say (a line of hers), read (a source is read: study it now), done, progress. Logs codes and counts.
/// </summary>
internal sealed class StudyHost : IDisposable
{
    private readonly Action<MindMsg> _send;
    private readonly Func<ILlm> _llm;
    private readonly Func<LifeContext> _context;
    private readonly bool _testMode;
    private readonly CancellationTokenSource _quit = new();
    private readonly SourceReader _reader;
    private readonly HelperFile _embedFile, _ytDlp;
    private readonly EmbedHost _embed;
    private readonly object _gate = new();
    private Task _reading = Task.CompletedTask, _fetching = Task.CompletedTask;
    private readonly Dictionary<string, Dictionary<int, string>> _seen = new(StringComparer.Ordinal);   // scanned pages read so far (this run)
    private readonly HashSet<string> _started = new(StringComparer.Ordinal);                            // «عم أدرس» said once

    public StudyHost(Action<MindMsg> send, Func<ILlm> llm, Func<LifeContext> context, Voice.WhisperHost ear,
        Func<byte[], CancellationToken, Task<string?>> look, bool testMode)
    {
        (_send, _llm, _context, _testMode) = (send, llm, context, testMode);
        var test = TestHosts.FromEnvironment(testMode);
        var pages = new PageFetcher(PageFetcher.CreateHandler(PageFetcher.SystemResolve, test), PageFetcher.SystemResolve, test);
        var dl = new Downloader(new SocketsHttpHandler { AllowAutoRedirect = false }, () => DateTimeOffset.Now, FreeBytes);
        HelperFile Helper(HelperPin pin, string folder) => new(pin, folder, (p, progress, ct) => dl.RunResumingAsync(p, progress, ct), p => Say("announce", LearnText.Announce(p)), () => DateTimeOffset.Now);
        _embedFile = Helper(HelperPin.Embedding, MindPaths.Models);
        _ytDlp = Helper(HelperPin.YtDlp, Path.Combine(MindPaths.Runtime, "tools"));
        _embed = new EmbedHost(_embedFile, testMode, _quit.Token);
        _reader = new SourceReader(pages, ear, look, async ct =>
            _testMode ? null : await _ytDlp.EnsureAsync(null, ct) == "ok" ? _ytDlp.FullPath : null);
    }

    public Library Library { get; } = Library.Open(MindPaths.Learn, KeyWrap.Default);

    public SkillStore Skills { get; } = SkillStore.Open(MindPaths.Learn, KeyWrap.Default, () => DateTimeOffset.Now, JournalStore.Open(MindPaths.Life, KeyWrap.Default));

    /// <summary>Reading or fetching: she does not leave under it.</summary>
    public bool Busy => !_reading.IsCompleted || !_fetching.IsCompleted;

    private void Say(string kind, string line) => _send(new MindMsg { T = "learn", Op = "say", Kind = kind, Text = line });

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
        if (SourceKinds.OfLink(link) is not { } kind || !Uri.TryCreate(link, UriKind.Absolute, out var u)) return LearnText.NotKept;
        if (Library.All().FirstOrDefault(s => s.Ref == link) is { State: not SourceState.Failed }) return LearnText.AlreadyThere;
        var old = Library.All().FirstOrDefault(s => s.Ref == link);
        bool ok = old is not null ? Library.Update(old.Id, s => s with { State = SourceState.Queued, Problem = null })
            : Library.Add(Source.New(kind, u.Host, link, his: false, DateTimeOffset.Now));
        MindLog.Write($"learn: added {kind} {(ok ? "ok" : "not kept")}");
        if (ok) _send(new MindMsg { T = "learn", Op = "read" });   // the engine looks at once
        return ok ? LearnText.Added(u.Host) : LearnText.NotKept;
    }

    private static bool Open(Source s) => s.State is SourceState.Queued or SourceState.Studying;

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
        var open = Library.All().Where(Open).ToList();
        if (open.Count == 0) return Done(true);
        FetchSearchModel();
        foreach (var s in open.Where(s => s.Chunks == 0 && !ByEyes(s)).Take(1)) Read(s);
        if (open.FirstOrDefault(s => s.Chunks > 0 || ByEyes(s)) is not { } now) return Done(false, "reading");
        if (_started.Add(now.Id)) Say("started", LearnText.Started(now.Label));
        var o = await Runner((s, c) => s.Kind == SourceKind.Pdf ? _reader.ScanAsync(s.Ref, Pages(s.Id), c) : _reader.ReadAsync(s, c), warm).RunAsync(now.Id, ct);
        _seen.Remove(now.Id);
        End(now.Id, o.Code, o.Quiz);
        return Done(o.Code is "ok" or "gone", o.Code is "ok" or "gone" ? null : "bad-output");
    }

    private Dictionary<int, string> Pages(string id) => _seen.TryGetValue(id, out var p) ? p : _seen[id] = [];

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
        if (code == "gone") return;
        var label = Library.Find(id)?.Label ?? "";
        _started.Remove(id);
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
                    if (_embed.Ready) return;
                    var r = await _embedFile.EnsureAsync(null, _quit.Token);
                    MindLog.Write($"learn: search model {r}");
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
            _reading = Task.Run(async () =>
            {
                try
                {
                    Library.Update(s.Id, x => x with { State = SourceState.Studying, Problem = null });
                    var r = await _reader.ReadAsync(s, _quit.Token);
                    MindLog.Write($"learn: read {s.Kind} {r.Code} pieces={r.Pieces.Count}");
                    if (r.Code == ReadCode.Scanned) Library.Update(s.Id, x => x with { Problem = ReadCode.Scanned });   // her eyes read it in the study
                    else if (r.Code != ReadCode.Ok || Chunker.Split(r.Pieces) is not { Count: > 0 } pieces)
                    {
                        var code = r.Code == ReadCode.Ok ? ReadCode.Empty : r.Code;
                        Library.Update(s.Id, x => x with { State = SourceState.Failed, Problem = code });
                        End(s.Id, code, null);
                    }
                    else if (Library.SetPieces(s.Id, pieces) && r.Title is { Length: > 0 } title && s.Kind is SourceKind.Web or SourceKind.YouTube)
                        Library.Update(s.Id, x => x with { Label = LifeParse.Cut(Skill.Line(title), 120) });
                    _send(new MindMsg { T = "learn", Op = "read" });
                }
                catch (OperationCanceledException) { }
                catch (Exception e)
                {
                    MindLog.Write($"learn: read failed ({e.GetType().Name})");
                    Library.Update(s.Id, x => x with { State = SourceState.Failed, Problem = ReadCode.Unreadable });
                    End(s.Id, ReadCode.Unreadable, null);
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
        _embed.Dispose();
    }

    /// <summary>What her library gives one chat line.</summary>
    public Task<LibraryContext> ForAsync(string line, CancellationToken ct) => LibraryContext.ForAsync(line, Library, Skills, _embed.Chat, ct);
}
