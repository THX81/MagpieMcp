using System.ComponentModel;
using MagpieMcp.Api.Models.Configuration;
using MagpieMcp.Api.Services;
using MagpieMcp.Api.Services.Abstract;
using ModelContextProtocol.Server;

namespace MagpieMcp.Api;

public static class Startup
{
    public static void AddAppServices(this IServiceCollection services, IConfiguration configuration)
    {
        // Register CORS settings
        var corsSettings = new CorsSettingsModel();
        configuration.GetSection("Cors").Bind(corsSettings);
        services.AddSingleton(corsSettings);

        // Register MCP tools
        var mcpTools = new McpToolsModel();
        configuration.GetSection("McpTools").Bind(mcpTools);

        mcpTools.DefaultHeaders = mcpTools.DefaultHeaders
            .Where(h => !string.IsNullOrWhiteSpace(h.Key))
            .ToDictionary();

        mcpTools.Tools = [.. mcpTools.Tools.Where(t => t.Enabled)];

        foreach (var tool in mcpTools.Tools)
        {
            // No need to filter headers anymore since we're using the new structure
        }
        services.AddSingleton(mcpTools);

        // Services
        services.AddSingleton<IMcpToolsService, McpToolsService>();

        // Register new tool services
        services.AddSingleton<IToolService, OnlyExternalUrlService>();
        services.AddSingleton<IToolService, HttpService>();
        services.AddSingleton<IToolService, HtmlSanitizationService>();
        services.AddSingleton<IToolService, HtmlReadabilityExtractionService>();
        services.AddSingleton<IToolService, HtmlToMarkdownService>();
        services.AddSingleton<IToolService, SearXngJsonToMarkdownService>();
        services.AddSingleton<IToolService, InjectionSanitizationService>();

        // Http Client
        services.AddHttpClient("default", httpClient =>
        {
            httpClient.Timeout = TimeSpan.FromSeconds(10);
            foreach (var header in mcpTools.DefaultHeaders)
            {
                httpClient.DefaultRequestHeaders.Add(header.Key, header.Value);
            }
        })
        .ConfigurePrimaryHttpMessageHandler(() =>
            new HttpClientHandler
            {
                AllowAutoRedirect = true,
                MaxAutomaticRedirections = 5,
                // Do NOT disable SSL verification in production
                ServerCertificateCustomValidationCallback = null,
            });

        // Add CORS Services
        if (corsSettings.Enabled)
        {
            services.AddCors(options =>
            {
                options.AddDefaultPolicy(builder =>
                {
                    if (corsSettings.AllowAnyOrigin)
                        builder.AllowAnyOrigin();
                    if (corsSettings.AllowAnyMethod)
                        builder.AllowAnyMethod();
                    if (corsSettings.AllowAnyHeader)
                        builder.AllowAnyHeader();
                });
            });
        }

        // MCP Server with dynamic tool registration
        var mcpBuilder = services
            .AddMcpServer()
            .WithHttpTransport(options => options.Stateless = true);

        // Build service provider to resolve configuration instances
        #pragma warning disable ASP0000 // Intentional: needed to resolve configuration
        var serviceProvider = services.BuildServiceProvider();
        #pragma warning restore ASP0000

        var dynamicTools = mcpTools.Tools.Select(toolConfig =>
        {
            Task<string> ToolDelegate(
                IMcpToolsService toolsService,
                [Description("The search query or URL")] string input,
                CancellationToken cancellationToken)
            {
                return RunAsync(toolsService, input, toolConfig, cancellationToken, null);
            }

            // Only paging-capable tools expose page/results, so web_fetch keeps its current schema.
            Task<string> PagedToolDelegate(
                IMcpToolsService toolsService,
                [Description("The search query or URL")] string input,
                CancellationToken cancellationToken,
                [Description("1-based page of results (1-10)")] int? page = null,
                [Description("Maximum number of results to return (1-25)")] int? results = null)
            {
                Dictionary<string, string>? toolArgs = page is null && results is null
                    ? null
                    : [];

                if (page is not null)
                    toolArgs?["page"] = page.Value.ToString();
                if (results is not null)
                    toolArgs?["results"] = results.Value.ToString();

                return RunAsync(toolsService, input, toolConfig, cancellationToken, toolArgs);
            }

            Delegate delegate_ = toolConfig.SupportsPaging ? (Delegate)PagedToolDelegate : (Delegate)ToolDelegate;

            return McpServerTool.Create(
                delegate_,
                new McpServerToolCreateOptions
                {
                    Name = toolConfig.Name,
                    Description = toolConfig.Description,
                    Services = serviceProvider
                });
        }).ToList();

        if (dynamicTools.Count > 0)
        {
            mcpBuilder.WithTools(dynamicTools);
        }
    }

    private static Task<string> RunAsync(
        IMcpToolsService toolsService,
        string input,
        McpToolModel toolConfig,
        CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? toolArgs)
    {
        try
        {
            return toolsService.ExecuteToolAsync(input, toolConfig, cancellationToken, toolArgs);
        }
        catch (Exception e)
        {
            return Task.FromResult(e.Message);
        }
    }
}