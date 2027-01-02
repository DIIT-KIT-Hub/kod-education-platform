using System.Diagnostics;
using ODC.Channels.Core.Protocol;
using ODC.Gateway.Logging;
using ODC.Processing.Core.Protocol;
using ODC.Processing.Core.Security;
using Serilog.Context;

namespace ODC.Gateway.Hosting;

/// <summary>
/// Stands in front of every request: asks once more who the client is (the handshake asked first), and writes one line to
/// the log when the request is done, with the trace of the cabinet's request. The line never tells what a message said, which
/// chat it went to or what an exception told, since the token of a bot is a part of the messenger's addresses.
/// </summary>
/// <param name="next">The rest of the pipeline.</param>
/// <param name="gate">Who is let in.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class RequestGate(RequestDelegate next, ClientGate gate, ILogger<RequestGate> logger)
{
    /// <summary>
    /// The length of a trace.
    /// </summary>
    private const int TraceLength = 32;

    /// <summary>
    /// Where the end of a request that has an answer is kept for the log.
    /// </summary>
    private const string EndKey = "end";

    /// <summary>
    /// Says how a request with an answer ended, for its line in the log.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="end">The end, in words of the gateway's own.</param>
    public static void Note(HttpContext context, string end)
    {
        ArgumentNullException.ThrowIfNull(context);
        context.Items[EndKey] = end;
    }

    /// <summary>
    /// Handles a request.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>A task.</returns>
    public async Task InvokeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        using var trace = LogContext.PushProperty(ClefFormatter.TraceProperty, TraceOf(context.Request));
        if (gate.Admit(context.Connection.ClientCertificate) is not { } client)
        {
            LogStranger();
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        var started = Stopwatch.GetTimestamp();
        try
        {
            await next(context);
        }
        catch (Exception) when (context.RequestAborted.IsCancellationRequested)
        {
            LogAbandoned(client);
            return;
        }
        catch (Exception exception) when (!context.Response.HasStarted)
        {
            // Only the type: a message may hold an address of the messenger, and the address the token.
            LogFailed(exception.GetType().Name);
            context.Response.Clear();
            context.Response.StatusCode = exception is BadHttpRequestException refused ? refused.StatusCode : StatusCodes.Status500InternalServerError;
        }

        if (context.GetEndpoint() is RouteEndpoint { RoutePattern.RawText: { } route } && route != GatewayRoutes.Health)
        {
            Report(context, client, route, (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds);
        }
    }

    /// <summary>
    /// The trace the cabinet named, when it is one: nothing else of a header reaches the log.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The trace, or <see langword="null"/>.</returns>
    private static string? TraceOf(HttpRequest request)
        => request.Headers.TryGetValue(ProcessingHeaders.TraceId, out var values) && values is [{ Length: TraceLength } trace] && trace.All(char.IsAsciiHexDigitLower)
            ? trace
            : null;

    /// <summary>
    /// Writes the line of a request. A wait for commands that ended well comes every half a minute, so it is told at Debug.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <param name="client">Who asked.</param>
    /// <param name="route">The address.</param>
    /// <param name="elapsed">How long it took, in milliseconds.</param>
    private void Report(HttpContext context, string client, string route, long elapsed)
    {
        var status = context.Response.StatusCode;
        if (route == GatewayRoutes.TelegramUpdates && status == StatusCodes.Status200OK)
        {
            LogWaited(client, route, elapsed);
            return;
        }

        var outcome = context.Items[EndKey] as string ?? context.Response.Headers[ProcessingHeaders.Outcome].ToString();
        LogDone(client, route, status, outcome, elapsed);
    }

    /// <summary>
    /// Logs a request that is done.
    /// </summary>
    /// <param name="client">Who asked.</param>
    /// <param name="route">The address.</param>
    /// <param name="status">The status of the answer.</param>
    /// <param name="outcome">How it ended, or why there is no result.</param>
    /// <param name="elapsed">How long it took, in milliseconds.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "{Client} asked {Route}: {Status} {Outcome} in {Elapsed} ms")]
    private partial void LogDone(string client, string route, int status, string outcome, long elapsed);

    /// <summary>
    /// Logs a wait for commands.
    /// </summary>
    /// <param name="client">Who asked.</param>
    /// <param name="route">The address.</param>
    /// <param name="elapsed">How long it took, in milliseconds.</param>
    [LoggerMessage(Level = LogLevel.Debug, Message = "{Client} waited at {Route} for {Elapsed} ms")]
    private partial void LogWaited(string client, string route, long elapsed);

    /// <summary>
    /// Logs a client that went away.
    /// </summary>
    /// <param name="client">Who asked.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "{Client} gave up on its request")]
    private partial void LogAbandoned(string client);

    /// <summary>
    /// Logs a request that failed.
    /// </summary>
    /// <param name="failure">The type of the exception.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "A request failed: {Failure}")]
    private partial void LogFailed(string failure);

    /// <summary>
    /// Logs a request of somebody the handshake should have refused.
    /// </summary>
    [LoggerMessage(Level = LogLevel.Error, Message = "A request without a certificate of an allowed client reached the gateway and was refused")]
    private partial void LogStranger();
}
