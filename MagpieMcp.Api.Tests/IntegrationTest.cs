using System.Net;
using System.Net.Sockets;
using System.Text.Json;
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
        var result = await _mcpToolsService.ExecuteToolAsync(validUrl, toolConfig, null, CancellationToken.None);

        _testOutputHelper.WriteLine($"Valid URL result: {result}");
        Assert.Equal(validUrl, result);

        // A host without a dot is a Docker service name, not a public site.
        var partialUrl = "partial-url";
        var exceptionPartial = await Assert.ThrowsAsync<ArgumentException>(() => _mcpToolsService.ExecuteToolAsync(partialUrl, toolConfig, null, CancellationToken.None));
        Assert.Contains("Blocked request host", exceptionPartial.Message);

        // Test blocked scheme - this should throw an exception
        var blockedUrl = "file:///etc/passwd";
        var exception1 = await Assert.ThrowsAsync<ArgumentException>(() => _mcpToolsService.ExecuteToolAsync(blockedUrl, toolConfig, null, CancellationToken.None));
        Assert.Contains("Blocked request scheme", exception1.Message);

        // Test blocked scheme - this should throw an exception
        var localUrl = "https://localhost/";
        var exception2 = await Assert.ThrowsAsync<ArgumentException>(() => _mcpToolsService.ExecuteToolAsync(localUrl, toolConfig, null, CancellationToken.None));
        Assert.Contains("Blocked request host", exception2.Message);

        // Test blocked scheme - these should throw exceptions
        var localUrl1 = "https://0.0.0.0/";
        var exception3 = await Assert.ThrowsAsync<ArgumentException>(() => _mcpToolsService.ExecuteToolAsync(localUrl1, toolConfig, null, CancellationToken.None));
        Assert.Contains("Blocked request host", exception3.Message);

        // Test blocked scheme - these should throw exceptions
        var localUrl2 = "https://192.168.0.222/";
        var exception4 = await Assert.ThrowsAsync<ArgumentException>(() => _mcpToolsService.ExecuteToolAsync(localUrl2, toolConfig, null, CancellationToken.None));
        Assert.Contains("Blocked request host", exception4.Message);
    }

    [Theory]
    // Service names on the Docker networks, and address forms the host patterns do not cover.
    [InlineData("http://mcp-api:5066/")]
    [InlineData("http://127.0.0.1:8080/")]
    [InlineData("http://[::1]/")]
    [InlineData("http://[::ffff:127.0.0.1]/")]
    [InlineData("http://[fe80::1]/")]
    [InlineData("http://[fd00::12]/")]
    [InlineData("http://100.64.1.1/")]
    [InlineData("http://198.18.0.1/")]
    public async Task TestOnlyExternalUrlServiceBlocksInternalAddresses(string url)
    {
        var toolConfig = _mcpTools.Tools.First(t => t.Name == "web_fetch");

        var exception = await Assert.ThrowsAsync<ArgumentException>(() => _mcpToolsService.ExecuteToolAsync(url, toolConfig, null, CancellationToken.None));

        Assert.Contains("Blocked request host", exception.Message);
    }

    [Fact]
    public async Task TestOnlyExternalUrlServiceAllowsPublicIpv6Literal()
    {
        var toolConfig = _mcpTools.Tools.First(t => t.Name == "web_fetch");
        const string url = "https://[2606:4700::6810:a426]/";

        // Only the URL check runs here: the pipeline's later steps are not exercised.
        var check = toolConfig.PreProcessSteps.First(step => step.ServiceType == ToolServiceType.OnlyExternalUrlService);
        var service = new OnlyExternalUrlService();

        Assert.Equal(url, await service.ProcessAsync(url, url, check, null, CancellationToken.None));
    }

    [Theory]
    [InlineData("127.0.0.1", "http://internal.example/")]
    [InlineData("10.0.0.5", "http://internal.example/")]
    [InlineData("::1", "http://internal.example/")]
    public async Task TestOnlyExternalUrlServiceBlocksResolvedPrivateAddress(string resolved, string url)
    {
        var check = new ToolStepConfig { ServiceType = ToolServiceType.OnlyExternalUrlService };
        var service = new OnlyExternalUrlService(null,
            (_, _) => Task.FromResult(new[] { IPAddress.Parse(resolved) }));

        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.ProcessAsync(url, url, check, null, CancellationToken.None));

        Assert.Contains("Blocked request host", exception.Message);
    }

    [Fact]
    public async Task TestOnlyExternalUrlServiceAllowsPublicResolvedAddress()
    {
        var check = new ToolStepConfig { ServiceType = ToolServiceType.OnlyExternalUrlService };
        var service = new OnlyExternalUrlService(null,
            (_, _) => Task.FromResult(new[] { IPAddress.Parse("93.184.216.34") }));

        Assert.Equal("http://public.example/",
            await service.ProcessAsync("http://public.example/", "http://public.example/", check, null, CancellationToken.None));
    }

    [Fact]
    public async Task TestOnlyExternalUrlServiceAllowsUnresolvableHost()
    {
        var check = new ToolStepConfig { ServiceType = ToolServiceType.OnlyExternalUrlService };
        var service = new OnlyExternalUrlService(null,
            (_, _) => throw new SocketException((int)SocketError.HostNotFound));

        // Unresolvable is not blocked here: the fetch step reports the real error.
        Assert.Equal("http://missing.example/",
            await service.ProcessAsync("http://missing.example/", "http://missing.example/", check, null, CancellationToken.None));
    }

    private sealed class StubHandler(HttpStatusCode status, Uri? location) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            // Redirect only the first hop; the target answers 200 so the loop terminates.
            return request.RequestUri!.Host == "redirector.example"
                ? Task.FromResult(new HttpResponseMessage(status) { Headers = { Location = location } })
                : Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        }
    }

    private static OnlyExternalUrlService ServiceWithStub(HttpStatusCode status, Uri? location)
        => new(new HttpClientFactoryStub(new HttpClient(new StubHandler(status, location))));

    private sealed class HttpClientFactoryStub(HttpClient client) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => client;
    }

    [Theory]
    [InlineData("http://127.0.0.1/")]
    [InlineData("http://10.0.0.5/")]
    public async Task TestOnlyExternalUrlServiceBlocksRedirectToInternalAddress(string location)
    {
        var check = new ToolStepConfig { ServiceType = ToolServiceType.OnlyExternalUrlService };
        var service = ServiceWithStub(HttpStatusCode.Found, new Uri(location));

        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.ProcessAsync("http://redirector.example/", "http://redirector.example/", check, null, CancellationToken.None));

        Assert.Contains("Blocked request host", exception.Message);
    }

    [Fact]
    public async Task TestOnlyExternalUrlServiceAllowsRedirectToPublicAddress()
    {
        var check = new ToolStepConfig { ServiceType = ToolServiceType.OnlyExternalUrlService };
        var service = ServiceWithStub(HttpStatusCode.Found, new Uri("http://public.example/"));

        // The probe validates hops only; the original input comes back unchanged.
        Assert.Equal("http://redirector.example/",
            await service.ProcessAsync("http://redirector.example/", "http://redirector.example/", check, null, CancellationToken.None));
    }

    [Fact]
    public async Task TestOnlyExternalUrlServiceRejectsRedirectLoop()
    {
        var check = new ToolStepConfig { ServiceType = ToolServiceType.OnlyExternalUrlService };
        var service = ServiceWithStub(HttpStatusCode.Found, new Uri("http://redirector.example/loop"));

        var exception = await Assert.ThrowsAsync<ArgumentException>(
            () => service.ProcessAsync("http://redirector.example/", "http://redirector.example/", check, null, CancellationToken.None));

        Assert.Contains("Too many redirects", exception.Message);
    }

    [Fact]
    public async Task TestSearch()
    {
        var toolConfig = _mcpTools.Tools.FirstOrDefault(t => t.Name == "web_search");

        var search1 = "latest news from echo24.cz";
        var result1 = await _mcpToolsService.ExecuteToolAsync(search1, toolConfig, null, CancellationToken.None);
        Console.WriteLine($"Search result1: {result1}");
        _testOutputHelper.WriteLine($"Search result1: {result1}");
        Assert.NotEmpty(result1);
        Assert.StartsWith("web_search: \"latest news from echo24.cz\" - page 1, showing", result1);

        // Page 2 must be requested from SearXNG as pageno=2 and reported back as such.
        var result2 = await _mcpToolsService.ExecuteToolAsync(search1, toolConfig, ToolArguments.FromValues(new Dictionary<string, object> { ["page"] = 2 }), CancellationToken.None);
        _testOutputHelper.WriteLine($"Search result2: {result2}");
        Assert.Contains("page 2, showing", result2);
    }

    private const string TimeRangeType = "MagpieMcp.Api.Models.Configuration.TimeRange";

    private static ToolParameter PageParameter()
        => ToolParameter.FromModel(new ToolParameterModel { Name = "page", Type = "System.Int32" });

    private static ToolParameter TimeRangeParameter()
        => ToolParameter.FromModel(new ToolParameterModel { Name = "time_range", Type = TimeRangeType });

    [Theory]
    // A target URL that itself contains a placeholder must survive verbatim: chained Replace
    // calls used to rewrite web_fetch's "{0}" value afterwards.
    [InlineData("{0}", "https://example.com/api/{page}", null, "https://example.com/api/{page}")]
    [InlineData("{0}", "https://example.com/{query}?x=1", null, "https://example.com/{query}?x=1")]
    [InlineData("http://h:8080/search?q={query}&pageno={page}", "weather {page}", 3, "http://h:8080/search?q=weather%20%7Bpage%7D&pageno=3")]
    [InlineData("http://h:8080/proxy?url={query}", "https://a.example/b?c=1", null, "http://h:8080/proxy?url=https%3A%2F%2Fa.example%2Fb%3Fc%3D1")]
    [InlineData("http://h/s?q={0}", "a b", null, "http://h/s?q=a b")]
    // "{&name}" is the whole query parameter, or nothing when the argument was not sent;
    // "{&sent=as}" names the argument separately from what is sent.
    [InlineData("http://h/search?q={query}{&pageno=page}{&time_range}", "news", null, "http://h/search?q=news")]
    [InlineData("http://h/search?q={query}{&pageno=page}{&time_range}", "news", 2, "http://h/search?q=news&pageno=2")]
    public void TestHttpUrlPlaceholderSubstitution(string template, string input, int? page, string expected)
    {
        ToolArguments args = page is null ? ToolArguments.Empty : ToolArguments.FromValues(new Dictionary<string, object> { ["page"] = page });
        _testOutputHelper.WriteLine($"{template} + {input} -> {HttpService.BuildUrl(template, input, args)}");
        Assert.Equal(expected, HttpService.BuildUrl(template, input, args));
    }

    [Fact]
    public void TestUrlPlaceholderForUnsentArgument()
    {
        var exception = Assert.Throws<KeyNotFoundException>(() => HttpService.BuildUrl("http://h/a?n={page}", "x", null));
        Assert.Contains("'page'", exception.Message);
    }

    [Theory]
    [InlineData("System.Int32")]
    [InlineData("System.String")]
    [InlineData("System.Boolean")]
    [InlineData(TimeRangeType)]
    public void TestParameterResolvesTypeByName(string typeName)
    {
        var parameter = ToolParameter.FromModel(new ToolParameterModel { Name = "p", Type = typeName });
        Assert.Equal(typeName.Split('.')[^1], parameter.Type.Name);
    }

    [Theory]
    [InlineData("System.Integer", "was not found")]
    [InlineData("MagpieMcp.Api.Models.Configuration.DoesNotExist", "was not found")]
    [InlineData("System.Object", "is not supported")]
    public void TestParameterRejectsUnusableType(string typeName, string expected)
    {
        var exception = Assert.Throws<InvalidOperationException>(
            () => ToolParameter.FromModel(new ToolParameterModel { Name = "p", Type = typeName }));
        Assert.Contains(expected, exception.Message);
    }

    [Theory]
    [InlineData("\"week\"", "week")]
    [InlineData("\"Week\"", "week")]
    public void TestParameterConvertsEnumName(string json, string expected)
    {
        var value = TimeRangeParameter().Convert(JsonDocument.Parse(json).RootElement);
        Assert.Equal(expected, value!.ToString());
    }

    [Theory]
    [InlineData("\"hour\"", "is not a valid TimeRange")]
    [InlineData("5", "is not one of: day, week, month, year")]
    public void TestParameterRejectsUnknownEnumName(string json, string expected)
    {
        var exception = Assert.Throws<ArgumentException>(
            () => TimeRangeParameter().Convert(JsonDocument.Parse(json).RootElement));
        Assert.Contains(expected, exception.Message);
    }

    [Fact]
    public void TestParameterRejectsTextForNumber()
    {
        var exception = Assert.Throws<ArgumentException>(
            () => PageParameter().Convert(JsonDocument.Parse("\"2\"").RootElement));
        Assert.Contains("is not a valid Int32", exception.Message);
    }

    [Fact]
    public void TestArgumentsAreParsedOnceAndReadTyped()
    {
        var parameters = new[] { PageParameter(), TimeRangeParameter() };

        var args = ToolArguments.Parse(new Dictionary<string, JsonElement>
        {
            ["page"] = JsonDocument.Parse("2").RootElement,
            ["time_range"] = JsonDocument.Parse("\"week\"").RootElement,
        }, parameters);

        Assert.Equal(2, args.Get<int>("page"));
        Assert.Equal(TimeRange.week, args.Get<TimeRange>("time_range"));
        Assert.Null(args.GetOrDefault<int?>("results", null));
        Assert.Throws<KeyNotFoundException>(() => args.Get<int>("results"));

        // An explicit null counts as not sent.
        var withNull = ToolArguments.Parse(new Dictionary<string, JsonElement> { ["page"] = JsonDocument.Parse("null").RootElement }, parameters);
        Assert.Throws<KeyNotFoundException>(() => withNull.Get<int>("page"));
        Assert.Null(withNull.Text("page"));
        Assert.Equal("http://h/s", HttpService.BuildUrl("http://h/s{&pageno=page}", "x", withNull));
        Assert.Equal("2", args.Text("page"));

        var undeclared = Assert.Throws<ArgumentException>(
            () => ToolArguments.Parse(new Dictionary<string, JsonElement> { ["nope"] = JsonDocument.Parse("1").RootElement }, parameters));
        Assert.Contains("'nope' is not accepted", undeclared.Message);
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
            ? ToolArguments.FromValues(new Dictionary<string, object> { ["results"] = requested })
            : null;

        var output = await service.ProcessAsync(SearchResultFixture, "query", config, toolArgs, CancellationToken.None);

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
        var result1 = await _mcpToolsService.ExecuteToolAsync(validUrl1, toolConfig, null, CancellationToken.None);
        Console.WriteLine($"URL result1: {result1}");
        _testOutputHelper.WriteLine($"URL result1: {result1}");
        Assert.NotEmpty(result1);

        // Test valid external URL
        var validUrl2 = "https://www.wikipedia.com";
        var result2 = await _mcpToolsService.ExecuteToolAsync(validUrl2, toolConfig, null, CancellationToken.None);
        Console.WriteLine($"URL result2: {result2}");
        _testOutputHelper.WriteLine($"URL result2: {result2}");
        Assert.NotEmpty(result2);

        // Test valid external URL
        var validUrl3 = "https://github.com/strumenta/SmartReader";
        var result3 = await _mcpToolsService.ExecuteToolAsync(validUrl3, toolConfig, null, CancellationToken.None);
        Console.WriteLine($"URL result3: {result3}");
        _testOutputHelper.WriteLine($"URL result3: {result3}");
        Assert.NotEmpty(result3);

        // Test 404 - this should throw an exception
        var notFoundUrl = "https://raw.githubusercontent.com/crawl4ai/crawl4ai/main/README.md";
        var exception2 = await Assert.ThrowsAsync<HttpRequestException>(() => _mcpToolsService.ExecuteToolAsync(notFoundUrl, toolConfig, null, CancellationToken.None));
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
