namespace MagpieMcp.Api.Models.Configuration;

/// <summary>
/// Values accepted for the search time_range argument; the member names are the wire values.
/// </summary>
public enum TimeRange
{
    day,
    week,
    month,
    year,
}

public class CorsSettingsModel
{
    public bool Enabled { get; set; }
    public bool AllowAnyOrigin { get; set; }
    public bool AllowAnyMethod { get; set; }
    public bool AllowAnyHeader { get; set; }
}

public class McpToolsModel
{
    public IReadOnlyCollection<McpToolModel> Tools { get; set; } = [];
    public Dictionary<string, string> DefaultHeaders { get; set; } = [];
    public Dictionary<string, string> PromptInjectionPatterns { get; set; } = [];
}

/// <summary>
/// An optional argument a tool accepts next to its mandatory input. The type name is resolved
/// when configuration loads, and decides both the schema shown to the client and how an
/// incoming value is converted. Supported: integers, string, bool and enums.
/// </summary>
public class ToolParameterModel
{
    public string Name { get; set; } = string.Empty;

    /// Full type name, e.g. "System.Int32" or "MagpieMcp.Api.Models.Configuration.TimeRange".
    public string Type { get; set; } = string.Empty;

    public string Description { get; set; } = string.Empty;
}

public class McpToolModel
{
    public bool Enabled { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public List<ToolStepConfig> PreProcessSteps { get; set; } = [];
    public List<ToolStepConfig> PostProcessSteps { get; set; } = [];

    /// Optional arguments this tool exposes on its schema; empty means only the mandatory input.
    public List<ToolParameterModel> Parameters { get; set; } = [];
}

public class ToolStepConfig
{
    public ToolServiceType ServiceType { get; set; }
    public string UrlTemplate { get; set; } = string.Empty;
    public Dictionary<string, string> Headers { get; set; } = [];

    /// Named HttpClient to use ("default", or "render" for slow JS-rendering steps).
    public string ClientName { get; set; } = string.Empty;

    /// Default number of results when the caller does not ask for a count.
    public int ResultsCount { get; set; }

    /// Hard ceiling on a caller-requested count.
    public int MaxResultsCount { get; set; }

    public bool IncludePublishedDate { get; set; } = true;
    public bool IncludeEngines { get; set; } = true;
}

public enum ToolServiceType
{
    HttpService,
    OnlyExternalUrlService,
    HtmlSanitizationService,
    HtmlReadabilityExtractionService,
    HtmlToMarkdownService,
    SearXngJsonToMarkdownService,
    InjectionSanitizationService
}