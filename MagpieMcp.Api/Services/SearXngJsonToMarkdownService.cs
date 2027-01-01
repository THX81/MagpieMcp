using System.Globalization;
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

    public async Task<string> ProcessAsync(string input, string original, ToolStepConfig config, ToolArguments? args, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(input))
        {
            return input;
        }

        using var doc = JsonDocument.Parse(input);
        var root = doc.RootElement;

        var page = args?.GetOrDefault("page", 1) ?? 1;
        var limit = ResultsLimit(args, config);

        if (!root.TryGetProperty("results", out var results) || results.GetArrayLength() == 0)
        {
            // Tell the caller pagination is exhausted instead of leaving it to retry blindly.
            return page > 1 ? $"No results found on page {page}." : "No results found.";
        }

        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var entries = new List<string>();
        var duplicates = 0;

        foreach (var result in results.EnumerateArray())
        {
            var title = GetText(result, "title");
            var resultUrl = GetText(result, "url");

            if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(resultUrl))
                continue;

            // SearXNG's aggregator frequently hands back the same URL from two engines; both
            // would otherwise eat slots in the caller's budget.
            if (!string.IsNullOrWhiteSpace(resultUrl) && !seen.Add(resultUrl))
            {
                duplicates++;
                continue;
            }

            entries.Add(FormatEntry(title, resultUrl, result, config, entries.Count + 1));
        }

        if (entries.Count == 0)
            return page > 1 ? $"No results found on page {page}." : "No results found.";

        var shown = Math.Min(limit, entries.Count);
        // "of N on this page", not "of N results": SearXNG reports no global total, and a
        // shown/available ratio of 25/25 must not read as "there is nothing further".
        var header = $"web_search: \"{original}\" - page {page}, showing {shown} of {entries.Count} on this page";
        if (duplicates > 0)
            header += $" ({duplicates} duplicate{(duplicates == 1 ? "" : "s")} removed)";
        if (entries.Count > shown)
            header += ", truncated";

        return string.Join("\n\n", header, string.Join("\n\n", entries.Take(shown)));
    }

    private static int ResultsLimit(ToolArguments? args, ToolStepConfig config)
    {
        var requested = args?.GetOrDefault("results", config.ResultsCount > 0 ? config.ResultsCount : ToolArguments.DefaultResultsCount)
            ?? ToolArguments.DefaultResultsCount;

        // SearXNG has no count parameter, so this can only narrow what the page already holds.
        var max = config.MaxResultsCount > 0
            ? Math.Min(config.MaxResultsCount, ToolArguments.DefaultMaxResultsCount)
            : ToolArguments.DefaultMaxResultsCount;

        return Math.Clamp(requested, 1, max);
    }

    private static string FormatEntry(string title, string url, JsonElement result, ToolStepConfig config, int index)
    {
        var entry = $"{index}. [{title}]({url})";

        var metadata = new List<string>();

        if (Uri.TryCreate(url, UriKind.Absolute, out var parsed) && !string.IsNullOrWhiteSpace(parsed.Host))
            metadata.Add(parsed.Host);

        if (config.IncludeEngines && result.TryGetProperty("engines", out var engines) && engines.ValueKind == JsonValueKind.Array)
        {
            var names = engines.EnumerateArray()
                .Select(e => e.GetString())
                .Where(s => !string.IsNullOrWhiteSpace(s))
                .ToList();
            if (names.Count > 0)
                metadata.Add(string.Join(", ", names));
        }

        if (config.IncludePublishedDate)
        {
            var published = FormatPublishedDate(result);
            if (published is not null)
                metadata.Add(published);
        }

        if (metadata.Count > 0)
            entry += $"\n   {string.Join(" - ", metadata)}";

        var snippet = GetText(result, "content");
        if (!string.IsNullOrWhiteSpace(snippet))
            entry += $"\n   {snippet}";

        return entry;
    }

    private static string? FormatPublishedDate(JsonElement result)
    {
        if (!result.TryGetProperty("publishedDate", out var publishedDate))
            return null;

        if (publishedDate.ValueKind == JsonValueKind.String)
        {
            var value = publishedDate.GetString();
            if (string.IsNullOrWhiteSpace(value))
                return null;
            return DateTime.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var date)
                ? date.ToString("yyyy-MM-dd")
                : value;
        }

        if (publishedDate.ValueKind == JsonValueKind.Number && publishedDate.TryGetInt64(out var epoch))
            return DateTimeOffset.FromUnixTimeSeconds(epoch).ToString("yyyy-MM-dd");

        return null;
    }

    private static string GetText(JsonElement result, string property)
        => result.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? string.Empty
            : string.Empty;
}
