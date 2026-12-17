using System.Text.RegularExpressions;
using MagpieMcp.Api.Models.Configuration;
using MagpieMcp.Api.Services.Abstract;

namespace MagpieMcp.Api.Services;

public class InjectionSanitizationService(McpToolsModel model, ILogger<InjectionSanitizationService> logger) : IToolService
{
    private readonly IReadOnlyList<(string Label, Regex Pattern)> _injectionRegexes = model.PromptInjectionPatterns
        .Select(kv => (
            kv.Key,
            new Regex(kv.Value, RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100))
        ))
        .ToList();

    public ToolServiceType ServiceType => ToolServiceType.InjectionSanitizationService;

    public async Task<string> ProcessAsync(string input, string original, ToolStepConfig config, CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? toolArgs = null)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return input;
        }

        // Sanitize the content for prompt injection patterns
        var (sanitized, patternsFound) = Sanitise(input);

        if (patternsFound > 0)
        {
            logger.LogWarning("InjectionSanitizationService: {Count} injection pattern(s) redacted", patternsFound);
        }

        return sanitized;
    }

    /// <summary>
    /// Scans the markdown for known injection patterns.
    /// Replaces each match with a visible redaction marker and counts hits.
    /// </summary>
    public (string Sanitised, int PatternsFound) Sanitise(string content)
    {
        int found = 0;
        foreach (var (label, regex) in _injectionRegexes)
        {
            var replaced = regex.Replace(content, _ =>
            {
                found++;
                return $"[REDACTED:{label}]";
            });
            content = replaced;
        }
        return (content, found);
    }
}