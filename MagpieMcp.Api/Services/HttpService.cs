using MagpieMcp.Api.Models.Configuration;
using MagpieMcp.Api.Services.Abstract;

namespace MagpieMcp.Api.Services;

public class HttpService(
    IHttpClientFactory httpClientFactory,
    ILogger<HttpService> logger) : IToolService
{
    public ToolServiceType ServiceType => ToolServiceType.HttpService;

    public async Task<string> ProcessAsync(string input, string original, ToolStepConfig config, CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? toolArgs = null)
    {
        if (string.IsNullOrWhiteSpace(config.UrlTemplate))
        {
            throw new ArgumentException("URL template cannot be null or empty", nameof(config.UrlTemplate));
        }

        if (string.IsNullOrWhiteSpace(input))
        {
            throw new ArgumentException("URL cannot be null or empty", nameof(input));
        }

        //var encodedQuery = HttpUtility.UrlEncode(query);
        //var encodedQuery = Uri.EscapeDataString(query);

        // {0} and {url} insert the validated input verbatim (web_fetch depends on this being
        // an unmodified URL); {query} percent-encodes it for use as a query-string value.
        var url = config.UrlTemplate
            .Replace("{query}", Uri.EscapeDataString(input))
            .Replace("{url}", input)
            .Replace("{0}", input)
            .Replace("{page}", ToolArguments.Page(toolArgs).ToString());

        using var client = httpClientFactory.CreateClient("default");

        // Headers belong to the request, not to the pooled client: the "default" client is shared
        // by every tool, so mutating its defaults would leak one tool's headers into another.
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        foreach (var header in config.Headers)
        {
            request.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        logger.LogInformation("Executing HTTP request for {Url}", url);

        var response = await client.SendAsync(request, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            var statusCode = (int)response.StatusCode;
            var reason = response.ReasonPhrase ?? response.StatusCode.ToString();
            throw new HttpRequestException($"HTTP {statusCode}: {reason}");
        }

        var content = await response.Content.ReadAsStringAsync(cancellationToken);
        return content;
    }
}