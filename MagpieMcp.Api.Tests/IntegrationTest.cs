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
    /// Create a simple tool configuration that uses our PassOnlyExternalUrlService
    /// </summary>
    [Fact]
    public async Task TestSimpleTool()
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
                    ServiceType = ToolServiceType.PassOnlyExternalUrlService,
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
        var invalidUrl = "not-a-url";
        var result2 = await _mcpToolsService.ExecuteToolAsync(invalidUrl, toolConfig, CancellationToken.None);

        _testOutputHelper.WriteLine($"Invalid URL result: {result2}");
        Assert.Equal(string.Empty, result2);

        // Test blocked scheme
        var blockedUrl = "file:///etc/passwd";
        var result3 = await _mcpToolsService.ExecuteToolAsync(blockedUrl, toolConfig, CancellationToken.None);

        _testOutputHelper.WriteLine($"Blocked URL result: {result3}");
        Assert.Equal(string.Empty, result3);

        // Test blocked scheme
        var localUrl = "https://localhost/";
        var result4 = await _mcpToolsService.ExecuteToolAsync(localUrl, toolConfig, CancellationToken.None);

        _testOutputHelper.WriteLine($"Local URL result: {result4}");
        Assert.Equal(string.Empty, result3);

        // Test blocked scheme
        var localUrl1 = "https://0.0.0.0/";
        var result5 = await _mcpToolsService.ExecuteToolAsync(localUrl1, toolConfig, CancellationToken.None);

        _testOutputHelper.WriteLine($"Local URL result: {result5}");
        Assert.Equal(string.Empty, result5);

        // Test blocked scheme
        var localUrl2 = "https://192.168.0.222/";
        var result6 = await _mcpToolsService.ExecuteToolAsync(localUrl2, toolConfig, CancellationToken.None);

        _testOutputHelper.WriteLine($"Local URL result: {result6}");
        Assert.Equal(string.Empty, result6);
    }

    [Fact]
    public async Task TestFetch()
    {
        var toolConfig = _mcpTools.Tools.FirstOrDefault(t => t.Name == "web_fetch");

        // Test valid external URL
        var validUrl = "https://www.wikipedia.com";
        Console.WriteLine($"validUrl: {validUrl}");
        var result = await _mcpToolsService.ExecuteToolAsync(validUrl, toolConfig, CancellationToken.None);

        _testOutputHelper.WriteLine($"Valid URL result: {result}");
        Assert.NotEmpty(result);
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
