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

        services.AddSingleton<IToolService, OnlyExternalUrlService>();
        services.AddSingleton<IToolService, HttpService>();
        services.AddSingleton<IToolService, HtmlSanitizationService>();
        services.AddSingleton<IToolService, HtmlReadabilityExtractionService>();
        services.AddSingleton<IToolService, HtmlToMarkdownService>();
        services.AddSingleton<IToolService, SearXngJsonToMarkdownService>();
        services.AddSingleton<IToolService, InjectionSanitizationService>();

        // Http clients: both share one handler configuration.
        HttpClientHandler BuildHandler() => new()
        {
            AllowAutoRedirect = true,
            MaxAutomaticRedirections = 5,
            // Do NOT disable SSL verification in production
            ServerCertificateCustomValidationCallback = null,
        };

        services.AddHttpClient("default", httpClient =>
        {
            // Plain HTTP fetches: fail fast.
            httpClient.Timeout = TimeSpan.FromSeconds(10);
            foreach (var header in mcpTools.DefaultHeaders)
            {
                httpClient.DefaultRequestHeaders.Add(header.Key, header.Value);
            }
        })
        .ConfigurePrimaryHttpMessageHandler(BuildHandler);

        // Rendering runs JavaScript, which legitimately takes longer than a plain GET.
        services.AddHttpClient("render", httpClient => httpClient.Timeout = TimeSpan.FromSeconds(60))
        .ConfigurePrimaryHttpMessageHandler(BuildHandler);

        // Owned by OnlyExternalUrlService: it probes the URL and chases redirects itself,
        // so this client must not auto-redirect (each hop is checked instead).
        services.AddHttpClient("external", httpClient =>
        {
            httpClient.Timeout = TimeSpan.FromSeconds(10);
            foreach (var header in mcpTools.DefaultHeaders)
            {
                httpClient.DefaultRequestHeaders.Add(header.Key, header.Value);
            }
        })
        .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });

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

        var dynamicTools = mcpTools.Tools
            .Select(toolConfig => ConfiguredMcpTool.Create(toolConfig, serviceProvider))
            .ToList();

        if (dynamicTools.Count > 0)
        {
            mcpBuilder.WithTools(dynamicTools);
        }
    }
}