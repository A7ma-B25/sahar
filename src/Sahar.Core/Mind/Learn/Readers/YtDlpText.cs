namespace Sahar.Core.Mind.Learn.Readers;

/// <summary>What yt-dlp's own words mean, as far as she needs it (they are never kept).</summary>
public static class YtDlpText
{
    private static readonly string[] NoNet = ["getaddrinfo", "failed to resolve", "name resolution", "timed out", "connection refused", "connection reset",
        "network is unreachable", "unable to connect", "connection aborted"];

    /// <summary>It never reached YouTube: try again later, the video is not the reason.</summary>
    public static bool Offline(string errors) => NoNet.Any(w => errors.Contains(w, StringComparison.OrdinalIgnoreCase));
}
