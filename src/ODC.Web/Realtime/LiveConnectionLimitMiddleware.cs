using ODC.Platform.Security;
using ODC.Web.Limits;

namespace ODC.Web.Realtime;

/// <summary>
/// Refuses the negotiation of a live connection over the person's limit (<see cref="LiveConnections"/>) with 429: the start
/// of the client's connection fails then, and it tries again with growing pauses. A connection the hub closes right after it
/// opened looks like one that worked, and the page would load its data again after each.
/// </summary>
/// <param name="next">The next middleware.</param>
/// <param name="connections">The open connections.</param>
internal sealed class LiveConnectionLimitMiddleware(RequestDelegate next, LiveConnections connections)
{
    /// <summary>
    /// The address of the negotiation.
    /// </summary>
    private const string Negotiation = LiveHub.Route + "/negotiate";

    /// <summary>
    /// When a page over the limit asks again.
    /// </summary>
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(30);

    /// <summary>
    /// Handles a request.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>A task.</returns>
    public Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.Request.Path.Equals(Negotiation, StringComparison.OrdinalIgnoreCase)
            && context.User.UserId is { } person
            && connections.IsFull(person))
        {
            return TooManyRequests.WriteAsync(context, Pause);
        }

        return next(context);
    }
}
