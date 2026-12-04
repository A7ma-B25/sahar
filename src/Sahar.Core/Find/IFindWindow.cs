namespace Sahar.Core.Find;

/// <summary>0.32.1 everything the loop needs from windows. The engine does it; tests use a fake.</summary>
public interface IFindWindow
{
    Task<SearchReply> SearchAsync(string query, CancellationToken ct);

    /// <summary>The page's text, or null.</summary>
    Task<string?> RenderAsync(string url, CancellationToken ct);

    Task<SearchReply> ChromeSearchAsync(string query, CancellationToken ct);

    /// <summary>Null address: the page in front of him.</summary>
    Task<ChromePage> ChromeReadAsync(string? url, CancellationToken ct);

    Task StopAsync();
}
