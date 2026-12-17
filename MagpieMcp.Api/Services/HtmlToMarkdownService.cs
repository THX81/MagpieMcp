using MagpieMcp.Api.Models.Configuration;
using MagpieMcp.Api.Services.Abstract;
using ReverseMarkdown;

namespace MagpieMcp.Api.Services;

public class HtmlToMarkdownService : IToolService
{
    private static readonly Converter _mdConverter = new(new Config
    {
        GithubFlavored = true,
        Tags = { Unknown = Config.UnknownTagsOption.PassThrough },
        Formatting = { RemoveComments = true },
        Links = { SmartHref = true },
    });

    private readonly ILogger<HtmlToMarkdownService> _logger;

    public HtmlToMarkdownService(ILogger<HtmlToMarkdownService> logger)
    {
        _logger = logger;
    }

    public ToolServiceType ServiceType => ToolServiceType.HtmlToMarkdownService;

    public async Task<string> ProcessAsync(string input, string original, ToolStepConfig config, CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? toolArgs = null)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return input;
        }

        var markdown = _mdConverter.Convert(input);
        return markdown;
    }
}