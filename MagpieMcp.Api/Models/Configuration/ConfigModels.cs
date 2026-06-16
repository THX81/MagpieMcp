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
}

public class ToolStepConfig
{
    public ToolServiceType ServiceType { get; set; }
    public string UrlTemplate { get; set; } = string.Empty;
    public Dictionary<string, string> Headers { get; set; } = [];
}

public enum ToolServiceType
{
    HttpService,
    PassOnlyExternalUrlService,
    HtmlSanitizationService,
    HtmlReadabilityExtractionService,
    HtmlToMarkdownService,
    SearXngJsonToMarkdownService,
    InjectionSanitizationService
}