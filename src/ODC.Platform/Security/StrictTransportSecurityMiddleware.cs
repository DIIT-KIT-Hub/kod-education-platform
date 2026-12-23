using System.Globalization;
using Microsoft.AspNetCore.HttpsPolicy;
using Microsoft.Extensions.Options;

namespace ODC.Platform.Security;

/// <summary>
/// Tells the browsers to open the site over HTTPS only (HSTS, RFC 6797), like the framework's own middleware and with its
/// settings (<see cref="HstsOptions"/>), but as the response starts: the exception handler clears the headers written before
/// it, so the answer to a failure carried none (review PIPE-07). Nothing is sent over plain HTTP, nor for the local
/// addresses of <see cref="HstsOptions.ExcludedHosts"/>.
/// </summary>
/// <param name="next">The next middleware.</param>
/// <param name="options">The settings.</param>
public sealed class StrictTransportSecurityMiddleware(RequestDelegate next, IOptions<HstsOptions> options)
{
    /// <summary>
    /// The hosts that never get the header.
    /// </summary>
    private readonly HashSet<string> _excluded = new(options.Value.ExcludedHosts, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The value of the header.
    /// </summary>
    private readonly string _value = ValueOf(options.Value);

    /// <summary>
    /// Processes the request.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <returns>A task that completes when the response is produced.</returns>
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Request.IsHttps && !_excluded.Contains(context.Request.Host.Host))
        {
            context.Response.OnStarting(() =>
            {
                context.Response.Headers.StrictTransportSecurity = _value;
                return Task.CompletedTask;
            });
        }

        return next(context);
    }

    /// <summary>
    /// The value of the header.
    /// </summary>
    /// <param name="options">The settings.</param>
    /// <returns>The value.</returns>
    private static string ValueOf(HstsOptions options)
    {
        var age = ((long)options.MaxAge.TotalSeconds).ToString(CultureInfo.InvariantCulture);
        var subdomains = options.IncludeSubDomains ? "; includeSubDomains" : string.Empty;
        var preload = options.Preload ? "; preload" : string.Empty;
        return $"max-age={age}{subdomains}{preload}";
    }
}
