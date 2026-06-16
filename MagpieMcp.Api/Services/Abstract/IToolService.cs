using MagpieMcp.Api.Models.Configuration;

namespace MagpieMcp.Api.Services.Abstract;

public interface IToolService
{
    Task<string> ProcessAsync(string input, ToolStepConfig config, CancellationToken cancellationToken);
    ToolServiceType ServiceType { get; }
}