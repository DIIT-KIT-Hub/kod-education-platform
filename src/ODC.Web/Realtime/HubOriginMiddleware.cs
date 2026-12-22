namespace ODC.Web.Realtime;

/// <summary>
/// Refuses a request to the hub from a page of another site before SignalR sees it: browsers let any page open a
/// WebSocket to the cabinet with the person's cookies (no CORS there), and the hub itself is asked only once the
/// connection is up.
/// </summary>
/// <param name="next">The next middleware.</param>
public sealed class HubOriginMiddleware(RequestDelegate next)
{
    /// <summary>
    /// Whether a page of another origin sent the request (a client that is no browser sends no <c>Origin</c>).
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The result.</returns>
    public static bool IsForeign(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        var origin = request.Headers.Origin.ToString();
        return !string.IsNullOrEmpty(origin) && !string.Equals(origin, $"{request.Scheme}://{request.Host}", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Handles a request.
    /// </summary>
    /// <param name="context">The HTTP context.</param>
    /// <returns>A task.</returns>
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Request.Path.StartsWithSegments(LiveHub.Route, StringComparison.OrdinalIgnoreCase) && IsForeign(context.Request))
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return Task.CompletedTask;
        }

        return next(context);
    }
}
