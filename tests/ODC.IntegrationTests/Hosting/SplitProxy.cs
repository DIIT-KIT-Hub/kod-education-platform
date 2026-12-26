using System.Net;
using System.Text.RegularExpressions;

namespace ODC.IntegrationTests.Hosting;

/// <summary>
/// Sends every request of a browser to the process the proxy sends it to, by the regular expressions of
/// <c>deploy/nginx/odc.conf</c> (<c>EndpointPlacementTests</c> holds those to the endpoints). A process that is down is a
/// 502, as with nginx.
/// </summary>
/// <param name="web">The web process, or <see langword="null"/> while it is down.</param>
/// <param name="auth">The authentication server, or <see langword="null"/> while it is down.</param>
internal sealed partial class SplitProxy(Func<HttpMessageInvoker?> web, Func<HttpMessageInvoker?> auth) : HttpMessageHandler
{
    /// <summary>
    /// Whether the proxy sends a path to the authentication server.
    /// </summary>
    /// <param name="path">The path, without a query.</param>
    /// <returns>The result.</returns>
    public static bool IsForAuthServer(string path) => !PhotoAddress().IsMatch(path) && AuthAddresses().IsMatch(path);

    /// <inheritdoc />
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        var target = IsForAuthServer(request.RequestUri!.AbsolutePath) ? auth() : web();
        return target is null
            ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.BadGateway) { RequestMessage = request })
            : target.SendAsync(request, cancellationToken);
    }

    /// <summary>
    /// The profile photo: the web process has the images and their storage.
    /// </summary>
    /// <returns>The first of the two expressions.</returns>
    [GeneratedRegex("^(/o/[^/]+)?/api/v1/profile/photo/?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex PhotoAddress();

    /// <summary>
    /// The addresses of the authentication server.
    /// </summary>
    /// <returns>The second of the two expressions.</returns>
    [GeneratedRegex("^(/o/[^/]+)?/api/v1/(auth|profile|sign-in-providers)(/|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex AuthAddresses();
}
