using MagpieMcp.Api.Models.Configuration;
using MagpieMcp.Api.Services.Abstract;

namespace MagpieMcp.Api.Services;

public class McpToolsService(IEnumerable<IToolService> toolServices, ILogger<McpToolsService> logger) : IMcpToolsService
{
    private readonly IEnumerable<IToolService> _toolServices = toolServices;

    public async Task<string> ExecuteToolAsync(string input, McpToolModel toolConfig, CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? toolArgs = null)
    {
        string currentResult = input;

        // Execute pre-processing steps
        foreach (var step in toolConfig.PreProcessSteps)
        {
            var service = _toolServices.First(s => s.ServiceType == step.ServiceType);
            try
            {
                currentResult = await service.ProcessAsync(currentResult, input, step, cancellationToken, toolArgs);
            }
            catch (Exception e)
            {
                logger.LogWarning(e, "Error from {step}: {message}", step.ServiceType, e.Message);
                throw;
            }
        }

        // Execute post-processing steps
        foreach (var step in toolConfig.PostProcessSteps)
        {
            var service = _toolServices.First(s => s.ServiceType == step.ServiceType);
            try
            {
                currentResult = await service.ProcessAsync(currentResult, input, step, cancellationToken, toolArgs);
            }
            catch (Exception e)
            {
                logger.LogWarning(e, "Error from {step}: {message}", step.ServiceType, e.Message);
                throw;
            }
        }

        return currentResult;
    }
}