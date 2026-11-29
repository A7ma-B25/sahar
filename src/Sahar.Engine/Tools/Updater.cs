using System.Diagnostics;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using Sahar.Core.Update;
using Sahar.Engine.Diagnostics;

namespace Sahar.Engine.Tools;

/// <summary>A verified setup on disk, held open (others may read, nobody may write) until it is started.</summary>
internal sealed class PreparedSetup(string path, FileStream held) : IDisposable
{
    public string Path { get; } = path;
    public void Dispose() => held.Dispose();
}

/// <summary>
/// The update check's network and files, and nothing else (every decision is <see cref="UpdateRules"/>,
/// <see cref="UpdateManifest"/> and <see cref="UpdateSchedule"/> in Core): the channel's signed manifest from the
/// release-download URL (no API, no rate limit), then the setup beside it. The first request must be one of this
/// repo's release downloads; redirects are followed by hand and every hop is checked. Bodies are capped whatever the
/// server says. Sends only a "Sahar/&lt;version&gt;" User-Agent. A failure is one log line (its kind, never a URL or a
/// path: paths hold the user name).
/// </summary>
internal sealed class Updater : IDisposable
{
    private const int MaxHops = 5;
    private const int MaxManifestBytes = 4096, MaxSignatureBytes = 1024;
    private const long MaxSetupBytes = 200L << 20;
    private static readonly TimeSpan SmallTimeout = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan SetupTimeout = TimeSpan.FromMinutes(60);   // 0.19.1: stalls are SetupFetch's job; this is only a last net

    private readonly HttpClient _http;
    private readonly SocketsHttpHandler _handler;
    private readonly string? _host;
    private readonly string _key;
    private readonly bool _loopback;

    /// <param name="host">Test mode only: a fake GitHub (loopback http is then allowed).</param>
    /// <param name="publicKey">The manifest key: <see cref="UpdateKeys.Production"/> unless test mode gives another.</param>
    public Updater(string? host, string publicKey)
    {
        (_host, _key, _loopback) = (host, publicKey, host is not null);
        _handler = new SocketsHttpHandler { AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.None };
        _http = new HttpClient(_handler, disposeHandler: false)
        {
            Timeout = Timeout.InfiniteTimeSpan,   // each call has its own deadline
        };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(UpdateRules.UserAgent);
    }

    /// <summary>%TEMP%\Sahar-update: each download gets its own random folder inside (the uninstaller removes it).</summary>
    public static string Folder => Path.Combine(Path.GetTempPath(), "Sahar-update");

    /// <summary>The offer in the channel's signed manifest (null: nothing newer); Failure is set when the check failed
    /// or the manifest is not signed by the key (0.15.0 T6: its kind, so she can say why).</summary>
    public async Task<(UpdateOffer? Offer, UpdateFailure? Failure)> CheckAsync(UpdateChannel channel)
    {
        try
        {
            string root = UpdateRules.DownloadBase(channel, _host);
            using var cts = new CancellationTokenSource(SmallTimeout);
            var manifest = await GetBytes(root + UpdateManifest.FileName, MaxManifestBytes, cts.Token);
            var signature = await GetBytes(root + UpdateManifest.SignatureName, MaxSignatureBytes, cts.Token);
            if (UpdateManifest.Verify(manifest, Encoding.UTF8.GetString(signature), _key, channel) is not { } m)
            {
                Log.Write("update: check failed (manifest refused: signature or fields)");
                return (null, UpdateFailure.Signature);
            }
            if (!SemVersion.TryParse(Sahar.Core.CoreInfo.Version, out var current)) return (null, UpdateFailure.Other);
            return (UpdateRules.Offer(m, current, root), null);
        }
        catch (Exception e)
        {
            var f = Failure(e);
            Log.Write($"update: check failed ({Kind(e)}; {f})");
            return (null, f);
        }
    }

    /// <summary>0.19.1: downloads the setup into this version's own folder, continuing a part an earlier try left
    /// (<see cref="SetupFetch"/>: a weak connection no longer starts it from zero); then re-reads it under a no-write
    /// lock and checks the signed SHA-256. The held, verified setup, or the failure's kind. A refused or mismatched
    /// file is deleted; a network failure keeps the part for the next try. <paramref name="progress"/>: bytes so far
    /// and the whole length, from a pool thread.</summary>
    public async Task<(PreparedSetup? Setup, UpdateFailure? Failure)> DownloadAsync(UpdateOffer offer, Action<long, long?>? progress = null)
    {
        string dir = Path.Combine(Folder, VersionFolder(offer));
        ClearOld(keep: dir);
        string path = Path.Combine(dir, offer.SetupName);
        string part = path + ".part";
        FileStream? held = null;
        try
        {
            Directory.CreateDirectory(dir);
            var fetch = new SetupFetch(_handler, (url, hop) => hop == 0 ? UpdateRules.AllowedFirstHop(url, _loopback) : UpdateRules.AllowedUrl(url, _loopback))
            {
                MaxBytes = MaxSetupBytes,
            };
            long had = File.Exists(part) ? new FileInfo(part).Length : 0;
            if (had > 0) Log.Write("update: continuing an earlier download");
            using (var cts = new CancellationTokenSource(SetupTimeout))
                await fetch.RunAsync(offer.SetupUrl, part, progress, cts.Token);
            File.Move(part, path, overwrite: true);
            // What runs is what is checked: read it under a lock that lets nobody write until it has started.
            held = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
            if (!UpdateRules.Matches(held, offer.Sha256)) throw new UpdateRefusedException("checksum mismatch");
            Log.Write($"update: {offer.Version} downloaded and verified");
            return (new PreparedSetup(path, held), null);
        }
        catch (Exception e)
        {
            held?.Dispose();
            var f = Failure(e);
            bool keep = e is IOException or HttpRequestException or OperationCanceledException && File.Exists(part);
            Log.Write($"update: download failed ({Kind(e)}; {(keep ? "the part is kept" : "nothing kept")}; {f})");
            if (!keep) try { Directory.Delete(dir, recursive: true); } catch (Exception) { }
            return (null, f);
        }
    }

    /// <summary>One folder per offered setup (its version and hash), so a newer offer never continues an older part.</summary>
    private static string VersionFolder(UpdateOffer offer) =>
        offer.Version + "-" + offer.Sha256[..Math.Min(12, offer.Sha256.Length)].ToLowerInvariant();

    /// <summary>Starts the held setup (silent for an installed Sahar, the wizard for a portable one); the lock goes
    /// once the process exists. The setup asks Sahar to quit by itself when it is ready to install.</summary>
    public static Process? Launch(PreparedSetup setup, bool silent)
    {
        try
        {
            string dir = Path.GetDirectoryName(setup.Path)!;
            return Process.Start(new ProcessStartInfo(setup.Path, UpdateRules.SetupArguments(Path.Combine(dir, "setup.log"), silent))
            {
                UseShellExecute = false,
                WorkingDirectory = dir,
            });
        }
        catch (Exception e)
        {
            Log.Write($"update: setup not started ({Kind(e)})");
            return null;
        }
        finally { setup.Dispose(); }
    }

    /// <summary>Earlier downloads (their setups have run or failed): best effort.</summary>
    private static void ClearOld(string keep)
    {
        try
        {
            if (!Directory.Exists(Folder)) return;
            foreach (var d in Directory.EnumerateDirectories(Folder))
                if (!string.Equals(Path.GetFullPath(d), Path.GetFullPath(keep), StringComparison.OrdinalIgnoreCase))
                    try { Directory.Delete(d, recursive: true); } catch (Exception) { }
            foreach (var f in Directory.EnumerateFiles(Folder)) try { File.Delete(f); } catch (Exception) { }
        }
        catch (Exception) { }
    }

    private async Task<byte[]> GetBytes(string url, int cap, CancellationToken ct)
    {
        using var response = await Get(url, ct);
        if (response.Content.Headers.ContentLength > cap) throw new UpdateRefusedException("answer too big");
        await using var body = await response.Content.ReadAsStreamAsync(ct);
        var buffer = new byte[cap + 1];
        int total = 0, n;
        while ((n = await body.ReadAsync(buffer.AsMemory(total), ct)) > 0)
        {
            total += n;
            if (total > cap) throw new UpdateRefusedException("answer too big");   // no Content-Length: the cap still holds
        }
        return buffer[..total];
    }

    private async Task<HttpResponseMessage> Get(string url, CancellationToken ct)
    {
        for (int hop = 0; hop <= MaxHops; hop++)
        {
            bool allowed = hop == 0 ? UpdateRules.AllowedFirstHop(url, _loopback) : UpdateRules.AllowedUrl(url, _loopback);
            if (!allowed) throw new UpdateRefusedException(hop == 0 ? "address not allowed" : "redirect not allowed");
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            int code = (int)response.StatusCode;
            if (code is 301 or 302 or 303 or 307 or 308 && response.Headers.Location is { } next)
            {
                url = new Uri(new Uri(url), next).ToString();
                response.Dispose();
                continue;
            }
            if (!response.IsSuccessStatusCode)
            {
                response.Dispose();
                throw new UpdateRefusedException($"HTTP {code}");
            }
            return response;
        }
        throw new UpdateRefusedException("too many redirects");
    }

    /// <summary>What went wrong, in words safe for the log: the exception's kind (and the refusal's own reason).</summary>
    private static string Kind(Exception e) => e switch
    {
        UpdateRefusedException r => r.Message,
        SetupFetchRefused r => r.Message,
        SetupFetchGaveUp => "SocketException",   // 0.19.1: a network failure she tries again (the part is kept)
        OperationCanceledException => "timeout",
        // A dropped connection mid-body is an IOException around the socket's error: a network failure, not a disk one.
        IOException { InnerException: System.Net.Sockets.SocketException } => "SocketException",
        _ => e.GetType().Name,
    };

    /// <summary>0.15.0 T6: the kind she tells you about (and whether she tries again).</summary>
    private static UpdateFailure Failure(Exception e) => UpdateFailures.Classify(Kind(e), e is IOException ? e.HResult : 0);

    public void Dispose()
    {
        _http.Dispose();
        _handler.Dispose();
    }
}

internal sealed class UpdateRefusedException(string reason) : Exception(reason);
