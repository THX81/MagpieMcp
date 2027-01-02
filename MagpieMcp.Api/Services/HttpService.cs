using System.Text.RegularExpressions;
using MagpieMcp.Api.Models.Configuration;
using MagpieMcp.Api.Services.Abstract;

namespace MagpieMcp.Api.Services;

public class HttpService(
    IHttpClientFactory httpClientFactory,
    ILogger<HttpService> logger) : IToolService
{
    public ToolServiceType ServiceType => ToolServiceType.HttpService;

    public async Task<string> ProcessAsync(string input, string original, ToolStepConfig config, ToolArguments? args, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(config.UrlTemplate))
        {
            throw new ArgumentException("URL template cannot be null or empty", nameof(config.UrlTemplate));
        }

        if (string.IsNullOrWhiteSpace(input))
        {
            throw new ArgumentException("URL cannot be null or empty", nameof(input));
        }

        var url = BuildUrl(config.UrlTemplate, input, args);

        var clientName = string.IsNullOrWhiteSpace(config.ClientName) ? "default" : config.ClientName;
        using var client = httpClientFactory.CreateClient(clientName);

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

            // The status line alone ("HTTP 502: Bad Gateway") tells a harness nothing; the body
            // is a one-line reason written by our own services. Bounded so a remote error page
            // cannot be echoed into the tool result.
            var detail = await response.Content.ReadAsStringAsync(cancellationToken);
            detail = detail.Trim().Replace("\r", " ").Replace("\n", " ");
            if (detail.Length > 200)
                detail = detail[..200];

            throw new HttpRequestException(detail.Length > 0 ? $"HTTP {statusCode}: {detail}" : $"HTTP {statusCode}: {reason}");
        }

        var content = await response.Content.ReadAsStringAsync(cancellationToken);
        return content;
    }

    // "&" marks an optional query segment. A segment may name its argument separately from what
    // is sent: "{&pageno=page}" sends the "page" argument as "pageno=2".
    private static readonly Regex Placeholder = new(@"\{(&?)(\w+)(?:=(\w+))?\}", RegexOptions.Compiled, TimeSpan.FromSeconds(1));

    /// <summary>
    /// Substitutes every placeholder in the template in one pass, so a value inserted for one
    /// placeholder is never scanned again.
    /// <list type="bullet">
    /// <item>{0} and {url}: the input, verbatim (web_fetch passes a URL through untouched).</item>
    /// <item>{query}: the input, percent-encoded for use as a query-string value.</item>
    /// <item>{name}: a declared argument by name; an error when it was not sent.</item>
    /// <item>{&amp;name}: a declared argument as a whole query segment, "&amp;name=value"; nothing when it was not sent.</item>
    /// <item>{&amp;sent=as}: the segment is named "sent" but carries the argument "as".</item>
    /// </list>
    /// </summary>
    public static string BuildUrl(string template, string input, ToolArguments? args)
        => Placeholder.Replace(template, match =>
        {
            var segment = match.Groups[1].Value == "&";
            var name = match.Groups[2].Value;
            var argument = match.Groups[3].Success ? match.Groups[3].Value : name;

            var text = name switch
            {
                "0" or "url" => input,
                "query" => Uri.EscapeDataString(input),
                _ => args?.Text(argument),
            };

            if (text is null)
            {
                if (!segment)
                    throw new KeyNotFoundException($"Argument '{argument}' is required by the URL template but was not provided.");
                return string.Empty;
            }

            // The input is either taken verbatim on purpose or already encoded above.
            var value = name is "0" or "url" or "query" ? text : Uri.EscapeDataString(text);
            return segment ? $"&{name}={value}" : value;
        });
}