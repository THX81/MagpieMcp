using System.Net;
using System.Net.Sockets;
using System.Text.RegularExpressions;
using MagpieMcp.Api.Models.Configuration;
using MagpieMcp.Api.Services.Abstract;

namespace MagpieMcp.Api.Services;

public class OnlyExternalUrlService : IToolService
{
    private static readonly HashSet<string> _blockedSchemes =
        new(StringComparer.OrdinalIgnoreCase) { "file", "ftp", "javascript", "data" };

    private static readonly Regex _privateHost = new(@"^(localhost|127\.\d+\.\d+\.\d+|10\.\d+\.\d+\.\d+|172\.(1[6-9]|2\d|3[01])\.\d+\.\d+|192\.168\.\d+\.\d+|169\.254\.\d+\.\d+|::1|0\.0\.0\.0|.*\.local|.*\.internal)$", RegexOptions.IgnoreCase | RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));

    // Docker/compose service names have no dot (mcp-api, searxng, renderer-lightpanda), so the
    // pattern above cannot see them. No public host name is a single label, so this is not a
    // trade-off against real targets.
    private static readonly Regex _serviceHost = new(@"^[^.]+$", RegexOptions.Compiled, TimeSpan.FromMilliseconds(100));

    private const int MaxRedirectHops = 5;

    private readonly IHttpClientFactory? _httpClientFactory;
    private readonly Func<string, CancellationToken, Task<IPAddress[]>> _resolve;

    public ToolServiceType ServiceType => ToolServiceType.OnlyExternalUrlService;

    public OnlyExternalUrlService(IHttpClientFactory? httpClientFactory = null,
        Func<string, CancellationToken, Task<IPAddress[]>>? resolve = null)
    {
        _httpClientFactory = httpClientFactory;
        _resolve = resolve ?? DefaultResolve;
    }

    private static async Task<IPAddress[]> DefaultResolve(string host, CancellationToken cancellationToken)
        => await Dns.GetHostAddressesAsync(host, cancellationToken);

    /// <summary>
    /// Validates that a URL is well-formed, uses an allowed scheme, and does not point at a
    /// private/internal host - neither directly, nor through up to 5 redirects. Each hop's host
    /// is DNS-resolved and every resolved address is checked. A host that fails to resolve is
    /// not blocked here: the fetch step reports the real "no such host" error.
    /// </summary>
    public async Task<string> ProcessAsync(string input, string original, ToolStepConfig config, ToolArguments? args, CancellationToken cancellationToken)
    {
        if (Uri.TryCreate(input, UriKind.Relative, out var relativeUri))
        {
            input = $"https://{relativeUri}";
        }

        if (!Uri.TryCreate(input, UriKind.Absolute, out var uri))
            throw new ArgumentException("Invalid request URL");

        await ValidateAndChase(uri, cancellationToken);

        return input;
    }

    /// <summary>Follows redirects manually so every hop gets the same host checks.</summary>
    private async Task<Uri> ValidateAndChase(Uri uri, CancellationToken cancellationToken)
    {
        if (_blockedSchemes.Contains(uri.Scheme))
            throw new ArgumentException("Blocked request scheme");

        await EnsureExternalHost(uri.Host, cancellationToken);

        if (_httpClientFactory is null)
            return uri; // unit-test mode without a probe client: static checks only

        using var client = _httpClientFactory.CreateClient("external");

        for (var hop = 0; hop <= MaxRedirectHops; hop++)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, uri);
            HttpResponseMessage response;
            try
            {
                response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
            }
            catch (HttpRequestException exception) when (exception.GetBaseException() is not ArgumentException)
            {
                // Unreachable, DNS failure, TLS failure: the fetch step reports the real error.
                // A block raised by a transport-level guard arrives wrapped in this type too.
                return uri;
            }

            using (response)
            {
                if (response.Headers.Location is not { } location)
                    return uri; // final target, checks passed

                uri = location.IsAbsoluteUri ? location : new Uri(uri, location);

                if (_blockedSchemes.Contains(uri.Scheme))
                    throw new ArgumentException("Blocked request scheme");

                await EnsureExternalHost(uri.Host, cancellationToken);
            }
        }

        throw new ArgumentException("Too many redirects");
    }

    private async Task EnsureExternalHost(string host, CancellationToken cancellationToken)
    {
        if (await IsBlockedHost(host, cancellationToken))
            throw new ArgumentException("Blocked request host");
    }

    /// <summary>
    /// Host is external only when it is neither a name the patterns reject nor - after DNS
    /// resolution - an IP outside the public range. Uri.Host keeps the brackets on an IPv6
    /// literal, so "[::1]" never matched the anchored patterns and "http://[::ffff:127.0.0.1]/"
    /// reached loopback through the percent-style prefix.
    /// </summary>
    private async Task<bool> IsBlockedHost(string host, CancellationToken cancellationToken)
    {
        // An IPv6 literal has no dots, so it must be judged as an address before the
        // dotless-name rule, otherwise "[2606:4700::6810:a426]" looks like a service name.
        var literal = host.Length > 2 && host[0] == '[' && host[^1] == ']' ? host[1..^1] : host;
        if (IPAddress.TryParse(literal, out var address))
            return IsNonPublicAddress(address);

        if (_privateHost.IsMatch(host) || _serviceHost.IsMatch(host))
            return true;

        // Name host: resolve and judge the addresses behind it. Unresolvable is not blocked.
        IPAddress[] addresses;
        try
        {
            addresses = await _resolve(host, cancellationToken);
        }
        catch (Exception exception) when (exception is SocketException or ArgumentException)
        {
            return false;
        }

        return addresses.Any(IsNonPublicAddress);
    }

    private static bool IsNonPublicAddress(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6)
            address = address.MapToIPv4();

        if (IPAddress.IsLoopback(address))
            return true;

        var bytes = address.GetAddressBytes();

        if (bytes.Length == 4)
            return bytes[0] == 0                                                       // 0.0.0.0/8 "this"
                || bytes[0] == 10                                                      // 10/8
                || bytes[0] == 127                                                     // loopback
                || bytes[0] == 169 && bytes[1] == 254                                  // link-local
                || bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31                 // private
                || bytes[0] == 192 && bytes[1] == 168                                  // private
                || bytes[0] == 100 && bytes[1] == 64                                   // CGNAT
                || bytes[0] == 198 && bytes[1] == 18;                                  // benchmarking

        return bytes[0] == 0                                                           // unspecified
            || bytes[0] == 0xfe && (bytes[1] & 0xc0) == 0x80                           // link-local fe80::/10
            || bytes[0] == 0xfc || bytes[0] == 0xfd;                                   // unique local fc00::/7
    }
}
