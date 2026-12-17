namespace MagpieMcp.Api.Models.Configuration;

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

public class McpToolModel
{
    public bool Enabled { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public List<ToolStepConfig> PreProcessSteps { get; set; } = [];
    public List<ToolStepConfig> PostProcessSteps { get; set; } = [];

    /// Exposes the optional page/results arguments on the tool schema.
    public bool SupportsPaging { get; set; }
}

public class ToolStepConfig
{
    public ToolServiceType ServiceType { get; set; }
    public string UrlTemplate { get; set; } = string.Empty;
    public Dictionary<string, string> Headers { get; set; } = [];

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