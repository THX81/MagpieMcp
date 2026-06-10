namespace MagpieMcp.Api.Models.WebFetch;

public sealed record WebFetchResult(
    bool Success,
    string? Markdown,
    string? Title,
    string? Url,
    string? Error,
    bool WasTruncated,
    int InjectionPatternsFound);
