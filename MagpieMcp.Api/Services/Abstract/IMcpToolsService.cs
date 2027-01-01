using MagpieMcp.Api.Models.Configuration;

namespace MagpieMcp.Api.Services.Abstract;

public interface IMcpToolsService
{
    Task<string> ExecuteToolAsync(string input, McpToolModel toolConfig, ToolArguments? args, CancellationToken cancellationToken);
}