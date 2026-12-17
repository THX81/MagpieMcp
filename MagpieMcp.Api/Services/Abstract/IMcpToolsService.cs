using MagpieMcp.Api.Models.Configuration;

namespace MagpieMcp.Api.Services.Abstract;

public interface IMcpToolsService
{
    Task<string> ExecuteToolAsync(string input, McpToolModel toolConfig, CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? toolArgs = null);
}