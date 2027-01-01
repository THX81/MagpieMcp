using System.Text.Json;
using System.Text.Json.Nodes;
using MagpieMcp.Api.Models.Configuration;
using MagpieMcp.Api.Services.Abstract;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace MagpieMcp.Api.Services;

/// <summary>
/// One MCP tool whose arguments come from configuration instead of a C# method signature:
/// a mandatory <c>input</c> plus whatever <see cref="McpToolModel.Parameters"/> declares.
/// </summary>
internal sealed class ConfiguredMcpTool : McpServerTool
{
    public const string InputName = "input";
    private const string InputDescription = "The search query or URL";

    private readonly McpToolModel _tool;
    private readonly ToolParameter[] _parameters;
    private readonly Tool _protocolTool;
    private readonly IServiceProvider _services;

    private ConfiguredMcpTool(McpToolModel tool, IServiceProvider services)
    {
        _tool = tool;
        _services = services;

        // Resolving and validating here makes a misconfigured parameter a startup error.
        _parameters = tool.Parameters.Select(ToolParameter.FromModel).ToArray();

        var duplicated = _parameters.Select(parameter => parameter.Name)
            .Concat([InputName])
            .GroupBy(name => name)
            .FirstOrDefault(group => group.Count() > 1)?.Key;
        if (duplicated is not null)
            throw new InvalidOperationException($"Tool '{tool.Name}': parameter '{duplicated}' is declared more than once.");

        _protocolTool = new Tool
        {
            Name = tool.Name,
            Description = tool.Description,
            InputSchema = JsonSerializer.SerializeToElement(BuildSchema()),
        };
    }

    public static ConfiguredMcpTool Create(McpToolModel tool, IServiceProvider services)
        => new(tool, services);

    public override Tool ProtocolTool => _protocolTool;

    public override IReadOnlyList<object> Metadata => [];

    public override async ValueTask<CallToolResult> InvokeAsync(RequestContext<CallToolRequestParams> request, CancellationToken cancellationToken)
    {
        string text;
        try
        {
            text = await ExecuteAsync(request.Params.Arguments, cancellationToken);
        }
        catch (Exception e)
        {
            // The reason goes back to the client; the generic SDK error would hide it.
            text = e.Message;
        }

        return new CallToolResult
        {
            Content = [new TextContentBlock { Text = text }],
        };
    }

    private async Task<string> ExecuteAsync(IDictionary<string, JsonElement>? arguments, CancellationToken cancellationToken)
    {
        var input = arguments is not null && arguments.TryGetValue(InputName, out var rawInput)
            && rawInput.ValueKind == JsonValueKind.String
                ? rawInput.GetString()!
                : throw new ArgumentException($"Argument '{InputName}' is required.");

        var optional = arguments!
            .Where(pair => pair.Key != InputName)
            .ToDictionary(pair => pair.Key, pair => pair.Value);

        var args = ToolArguments.Parse(optional, _parameters);
        var toolsService = _services.GetRequiredService<IMcpToolsService>();

        return await toolsService.ExecuteToolAsync(input, _tool, args, cancellationToken);
    }

    private JsonObject BuildSchema()
    {
        var properties = new JsonObject
        {
            [InputName] = new JsonObject
            {
                ["type"] = "string",
                ["description"] = InputDescription,
            },
        };

        foreach (var parameter in _parameters)
        {
            var node = parameter.ToSchema();
            if (!string.IsNullOrWhiteSpace(parameter.Description))
                node["description"] = parameter.Description;
            properties[parameter.Name] = node;
        }

        return new JsonObject
        {
            ["type"] = "object",
            ["properties"] = properties,
            ["required"] = new JsonArray(InputName),
        };
    }
}
