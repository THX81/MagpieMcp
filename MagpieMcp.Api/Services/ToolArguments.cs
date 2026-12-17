using MagpieMcp.Api.Models.Configuration;

namespace MagpieMcp.Api.Services;

/// <summary>
/// Parsing of the agent-supplied tool arguments shared by the pipeline steps, so a step's
/// reported page/count is the same one the request was actually built with.
/// </summary>
public static class ToolArguments
{
    public const int DefaultResultsCount = 10;
    public const int DefaultMaxResultsCount = 25;
    public const int MaxPage = 10;

    public static int Page(IReadOnlyDictionary<string, string>? toolArgs)
        => TryGetInt(toolArgs, "page", out var page) ? Math.Clamp(page, 1, MaxPage) : 1;

    public static int Results(IReadOnlyDictionary<string, string>? toolArgs, ToolStepConfig config)
    {
        var requested = TryGetInt(toolArgs, "results", out var results) ? results
                      : config.ResultsCount > 0 ? config.ResultsCount
                      : DefaultResultsCount;

        var max = config.MaxResultsCount > 0
            ? Math.Min(config.MaxResultsCount, DefaultMaxResultsCount)
            : DefaultMaxResultsCount;

        return Math.Clamp(requested, 1, max);
    }

    private static bool TryGetInt(IReadOnlyDictionary<string, string>? toolArgs, string key, out int value)
    {
        value = 0;
        return toolArgs is not null
            && toolArgs.TryGetValue(key, out var raw)
            && int.TryParse(raw, out value);
    }
}
