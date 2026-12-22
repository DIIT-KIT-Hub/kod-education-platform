using Microsoft.AspNetCore.HttpOverrides;
using ODC.Platform.Infrastructure.Telemetry;

namespace ODC.Web.Limits;

/// <summary>
/// Tells the operator that a reverse proxy is not configured (audit RATE-08): a request came with <c>X-Forwarded-For</c>
/// from an address that is no trusted proxy (<c>ReverseProxy:KnownProxies</c>, <c>KnownNetworks</c>), so the header was
/// ignored. When that address is the cabinet's own proxy, every visitor has its address: one of them uses up the limits of
/// all, and the audit log names the proxy instead of the person. A stranger may send the header too, so it is a warning, at
/// most once an hour. Runs right after the forwarded headers were read.
/// </summary>
/// <param name="next">The next middleware.</param>
/// <param name="throttle">Keeps the warning rare.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class UntrustedProxyMiddleware(RequestDelegate next, LogThrottle throttle, ILogger<UntrustedProxyMiddleware> logger)
{
    /// <summary>
    /// Handles a request.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>A task.</returns>
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        // The header of a trusted proxy is taken in and the proxy's own address kept in X-Original-For; what a visitor wrote
        // in front of it may be left.
        var headers = context.Request.Headers;
        if (headers.ContainsKey(ForwardedHeadersDefaults.XForwardedForHeaderName)
            && !headers.ContainsKey(ForwardedHeadersDefaults.XOriginalForHeaderName)
            && throttle.Count("untrusted-proxy", TimeSpan.FromHours(1)) is { } count)
        {
            LogUntrusted(logger, context.Connection.RemoteIpAddress?.ToString(), count);
        }

        return next(context);
    }

    /// <summary>
    /// Logs a forwarded address that was ignored.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="clientIp">Who sent it.</param>
    /// <param name="count">The requests since the last line.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "X-Forwarded-For from {ClientIp} was ignored: it is not in ReverseProxy:KnownProxies or KnownNetworks ({Count} such requests since the last line). If it is the reverse proxy of the cabinet, add it there: until then every visitor shares its address, its rate limits and its name in the audit log")]
    private static partial void LogUntrusted(ILogger logger, string? clientIp, int count);
}
