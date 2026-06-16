using MagpieMcp.Api.Models.Configuration;
using MagpieMcp.Api.Services.Abstract;
using ReverseMarkdown;

namespace MagpieMcp.Api.Services;

public class HtmlToMarkdownService : IToolService
{
    private static readonly Converter _mdConverter = new(new Config
    {
        UnknownTags = Config.UnknownTagsOption.PassThrough,
        GithubFlavored = true,
        RemoveComments = true,
        SmartHrefHandling = true,
    });

    private readonly ILogger<HtmlToMarkdownService> _logger;

    public HtmlToMarkdownService(ILogger<HtmlToMarkdownService> logger)
    {
        _logger = logger;
    }

    public ToolServiceType ServiceType => ToolServiceType.HtmlToMarkdownService;

    public async Task<string> ProcessAsync(string input, ToolStepConfig config, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input))
            return input;

        try
        {
            var markdown = _mdConverter.Convert(input);
            return markdown;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "HTML to Markdown conversion failed for input of length {Length}", input.Length);
            // If conversion fails, return the original input
            return input;
        }
    }
}