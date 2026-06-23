using MagpieMcp.Api.Constants;
using MagpieMcp.Api.Models.Configuration;
using MagpieMcp.Api.Services;
using MagpieMcp.Api.Services.Abstract;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Xunit.Abstractions;

namespace MagpieMcp.Api.Tests;

public class IntegrationTest
{
    private readonly ITestOutputHelper _testOutputHelper;
    private IHost _appHost;
    private McpToolsModel _mcpTools;
    private IMcpToolsService _mcpToolsService;

    public IntegrationTest(ITestOutputHelper testOutputHelper)
    {
        _testOutputHelper = testOutputHelper;
        Setup();
    }

    private void Setup(string env = null)
    {
        _appHost = Host.CreateDefaultBuilder()
            .UseEnvironment(Environment.GetEnvironmentVariable(EnvVarNames.DotNetEnv) ?? env ?? Environments.Development)
            .ConfigureServices((context, services) => services.AddAppServices(context.Configuration))
            .Build();

        _mcpTools = _appHost.Services.GetRequiredService<McpToolsModel>();
        _mcpToolsService = _appHost.Services.GetRequiredService<IMcpToolsService>();
    }

    /// <summary>
    /// Create a simple tool configuration that uses our OnlyExternalUrlService
    /// </summary>
    [Fact]
    public async Task TestOnlyExternalUrlService()
    {
        var toolConfig = new McpToolModel
        {
            Enabled = true,
            Name = "Url_Validation",
            Description = "Test tool for URL validation",
            PostProcessSteps = new List<ToolStepConfig>
            {
                new ToolStepConfig
                {
                    ServiceType = ToolServiceType.OnlyExternalUrlService,
                    UrlTemplate = string.Empty,
                    Headers = []
                }
            }
        };

        // Test valid external URL
        var validUrl = "https://www.example.com";
        var result = await _mcpToolsService.ExecuteToolAsync(validUrl, toolConfig, CancellationToken.None);

        _testOutputHelper.WriteLine($"Valid URL result: {result}");
        Assert.Equal(validUrl, result);

        // Test invalid URL
        var partialUrl = "partial-url";
        var result2 = await _mcpToolsService.ExecuteToolAsync(partialUrl, toolConfig, CancellationToken.None);

        _testOutputHelper.WriteLine($"Partial URL result: {result2}");
        Assert.Equal($"https://{partialUrl}", result2);

        // Test blocked scheme - this should throw an exception
        var blockedUrl = "file:///etc/passwd";
        var exception1 = await Assert.ThrowsAsync<ArgumentException>(() => _mcpToolsService.ExecuteToolAsync(blockedUrl, toolConfig, CancellationToken.None));
        Assert.Contains("Blocked request scheme", exception1.Message);

        // Test blocked scheme - this should throw an exception
        var localUrl = "https://localhost/";
        var exception2 = await Assert.ThrowsAsync<ArgumentException>(() => _mcpToolsService.ExecuteToolAsync(localUrl, toolConfig, CancellationToken.None));
        Assert.Contains("Blocked request host", exception2.Message);

        // Test blocked scheme - these should throw exceptions
        var localUrl1 = "https://0.0.0.0/";
        var exception3 = await Assert.ThrowsAsync<ArgumentException>(() => _mcpToolsService.ExecuteToolAsync(localUrl1, toolConfig, CancellationToken.None));
        Assert.Contains("Blocked request host", exception3.Message);

        // Test blocked scheme - these should throw exceptions
        var localUrl2 = "https://192.168.0.222/";
        var exception4 = await Assert.ThrowsAsync<ArgumentException>(() => _mcpToolsService.ExecuteToolAsync(localUrl2, toolConfig, CancellationToken.None));
        Assert.Contains("Blocked request host", exception4.Message);
    }

    [Fact]
    public async Task TestSearch()
    {
        var toolConfig = _mcpTools.Tools.FirstOrDefault(t => t.Name == "web_search");

        var search1 = "latest news from echo24.cz";
        var result1 = await _mcpToolsService.ExecuteToolAsync(search1, toolConfig, CancellationToken.None);
        Console.WriteLine($"Search result1: {result1}");
        _testOutputHelper.WriteLine($"Search result1: {result1}");
        Assert.NotEmpty(result1);
    }

    [Fact]
    public async Task TestFetch()
    {
        var toolConfig = _mcpTools.Tools.FirstOrDefault(t => t.Name == "web_fetch");

        // Test valid external URL
        var validUrl1 = "https://www.echo24.cz/";
        var result1 = await _mcpToolsService.ExecuteToolAsync(validUrl1, toolConfig, CancellationToken.None);
        Console.WriteLine($"URL result1: {result1}");
        _testOutputHelper.WriteLine($"URL result1: {result1}");
        Assert.NotEmpty(result1);

        // Test valid external URL
        var validUrl2 = "https://www.wikipedia.com";
        var result2 = await _mcpToolsService.ExecuteToolAsync(validUrl2, toolConfig, CancellationToken.None);
        Console.WriteLine($"URL result2: {result2}");
        _testOutputHelper.WriteLine($"URL result2: {result2}");
        Assert.NotEmpty(result2);

        // Test valid external URL
        var validUrl3 = "https://github.com/strumenta/SmartReader";
        var result3 = await _mcpToolsService.ExecuteToolAsync(validUrl3, toolConfig, CancellationToken.None);
        Console.WriteLine($"URL result3: {result3}");
        _testOutputHelper.WriteLine($"URL result3: {result3}");
        Assert.NotEmpty(result3);

        // Test 404 - this should throw an exception
        var notFoundUrl = "https://raw.githubusercontent.com/crawl4ai/crawl4ai/main/README.md";
        var exception2 = await Assert.ThrowsAsync<HttpRequestException>(() => _mcpToolsService.ExecuteToolAsync(notFoundUrl, toolConfig, CancellationToken.None));
        Assert.Contains("404", exception2.Message);
    }

    [Fact]
    public void TestServiceRegistration()
    {
        // Verify that our new service is properly registered
        var toolServices = _appHost.Services.GetServices<IToolService>();

        var httpService = toolServices.FirstOrDefault(s => s.ServiceType == ToolServiceType.HttpService);
        Assert.NotNull(httpService);
        Assert.IsType<HttpService>(httpService);
    }
}
