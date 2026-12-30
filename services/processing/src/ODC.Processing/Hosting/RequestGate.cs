using System.Diagnostics;
using ODC.Processing.Core.Protocol;
using ODC.Processing.Core.Security;
using ODC.Processing.Logging;
using Serilog.Context;

namespace ODC.Processing.Hosting;

/// <summary>
/// Stands in front of every request: asks once more who the client is (the handshake asked first), and writes one line to
/// the log when the request is done, with the trace of the cabinet's request. The line never tells what the file was.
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
    /// Where the name of the client is kept for the rest of the pipeline.
    /// </summary>
    private const string ClientKey = "client";

    /// <summary>
    /// The client of a request that passed the gate.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>Its common name.</returns>
    public static string? ClientOf(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Items[ClientKey] as string;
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

        context.Items[ClientKey] = client;
        var started = Stopwatch.GetTimestamp();
        var length = context.Request.ContentLength ?? 0;
        try
        {
            await next(context);
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            LogAbandoned(client);
            return;
        }

        if (context.GetEndpoint() is RouteEndpoint { RoutePattern.RawText: { } route } && route != ProcessingRoutes.Health)
        {
            var elapsed = (long)Stopwatch.GetElapsedTime(started).TotalMilliseconds;
            var outcome = context.Response.Headers[ProcessingHeaders.Outcome].ToString();
            LogDone(client, route, length, context.Response.StatusCode, outcome, elapsed);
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
    /// Logs a request that is done.
    /// </summary>
    /// <param name="client">Who asked.</param>
    /// <param name="route">The address.</param>
    /// <param name="length">The length of the file.</param>
    /// <param name="status">The status of the answer.</param>
    /// <param name="outcome">Why there is no result, or nothing.</param>
    /// <param name="elapsed">How long it took, in milliseconds.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "{Client} sent {Route} {Length} bytes: {Status} {Outcome} in {Elapsed} ms")]
    private partial void LogDone(string client, string route, long length, int status, string outcome, long elapsed);

    /// <summary>
    /// Logs a client that went away.
    /// </summary>
    /// <param name="client">Who asked.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "{Client} gave up on its request")]
    private partial void LogAbandoned(string client);

    /// <summary>
    /// Logs a request of somebody the handshake should have refused.
    /// </summary>
    [LoggerMessage(Level = LogLevel.Error, Message = "A request without a certificate of an allowed client reached the service and was refused")]
    private partial void LogStranger();
}
