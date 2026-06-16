using System.Text.RegularExpressions;
using MagpieMcp.Api.Models.Configuration;
using MagpieMcp.Api.Services.Abstract;
using Microsoft.AspNetCore.WebUtilities;

namespace MagpieMcp.Api.Services;

public class HttpService(
    IHttpClientFactory httpClientFactory,
    ILogger<HttpService> logger) : IToolService
{
    public ToolServiceType ServiceType => ToolServiceType.HttpService;

    public async Task<string> ProcessAsync(string input, ToolStepConfig config, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(config.UrlTemplate))
        {
            throw new ArgumentException("URL template cannot be null or empty", nameof(config.UrlTemplate));
        }

        //var encodedQuery = HttpUtility.UrlEncode(query);
        //var encodedQuery = Uri.EscapeDataString(query);

        // Format the URL with the input query
        var url = string.Format(config.UrlTemplate, input);

        using var client = httpClientFactory.CreateClient("default");

        // Apply headers from configuration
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
        response.EnsureSuccessStatusCode();

        var content = await response.Content.ReadAsStringAsync(cancellationToken);
        return content;
    }
}