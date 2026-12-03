using System.Diagnostics;
using System.Text;
using Sahar.Core.Imaging;
using Sahar.Core.Jobs;
using Sahar.Core.Mind.Learn;
using Sahar.Core.Mind.Learn.Readers;
using Sahar.Mind.Voice;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;
using Windows.Data.Pdf;
using Windows.Graphics.Imaging;
using Windows.Media.MediaProperties;
using Windows.Media.Transcoding;
using Windows.Storage;
using Windows.Storage.Streams;

namespace Sahar.Mind.Learn;

/// <summary>Where a long reading keeps what it has (the library), and who hears how long the rest takes, in minutes.</summary>
internal sealed record Kept(Func<ReadParts> Get, Action<ReadParts> Set, Action<int>? Left = null)
{
    public static Kept Nowhere() => new(() => ReadParts.None, _ => { });
}

/// <summary>
/// 0.28 Task 4: one source as text, with what Windows has (its media decoder, its PDF renderer, its picture decoder), PdfPig,
/// her ear, her eyes and yt-dlp. A file is only read; nothing of it is written anywhere. Answers with a <see cref="ReadCode"/>;
/// logs codes and counts, never a name or a path.
/// </summary>
internal sealed class SourceReader(PageFetcher pages, WhisperHost ear, Func<byte[], CancellationToken, Task<string?>> look,
    Func<CancellationToken, Task<string?>> ytDlp)
{
    private const long MaxFile = 200L << 20, MaxMedia = 4L << 30;
    private const int MaxEyePages = 60, EyeSide = 1280, Rate = 16000;
    private static readonly TimeSpan MaxAudio = TimeSpan.FromHours(2);
    private static readonly TimeSpan SubtitleLimit = TimeSpan.FromMinutes(3);

    public async Task<ReadResult> ReadAsync(Source s, Kept kept, CancellationToken ct)
    {
        try
        {
            return s.Kind switch
            {
                SourceKind.Web => await WebAsync(s.Ref, ct),
                SourceKind.YouTube => await YouTubeAsync(s.Ref, ct),
                _ when !File.Exists(s.Ref) => ReadResult.Bad(ReadCode.Missing),
                SourceKind.Audio => await AudioAsync(s.Ref, kept, ct),
                _ when new FileInfo(s.Ref).Length > MaxFile => ReadResult.Bad(ReadCode.TooBig),
                SourceKind.Pdf => await Task.Run(() => Pdf(s.Ref, ct), ct),
                SourceKind.Word => DocxText.Read(await File.ReadAllBytesAsync(s.Ref, ct)),
                SourceKind.Text => PlainText.Read(await File.ReadAllBytesAsync(s.Ref, ct)),
                SourceKind.Picture => await PictureAsync(s.Ref, ct),
                _ => ReadResult.Bad(ReadCode.Unreadable),
            };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            MindLog.Write($"learn: {s.Kind} failed ({e.GetType().Name})");
            return ReadResult.Bad(ReadCode.Unreadable);
        }
    }

    /// <summary>For <c>--read-probe</c>: a recording's length and cuts, a picture's and a scan's page count, a text's size.</summary>
    internal static async Task<string> ProbeAsync(string path)
    {
        int looks = 0;
        var reader = new SourceReader(new PageFetcher(PageFetcher.CreateHandler(PageFetcher.SystemResolve), PageFetcher.SystemResolve), new WhisperHost(),
            (png, _) => Task.FromResult<string?>($"png {png.Length} {++looks} " + new string('x', 60)), _ => Task.FromResult<string?>(null));
        var kind = SourceKinds.OfFile(path);
        path = Path.GetFullPath(path);
        if (kind is null) return "code=no-kind";
        if (kind == SourceKind.Audio)
        {
            try
            {
                var (code, pcm) = await DecodeAsync(path, CancellationToken.None);
                return FormattableString.Invariant($"code={code} kind={kind} seconds={pcm.Length / (double)Rate:0.0} cuts={WavCuts.Of(pcm, Rate).Count} loud={(pcm.Length == 0 ? 0 : pcm.Max(x => Math.Abs((int)x)))}");
            }
            catch (Exception e) { return $"code=failed ({e.GetType().Name})"; }
        }
        var r = await reader.ReadAsync(new Source("", kind, "", true, 0, 0, null, path), Kept.Nowhere(), CancellationToken.None);
        if (r.Code == ReadCode.Scanned) r = await reader.ScanAsync(path, Kept.Nowhere(), CancellationToken.None);
        return FormattableString.Invariant($"code={r.Code} kind={kind} pieces={r.Pieces.Count} chars={r.Pieces.Sum(p => p.Text.Length)} looks={looks}");
    }

    // ---- a page ----

    private async Task<ReadResult> WebAsync(string link, CancellationToken ct)
    {
        if (SourceKinds.OfLink(link) is null) return ReadResult.Bad(ReadCode.Unreachable);
        if (await pages.HtmlAsync(link, ct) is not { } html) return ReadResult.Bad(ReadCode.Unreachable);
        var (text, title) = ArticleText.From(html);
        return ReadResult.Of(text, title);
    }

    // ---- PDF: its text; a scan page by page with her eyes (inside a study turn only) ----

    private static ReadResult Pdf(string path, CancellationToken ct)
    {
        try
        {
            using var doc = UglyToad.PdfPig.PdfDocument.Open(path);
            if (doc.NumberOfPages > PdfPages.MaxPages) return ReadResult.Bad(ReadCode.TooBig);
            var text = new List<string>();
            foreach (var page in doc.GetPages())
            {
                ct.ThrowIfCancellationRequested();
                text.Add(ContentOrderTextExtractor.GetText(page, addDoubleNewline: true));
            }
            return PdfPages.Judge(text);
        }
        catch (Exception e) when (e is not (OperationCanceledException or OutOfMemoryException))
        {
            MindLog.Write($"learn: pdf failed ({e.GetType().Name})");   // a broken or locked PDF: PdfPig throws many kinds
            return ReadResult.Bad(ReadCode.Unreadable);
        }
    }

    /// <summary>A scanned PDF's pages seen one by one; <paramref name="kept"/> holds the ones already read (a chat may cut in).</summary>
    public async Task<ReadResult> ScanAsync(string path, Kept kept, CancellationToken ct)
    {
        try
        {
            var doc = await PdfDocument.LoadFromFileAsync(await StorageFile.GetFileFromPathAsync(path).AsTask(ct)).AsTask(ct);
            if (doc.PageCount > MaxEyePages) return ReadResult.Bad(ReadCode.TooBig);
            int count = (int)doc.PageCount;
            var seen = SoFar(kept, count);
            for (uint i = (uint)seen.Count; i < count; i++)
            {
                using var page = doc.GetPage(i);
                using var s = new InMemoryRandomAccessStream();
                await page.RenderToStreamAsync(s, new PdfPageRenderOptions { DestinationWidth = Width(page.Size.Width, page.Size.Height) }).AsTask(ct);
                if (await SeeAsync(s, ct) is not { } text) return ReadResult.Bad(ReadCode.NoEyes);
                seen.Add(text);
                kept.Set(new ReadParts(count, [.. seen]));
            }
            return ReadResult.Of([.. seen.Select((t, i) => new Piece(t ?? "", $"صفحة {i + 1}")).Where(x => x.Text.Length > 0)]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Runtime.InteropServices.COMException or ArgumentException or InvalidOperationException or NotSupportedException)
        {
            MindLog.Write($"learn: scan failed ({e.GetType().Name})");
            return ReadResult.Bad(ReadCode.Unreadable);
        }
    }

    /// <summary>What is there of this very reading (the same number of parts).</summary>
    private static List<string?> SoFar(Kept kept, int count) => kept.Get() is { } k && k.Total == count && k.Parts.Count <= count ? [.. k.Parts] : [];

    private static uint Width(double w, double h) => (uint)Math.Max(1, Math.Round(EyeSide * (w >= h ? 1 : w / Math.Max(1, h))));

    private async Task<ReadResult> PictureAsync(string path, CancellationToken ct)
    {
        using var s = await (await StorageFile.GetFileFromPathAsync(path).AsTask(ct)).OpenReadAsync().AsTask(ct);
        return await SeeAsync(s, ct) is { } text ? ReadResult.Of(text) : ReadResult.Bad(ReadCode.NoEyes);
    }

    /// <summary>One picture made small in memory, seen by her local brain; the pixels are cleared after.</summary>
    private async Task<string?> SeeAsync(IRandomAccessStream s, CancellationToken ct)
    {
        var dec = await BitmapDecoder.CreateAsync(s).AsTask(ct);
        if (dec.PixelWidth == 0 || dec.PixelHeight == 0 || (long)dec.PixelWidth * dec.PixelHeight > 200_000_000) throw new InvalidOperationException("size");
        var (w, h) = Thumb.Fit((int)dec.PixelWidth, (int)dec.PixelHeight, EyeSide);
        var data = await dec.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Ignore,
            new BitmapTransform { ScaledWidth = (uint)w, ScaledHeight = (uint)h, InterpolationMode = BitmapInterpolationMode.Fant },
            ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage).AsTask(ct);
        var bgra = data.DetachPixelData();
        for (int i = 3; i < bgra.Length; i += 4) bgra[i] = 255;
        var png = Png.FromBgra(w, h, bgra, premultiplied: false);
        Array.Clear(bgra);
        try { return await look(png, ct); }
        finally { Array.Clear(png); }
    }

    // ---- a recording or a video he has: Windows decodes it, her ear hears it ----

    private async Task<ReadResult> AudioAsync(string path, Kept kept, CancellationToken ct)
    {
        if (new FileInfo(path).Length > MaxMedia) return ReadResult.Bad(ReadCode.TooBig);
        if (!ear.RuntimeReady || !ear.ModelReady) return ReadResult.Bad(ReadCode.NoEar);
        var (code, pcm) = await DecodeAsync(path, ct);
        if (code != ReadCode.Ok) return ReadResult.Bad(code);
        var cuts = WavCuts.Of(pcm, Rate);
        var heard = SoFar(kept, cuts.Count);
        int from0 = heard.Count, deaf = 0;
        var sw = Stopwatch.StartNew();
        try
        {
            for (int i = from0; i < cuts.Count; i++)
            {
                ct.ThrowIfCancellationRequested();
                var (from, to) = cuts[i];
                var text = await ear.TranscribeAsync(Wav(pcm.AsSpan(from, to - from)), null, null, ct, "auto", 120);
                heard.Add(text);
                // her ear stopped: what it heard is kept, and the next try goes on from there
                if (text is null && ++deaf >= 3) return ReadResult.Bad(ReadCode.NoEar);
                if (text is null) continue;
                deaf = 0;
                kept.Set(new ReadParts(cuts.Count, [.. heard]));
                if (i == from0 + 2) kept.Left?.Invoke((int)Math.Ceiling(sw.Elapsed.TotalMinutes / 3 * (cuts.Count - i - 1)));
            }
        }
        finally { ear.Stop(); }   // her study's own ear (the one that waits for «سحر» is another)
        MindLog.Write(FormattableString.Invariant($"learn: heard {pcm.Length / Rate}s in {cuts.Count}, failed {heard.Count(t => t is null)}"));
        return ReadResult.Of(HeardParts.Pieces([.. cuts.Select(c => c.Item1 / (double)Rate)], heard));
    }

    /// <summary>Any sound Windows can decode, as 16 kHz mono samples in memory (nothing is written to disk).</summary>
    internal static async Task<(string Code, short[] Pcm)> DecodeAsync(string path, CancellationToken ct)
    {
        var file = await StorageFile.GetFileFromPathAsync(path).AsTask(ct);
        var profile = MediaEncodingProfile.CreateWav(AudioEncodingQuality.Low);
        profile.Audio = AudioEncodingProperties.CreatePcm(Rate, 1, 16);
        profile.Video = null;
        using var src = await file.OpenReadAsync().AsTask(ct);
        using var dst = new InMemoryRandomAccessStream();
        var prep = await new MediaTranscoder { HardwareAccelerationEnabled = false }.PrepareStreamTranscodeAsync(src, dst, profile).AsTask(ct);
        if (!prep.CanTranscode)
        {
            MindLog.Write($"learn: decode refused ({prep.FailureReason})");
            return (ReadCode.Unreadable, []);
        }
        long most = (long)(MaxAudio.TotalSeconds * Rate * 2) + 4096;
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        try { await prep.TranscodeAsync().AsTask(limit.Token, new Watch(() => { if ((long)dst.Size > most) limit.Cancel(); })); }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return (ReadCode.TooBig, []); }
        if ((long)dst.Size > most) return (ReadCode.TooBig, []);
        var bytes = new byte[dst.Size];
        dst.Seek(0);
        using (var r = dst.AsStreamForRead()) await r.ReadExactlyAsync(bytes, ct);
        return (ReadCode.Ok, Samples(bytes));
    }

    private sealed class Watch(Action on) : IProgress<double>
    {
        public void Report(double value) => on();
    }

    /// <summary>The samples of a 16-bit mono WAV (its «data» part; a size the writer left at 0 means to the end).</summary>
    private static short[] Samples(byte[] wav)
    {
        for (int i = 12; i + 8 <= wav.Length;)
        {
            int size = BitConverter.ToInt32(wav, i + 4);
            if (wav[i] == 'd' && wav[i + 1] == 'a' && wav[i + 2] == 't' && wav[i + 3] == 'a')
            {
                int n = size > 0 && size <= wav.Length - i - 8 ? size : wav.Length - i - 8;
                var s = new short[n / 2];
                System.Buffer.BlockCopy(wav, i + 8, s, 0, s.Length * 2);
                return s;
            }
            if (size < 0) break;
            i += 8 + size + (size & 1);
        }
        return [];
    }

    private static byte[] Wav(ReadOnlySpan<short> pcm)
    {
        var b = new byte[44 + pcm.Length * 2];
        using var w = new BinaryWriter(new MemoryStream(b));
        w.Write("RIFF"u8); w.Write(36 + pcm.Length * 2); w.Write("WAVEfmt "u8); w.Write(16); w.Write((short)1); w.Write((short)1);
        w.Write(Rate); w.Write(Rate * 2); w.Write((short)2); w.Write((short)16); w.Write("data"u8); w.Write(pcm.Length * 2);
        System.Runtime.InteropServices.MemoryMarshal.AsBytes(pcm).CopyTo(b.AsSpan(44));
        return b;
    }

    // ---- YouTube: its subtitles only, with the pinned yt-dlp, in a folder of its own ----

    private static readonly string[] Langs = ["ar-orig", "ar", "en-orig", "en"];

    private async Task<ReadResult> YouTubeAsync(string link, CancellationToken ct)
    {
        if (SourceKinds.OfLink(link) != SourceKind.YouTube) return ReadResult.Bad(ReadCode.Unreachable);
        if (await ytDlp(ct) is not { } exe) return ReadResult.Bad(ReadCode.NoHelper);
        var dir = Path.Combine(Path.GetTempPath(), "sahar-sub-" + Guid.NewGuid().ToString("n"));
        Directory.CreateDirectory(dir);
        try
        {
            var psi = new ProcessStartInfo(exe)
            {
                UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = dir, RedirectStandardOutput = true, RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
            };
            foreach (var a in new[] { "--ignore-config", "--no-plugin-dirs", "--no-playlist", "--playlist-items", "1", "--use-extractors", "youtube", "--no-cache-dir", "--no-update", "--encoding", "utf-8", "--skip-download", "--no-simulate",
                         "--write-subs", "--write-auto-subs", "--sub-langs", string.Join(',', Langs), "--sub-format", "vtt", "--print", "title", "-o", "s.%(ext)s", "--", link })
                psi.ArgumentList.Add(a);
            using var p = Process.Start(psi);
            if (p is null) return ReadResult.Bad(ReadCode.NoHelper);
            Native.KillWithMe(p.Handle);
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limit.CancelAfter(SubtitleLimit);
            string title = "", errors = "";
            bool late = false;
            try
            {
                var err = p.StandardError.ReadToEndAsync(limit.Token);   // looked at, never kept
                title = (await p.StandardOutput.ReadToEndAsync(limit.Token)).Split('\n')[0].Trim();
                errors = await err;
                await p.WaitForExitAsync(limit.Token);
            }
            catch (OperationCanceledException) when (!ct.IsCancellationRequested) { late = true; }
            finally { try { if (!p.HasExited) p.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } }
            var file = Langs.Select(l => Path.Combine(dir, $"s.{l}.vtt")).FirstOrDefault(File.Exists);
            MindLog.Write($"learn: subtitles {(file is null ? "none" : "found")}");
            if (file is null) return ReadResult.Bad(late || YtDlpText.Offline(errors) ? ReadCode.Unreachable : ReadCode.NoSubtitles);
            return VttText.Read(await File.ReadAllTextAsync(file, ct), title.Length > 0 ? title : null);
        }
        catch (System.ComponentModel.Win32Exception) { return ReadResult.Bad(ReadCode.NoHelper); }
        finally { try { Directory.Delete(dir, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }
    }
}
