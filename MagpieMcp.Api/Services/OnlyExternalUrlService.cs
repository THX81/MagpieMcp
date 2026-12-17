using System.Text.RegularExpressions;
using MagpieMcp.Api.Models.Configuration;
using MagpieMcp.Api.Services.Abstract;

namespace MagpieMcp.Api.Services;

public class OnlyExternalUrlService : IToolService
{
    private static readonly HashSet<string> _blockedSchemes =
        new(StringComparer.OrdinalIgnoreCase) { "file", "ftp", "javascript", "data" };

    private static readonly Regex _privateHost = new(@"^(localhost|127\.\d+\.\d+\.\d+|10\.\d+\.\d+\.\d+|172\.(1[6-9]|2\d|3[01])\.\d+\.\d+|192\.168\.\d+\.\d+|169\.254\.\d+\.\d+|::1|0\.0\.0\.0|.*\.local|.*\.internal)$", RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));

    public ToolServiceType ServiceType => ToolServiceType.OnlyExternalUrlService;

    /// <summary>
    /// Validates that a URL is well-formed, uses an allowed scheme, and does not point to a private/internal host.
    /// </summary>
    /// <param name="input">The URL string to validate.</param>
    /// <returns>Original input if the URL is valid and external; otherwise, empty string.</returns>
    public async Task<string> ProcessAsync(string input, string original, ToolStepConfig config, CancellationToken cancellationToken,
        IReadOnlyDictionary<string, string>? toolArgs = null)
    {
        if (Uri.TryCreate(input, UriKind.Relative, out var relativeUri))
        {
            input = $"https://{relativeUri}";
        }

        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri))
            throw new ArgumentException("Invalid request URL");

        if (_blockedSchemes.Contains(uri.Scheme))
            throw new ArgumentException("Blocked request scheme");

        if (_privateHost.IsMatch(uri.Host))
            throw new ArgumentException("Blocked request host");

        return input;
    }
}