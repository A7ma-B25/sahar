namespace Sahar.Core.Mind.Learn.Readers;

/// <summary>Why a source could not be read (she says it in plain words; the log has only the code).</summary>
public static class ReadCode
{
    public const string Ok = "ok", Empty = "empty", TooBig = "too-big", Unreadable = "unreadable", Scanned = "scanned", Reversed = "reversed",
        Unreachable = "unreachable", NoSubtitles = "no-subtitles", NoHelper = "no-helper", NoEyes = "no-eyes", NoEar = "no-ear", Missing = "missing";
}

/// <summary>A source as text. <see cref="Pieces"/> is empty unless <see cref="Code"/> is ok.</summary>
public sealed record ReadResult(string Code, IReadOnlyList<Piece> Pieces, string? Title = null)
{
    /// <summary>About 300 full pages of text.</summary>
    public const int MaxChars = 1_200_000;

    public static ReadResult Bad(string code) => new(code, []);

    public static ReadResult Of(IReadOnlyList<Piece> pieces, string? title = null)
    {
        IReadOnlyList<Piece> kept = [.. pieces.Where(p => !string.IsNullOrWhiteSpace(p.Text)).Select(p => p with { Text = p.Text.Trim() })];
        return kept.Count == 0 ? Bad(ReadCode.Empty) : kept.Sum(p => (long)p.Text.Length) > MaxChars ? Bad(ReadCode.TooBig) : new(ReadCode.Ok, kept, title);
    }

    public static ReadResult Of(string text, string? title = null) => Of([new Piece(text, null)], title);
}

/// <summary>What kind of source a file or a link is; null when she has no way to read it.</summary>
public static class SourceKinds
{
    public static string? OfFile(string name) => Path.GetExtension(name).ToLowerInvariant() switch
    {
        ".pdf" => SourceKind.Pdf,
        ".docx" => SourceKind.Word,
        ".txt" or ".md" or ".markdown" => SourceKind.Text,
        ".mp3" or ".wav" or ".m4a" or ".aac" or ".wma" or ".flac" or ".mp4" or ".m4v" or ".mov" or ".wmv" or ".avi" or ".mkv" => SourceKind.Audio,
        ".png" or ".jpg" or ".jpeg" or ".bmp" => SourceKind.Picture,
        _ => null,
    };

    /// <summary>https only.</summary>
    public static string? OfLink(string link)
    {
        if (!Uri.TryCreate(link, UriKind.Absolute, out var u) || u.Scheme != "https" || u.Host.Length == 0) return null;
        bool On(string host) => u.Host.Equals(host, StringComparison.OrdinalIgnoreCase) || u.Host.EndsWith("." + host, StringComparison.OrdinalIgnoreCase);
        return On("youtube.com") || On("youtu.be") ? SourceKind.YouTube : SourceKind.Web;
    }
}
