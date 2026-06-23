using MagpieMcp.Api.Models.Configuration;
using MagpieMcp.Api.Services.Abstract;

namespace MagpieMcp.Api.Services;

public class HttpService(
    IHttpClientFactory httpClientFactory,
    ILogger<HttpService> logger) : IToolService
{
    public ToolServiceType ServiceType => ToolServiceType.HttpService;

    public async Task<string> ProcessAsync(string input, string original, ToolStepConfig config, CancellationToken cancellationToken)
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

        var url = string.Format(config.UrlTemplate, input);

        using var client = httpClientFactory.CreateClient("default");

        if (config.Headers != null)
        {
            foreach (var header in config.Headers)
            {
                if (client.DefaultRequestHeaders.Contains(header.Key))
                {
                    client.DefaultRequestHeaders.Remove(header.Key);
                }
                client.DefaultRequestHeaders.Add(header.Key, header.Value);
            }
        }

        logger.LogInformation("Executing HTTP request for {Url}", url);

        var response = await client.GetAsync(url, cancellationToken);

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