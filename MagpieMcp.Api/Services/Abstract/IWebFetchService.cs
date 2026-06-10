using MagpieMcp.Api.Models.WebFetch;

namespace MagpieMcp.Api.Services.Abstract;

/// <summary>
/// Fetches a URL, strips noise, extracts the main article content,
/// converts it to Markdown, and sanitises it against prompt-injection patterns.
/// </summary>
public interface IWebFetchService
{
    /// <summary>
    /// Fetches the given URL and returns clean, LLM-safe Markdown.
    /// </summary>
    /// <param name="url">Absolute URL to fetch.</param>
    /// <param name="maxChars">
    ///   Maximum characters to return (default 12 000 ≈ ~3 000 tokens).
    ///   Truncation happens after sanitisation.
    /// </param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A <see cref="WebFetchResult"/> with the Markdown and metadata.</returns>
    Task<WebFetchResult> FetchAsync(
        string url,
        int maxChars = 12_000,
        CancellationToken cancellationToken = default);
}
