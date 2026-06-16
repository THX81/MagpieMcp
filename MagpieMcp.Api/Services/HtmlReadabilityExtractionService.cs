using MagpieMcp.Api.Models.Configuration;
using MagpieMcp.Api.Services.Abstract;
using SmartReader;

namespace MagpieMcp.Api.Services;

public class HtmlReadabilityExtractionService : IToolService
{
    private readonly ILogger<HtmlReadabilityExtractionService> _logger;

    public HtmlReadabilityExtractionService(ILogger<HtmlReadabilityExtractionService> logger)
    {
        _logger = logger;
    }

    public ToolServiceType ServiceType => ToolServiceType.HtmlReadabilityExtractionService;

    public async Task<string> ProcessAsync(string input, ToolStepConfig config, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input))
            return input;

        try
        {
            // Parse the article content using SmartReader
            var article = Reader.ParseArticle("http://example.com", input);

            // Return only the main content if available, otherwise return the original
            return !string.IsNullOrWhiteSpace(article.Content) ? article.Content : input;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Readability extraction failed for input of length {Length}", input.Length);
            // If extraction fails, return the original input
            return input;
        }
    }
}