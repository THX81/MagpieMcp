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
        Assert.StartsWith("web_search: \"latest news from echo24.cz\" - page 1, showing", result1);

        // Page 2 must be requested from SearXNG as pageno=2 and reported back as such.
        var result2 = await _mcpToolsService.ExecuteToolAsync(search1, toolConfig, CancellationToken.None,
            new Dictionary<string, string> { ["page"] = "2" });
        _testOutputHelper.WriteLine($"Search result2: {result2}");
        Assert.Contains("page 2, showing", result2);
    }

    private static string SearchResultFixture => """
        {"results":[
          {"title":"First","url":"https://a.example/1","content":"snippet one","engines":["bing","google"],"publishedDate":"2026-12-10T08:00:00"},
          {"title":"First dupe","url":"https://a.example/1","content":"duplicate from another engine","engines":["duckduckgo"]},
          {"title":"Second","url":"https://b.example/2","content":"snippet two","engines":["bing"],"score":3.5},
          {"title":"Third","url":"https://c.example/3","content":"snippet three","engines":["google"],"publishedDate":1733011200},
          {"title":"Fourth","url":"https://d.example/4","content":"snippet four"}
        ]}
        """;

    [Theory]
    [InlineData(0, 3, 3)]
    [InlineData(2, 25, 2)]
    [InlineData(99, 4, 4)]
    public async Task TestSearchResultCountingAndDedupe(int requested, int maxResults, int shown)
    {
        var service = new SearXngJsonToMarkdownService(
            Microsoft.Extensions.Logging.Abstractions.NullLogger<SearXngJsonToMarkdownService>.Instance);

        var config = new ToolStepConfig
        {
            ServiceType = ToolServiceType.SearXngJsonToMarkdownService,
            ResultsCount = 3,
            MaxResultsCount = maxResults,
        };

        var toolArgs = requested > 0
            ? new Dictionary<string, string> { ["results"] = requested.ToString() }
            : null;

        var output = await service.ProcessAsync(SearchResultFixture, "query", config, CancellationToken.None, toolArgs);

        _testOutputHelper.WriteLine(output);

        // 5 entries, one duplicate URL removed -> 4 unique candidates.
        Assert.Contains($"showing {shown} of 4 on this page (1 duplicate removed)", output);

        var numbered = output.Split('\n').Count(l => l.StartsWith($"{shown}. "));
        Assert.Equal(1, numbered);

        Assert.Contains("a.example - bing, google - 2026-12-10", output);
        Assert.DoesNotContain("First dupe", output);
        Assert.DoesNotContain("3.5", output);

        // The unix-epoch publishedDate sits on the third entry, so it only renders when it is shown.
        if (shown >= 3)
            Assert.Contains("c.example - google - 2024-12-01", output);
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
