using System.Text.RegularExpressions;
using MagpieMcp.Api.Models.Configuration;
using MagpieMcp.Api.Services.Abstract;

namespace MagpieMcp.Api.Services;

public class PassOnlyExternalUrlService : IToolService
{
    private static readonly HashSet<string> _blockedSchemes =
        new(StringComparer.OrdinalIgnoreCase) { "file", "ftp", "javascript", "data" };

    private static readonly Regex _privateHost = new(@"^(localhost|127\.\d+\.\d+\.\d+|10\.\d+\.\d+\.\d+|172\.(1[6-9]|2\d|3[01])\.\d+\.\d+|192\.168\.\d+\.\d+|169\.254\.\d+\.\d+|::1|0\.0\.0\.0|.*\.local|.*\.internal)$", RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));

    public ToolServiceType ServiceType => ToolServiceType.PassOnlyExternalUrlService;

    /// <summary>
    /// Validates that a URL is well-formed, uses an allowed scheme, and does not point to a private/internal host.
    /// </summary>
    /// <param name="input">The URL string to validate.</param>
    /// <returns>Original input if the URL is valid and external; otherwise, empty string.</returns>
    public async Task<string> ProcessAsync(string input, ToolStepConfig config, CancellationToken cancellationToken)
    {
        // For this service, we just pass through the URL if it's valid
        // This mimics the original behavior but as a tool service
        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri))
            return string.Empty;

        if (_blockedSchemes.Contains(uri.Scheme))
            return string.Empty;

        if (_privateHost.IsMatch(uri.Host))
            return string.Empty;

        // If we reach here, it's a valid external URL
        return input;
    }
}