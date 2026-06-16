using System.Text.Json;
using MagpieMcp.Api.Models.Configuration;
using MagpieMcp.Api.Services.Abstract;

namespace MagpieMcp.Api.Services;

public class SearXngJsonToMarkdownService : IToolService
{
    private readonly ILogger<SearXngJsonToMarkdownService> _logger;

    public SearXngJsonToMarkdownService(ILogger<SearXngJsonToMarkdownService> logger)
    {
        _logger = logger;
    }

    public ToolServiceType ServiceType => ToolServiceType.SearXngJsonToMarkdownService;

    public async Task<string> ProcessAsync(string input, ToolStepConfig config, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input))
            return input;

        try
        {
            using var doc = JsonDocument.Parse(input);
            var root = doc.RootElement;

            if (!root.TryGetProperty("results", out var results) || results.GetArrayLength() == 0)
            {
                return "No results found.";
            }

            var output = new List<string>();
            var count = 0;

            foreach (var result in results.EnumerateArray())
            {
                if (count >= 10) break;

                var title = result.TryGetProperty("title", out var t) ? t.GetString() : "";
                var resultUrl = result.TryGetProperty("url", out var u) ? u.GetString() : "";
                var snippet = result.TryGetProperty("content", out var c) ? c.GetString() : "";

                if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(resultUrl))
                    continue;

                output.Add($"{count + 1}. [{title}]({resultUrl})\n   {snippet}");
                count++;
            }

            if (output.Count == 0)
                return "No results found.";

            return string.Join("\n\n", output);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "SearXng JSON to Markdown conversion failed for input of length {Length}", input.Length);
            // If parsing fails, return the original input
            return input;
        }
    }
}