using MagpieMcp.Api.Models.Configuration;
using MagpieMcp.Api.Services.Abstract;

namespace MagpieMcp.Api.Services;

public class McpToolsService(IEnumerable<IToolService> toolServices) : IMcpToolsService
{
    private readonly IEnumerable<IToolService> _toolServices = toolServices;

    public async Task<string> ExecuteToolAsync(string input, McpToolModel toolConfig, CancellationToken cancellationToken)
    {
        string currentResult = input;

        // Execute pre-processing steps
        foreach (var step in toolConfig.PreProcessSteps)
        {
            var service = _toolServices.FirstOrDefault(s => s.ServiceType == step.ServiceType);
            if (service != null)
            {
                currentResult = await service.ProcessAsync(currentResult, step, cancellationToken);
            }
        }

        // Execute post-processing steps
        foreach (var step in toolConfig.PostProcessSteps)
        {
            var service = _toolServices.FirstOrDefault(s => s.ServiceType == step.ServiceType);
            if (service != null)
            {
                currentResult = await service.ProcessAsync(currentResult, step, cancellationToken);
            }
        }

        return currentResult;
    }
}