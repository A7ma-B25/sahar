using System.Security.Cryptography;
using Sahar.Core.Mind.Download;
using Sahar.Core.Mind.Models;
using Sahar.Core.Mind.Runtime;

namespace Sahar.Core.Mind.Learn;

/// <summary>A pinned file she fetches on first use (owner 30/11: approved, each one said with its size first).</summary>
public sealed record HelperPin(string Id, Uri Url, string File, long Bytes, string Sha256)
{
    public static HelperPin Embedding { get; } = new(ModelCatalog.Embedding.Id, ModelCatalog.PinUrl(ModelCatalog.Embedding),
        ModelCatalog.Embedding.File, ModelCatalog.Embedding.Bytes, ModelCatalog.Embedding.Sha256);

    /// <summary>yt-dlp's own release (SHA-256 = GitHub's digest for the asset, read 2026-12-03): a YouTube video's subtitles only.</summary>
    public static HelperPin YtDlp { get; } = new("yt-dlp-2026.10.26", new Uri("https://github.com/yt-dlp/yt-dlp/releases/download/2026.10.26/yt-dlp.exe"),
        "yt-dlp.exe", 23_575_744, "f5389d3698ecde4ef06f4e6b1ce0294fe9ac1396228c8990b8d3416d6d177a7d");
}

/// <summary>
/// 0.28 Task 5: one pinned file on his disk. It is used only when its whole SHA-256 is the pin (read again when the file
/// changes); a file that is there and does not match is neither used nor deleted nor written over. Said once, before the
/// first byte. Never logs.
/// </summary>
public sealed class HelperFile(HelperPin pin, string folder, Func<DownloadPlan, IProgress<DownloadProgress>?, CancellationToken, Task<DownloadResult>> run,
    Action<HelperPin> announce, Func<DateTimeOffset> now)
{
    private readonly SemaphoreSlim _one = new(1, 1);
    private (DateTime At, long Length, bool Good)? _checked;
    private bool _said;

    /// <summary>How long she waits for the net between two tries: short waits only. A net that is gone ends the try (what came
    /// is kept, and the next study or start goes on), so nothing of hers hangs on a download.</summary>
    public static Task Patience(TimeSpan pause, CancellationToken ct) =>
        pause <= TimeSpan.FromSeconds(30) ? Task.Delay(pause, ct) : Task.FromException(new OperationCanceledException());

    public HelperPin Pin => pin;
    public string FullPath { get; } = Path.Combine(folder, pin.File);

    /// <summary>Here, whole, and the pinned bytes.</summary>
    public bool Ready => Check() == true;

    /// <summary>ok | mismatch | paused | failed | no-disk.</summary>
    public async Task<string> EnsureAsync(IProgress<DownloadProgress>? progress, CancellationToken ct)
    {
        await _one.WaitAsync(ct);
        try
        {
            switch (await Task.Run(Check, ct))
            {
                case true: return "ok";
                case false: return "mismatch";
            }
            if (!_said) { _said = true; announce(pin); }
            Directory.CreateDirectory(folder);
            var r = await run(new DownloadPlan(pin.Id, pin.Url, FullPath, pin.Bytes, pin.Sha256, now()), progress, ct);
            return r.State != "done" ? r.State : await Task.Run(Check, ct) == true ? "ok" : "mismatch";
        }
        finally { _one.Release(); }
    }

    /// <summary>null = not there; false = there and not the pinned bytes.</summary>
    private bool? Check()
    {
        try
        {
            var f = new FileInfo(FullPath);
            if (!f.Exists) { _checked = null; return null; }
            if (_checked is { } c && c.At == f.LastWriteTimeUtc && c.Length == f.Length) return c.Good;
            bool good = false;
            if (f.Length == pin.Bytes)
                using (var s = f.OpenRead()) good = Convert.ToHexStringLower(SHA256.HashData(s)) == pin.Sha256;
            _checked = (f.LastWriteTimeUtc, f.Length, good);
            return good;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }
}
