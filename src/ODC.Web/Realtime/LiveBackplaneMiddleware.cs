using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Security;
using ODC.SharedKernel.Localization;

namespace ODC.Web.Realtime;

/// <summary>
/// Refuses the negotiation of a live connection with 503 <c>realtime_unavailable</c> while the backplane is not connected.
/// SignalR asks Redis only once the connection was opened (a WebSocket's answer has begun by then), so the failure could be
/// no answer any more: every page opened one, lost it with an error in the log and opened the next. The client's start
/// fails here instead, and it tries again with growing pauses. What Redis refuses between the two is
/// <see cref="Hosting.ApiExceptionHandler"/>'s.
/// </summary>
/// <param name="next">The next middleware.</param>
/// <param name="throttle">Keeps the open pages from filling the log.</param>
/// <param name="logger">The logger.</param>
/// <param name="backplane">The backplane's connection (none in a cabinet of one process).</param>
internal sealed partial class LiveBackplaneMiddleware(RequestDelegate next, LogThrottle throttle, ILogger<LiveBackplaneMiddleware> logger, IBackplaneConnection? backplane = null)
{
    /// <summary>
    /// The error code of a live connection the backplane keeps from beginning.
    /// </summary>
    public const string Code = "realtime_unavailable";

    /// <summary>
    /// The address of the negotiation.
    /// </summary>
    private const string Negotiation = LiveHub.Route + "/negotiate";

    /// <summary>
    /// How long a request waits for a connection being made.
    /// </summary>
    private static readonly TimeSpan LongestWait = TimeSpan.FromSeconds(2);

    /// <summary>
    /// The message of the refusal.
    /// </summary>
    /// <returns>The text in the person's language.</returns>
    public static string Refusal() => Texts.T("Живе оновлення зараз недоступне. Сторінка під'єднається сама, щойно воно запрацює.");

    /// <summary>
    /// Handles a request.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>A task.</returns>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (backplane is null
            || !context.Request.Path.Equals(Negotiation, StringComparison.OrdinalIgnoreCase)
            || await IsConnectedAsync(backplane, context.RequestAborted))
        {
            await next(context);
            return;
        }

        if (throttle.Count("backplane-away") is { } count)
        {
            LogRefused(logger, count);
        }

        RetryAfter.Write(context.Response, RetryAfter.Default);
        await TypedResults.Problem(
            detail: Refusal(),
            statusCode: StatusCodes.Status503ServiceUnavailable,
            extensions: new Dictionary<string, object?> { ["code"] = Code }).ExecuteAsync(context);
    }

    /// <summary>
    /// Asks the backplane's connection.
    /// </summary>
    /// <param name="backplane">The connection.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns><see langword="true"/> while it is connected.</returns>
    private static async Task<bool> IsConnectedAsync(IBackplaneConnection backplane, CancellationToken cancellationToken)
    {
        try
        {
            return await backplane.IsConnectedAsync(cancellationToken).WaitAsync(LongestWait, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException || !cancellationToken.IsCancellationRequested)
        {
            // Still being made, or refused at once (a wrong password, TLS).
            return false;
        }
    }

    /// <summary>
    /// Logs live connections refused while the backplane is not connected.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The refused ones since the last line.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The backplane (Realtime:Redis) is not connected: {Count} live connections were refused with 503 since the last line")]
    private static partial void LogRefused(ILogger logger, int count);
}
