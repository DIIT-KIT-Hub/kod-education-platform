using System.Globalization;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Shared.Localization;
using ODC.SharedKernel.Localization;

namespace ODC.Web.Limits;

/// <summary>
/// The first limit of a request (audit RATE-03): by the client's address alone (<see cref="AddressRateLimiter"/>), before the
/// sign-in is read — which may ask the master database and renew the tokens — and for every address of the site, not only the
/// API. The limits by the person (<see cref="GeneralRateLimits"/>) come after the sign-in. A refusal is a line of the log once
/// a minute, not one for each request: a flood must not fill the log either.
/// </summary>
/// <param name="next">The next middleware.</param>
/// <param name="limiter">Counts the requests.</param>
/// <param name="throttle">Keeps the refusals from filling the log.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class AddressRateLimitMiddleware(RequestDelegate next, AddressRateLimiter limiter, LogThrottle throttle, ILogger<AddressRateLimitMiddleware> logger)
{
    /// <summary>
    /// The request item of a refused request.
    /// </summary>
    private const string RefusedItem = "odc.address-limit";

    /// <summary>
    /// Whether this limit refused the request (its own log line is a detail then).
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>The result.</returns>
    public static bool Refused(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Items.ContainsKey(RefusedItem);
    }

    /// <summary>
    /// Handles a request.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>A task.</returns>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var refusal = limiter.Refuse(context);
        if (refusal is null)
        {
            await next(context);
            return;
        }

        context.Items[RefusedItem] = true;
        if (throttle.Count("address-limit") is { } count)
        {
            LogRefused(logger, count, context.Connection.RemoteIpAddress?.ToString());
        }

        // The language of a request is chosen after the sign-in; here only the browser's cookie knows it.
        var language = Languages.Normalize(context.Request.Cookies[LanguageCultureProvider.CookieName]) ?? Languages.Ukrainian;
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo(Languages.CultureOf(language));
        await TooManyRequests.WriteAsync(context, refusal);
    }

    /// <summary>
    /// Logs requests refused by the limit of an address.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The requests refused since the last line.</param>
    /// <param name="clientIp">The address of the newest one.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "{Count} requests over the limit of a client address (RateLimits:AddressPerSecond, AddressBurst) were refused since the last such line; the newest came from {ClientIp}")]
    private static partial void LogRefused(ILogger logger, int count, string? clientIp);
}
