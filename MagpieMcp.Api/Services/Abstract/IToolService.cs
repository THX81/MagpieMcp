using MagpieMcp.Api.Models.Configuration;

namespace MagpieMcp.Api.Services.Abstract;

public interface IToolService
{
    Task<string> ProcessAsync(string input, string original, ToolStepConfig config, CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? toolArgs = null);
    ToolServiceType ServiceType { get; }
}