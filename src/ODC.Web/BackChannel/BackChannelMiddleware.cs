using System.Diagnostics;
using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using ODC.Platform.Infrastructure.Identity.BackChannel;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Processing.Core.Security;
using ODC.Web.Hosting;

namespace ODC.Web.BackChannel;

/// <summary>
/// Answers what the web processes ask over the back channel, and nothing else there: such a connection never reaches the
/// addresses of the site, and a request that came another way never reaches these — it goes on as if they did not exist.
/// </summary>
/// <remarks>
/// A web process that was taken over can do here what the browsers' refresh tokens it sees allow and no more: exchange one it
/// holds. It names no account, brings no proof of a device's key and begins no sign-in; it can lie about the browser's address
/// and program, which only decide whether a copied token is told of.
/// </remarks>
/// <param name="next">The rest of the pipeline.</param>
/// <param name="throttle">Keeps a failure that repeats from filling the log.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class BackChannelMiddleware(RequestDelegate next, LogThrottle throttle, ILogger<BackChannelMiddleware> logger)
{
    /// <summary>
    /// The longest request.
    /// </summary>
    private const int MaxRequest = 16 * 1024;

    /// <summary>
    /// The kind of the log lines of failures.
    /// </summary>
    private const string Failures = "back-channel-failed";

    /// <summary>
    /// Answers a request of the back channel, or passes one of the site on.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>A task that completes when the request is answered.</returns>
    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Features.Get<BackChannelConnection>() is null)
        {
            await next(context);
            return;
        }

        using var trace = ContinueTrace(context.Request);
        try
        {
            await AnswerAsync(context);
        }
        catch (Exception) when (context.RequestAborted.IsCancellationRequested)
        {
            // The web process gave up; it asks again and gets the token this request may have made.
        }
        catch (Exception exception) when (!context.Response.HasStarted)
        {
            // Without details: any status but 200 means that there is no answer. The log says why.
            if (throttle.Count(Failures) is { } count)
            {
                LogFailed(count, exception);
            }

            context.Response.Clear();
            context.Response.StatusCode = StatusCodes.Status503ServiceUnavailable;
        }
    }

    /// <summary>
    /// Reads who a request of the back channel is about and answers it.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>A task that completes when it is answered.</returns>
    private static async Task AnswerAsync(HttpContext context)
    {
        // The handshake asked first; a certificate that ended since, on a connection that lives on, is refused here.
        if (context.RequestServices.GetRequiredService<ClientGate>().Admit(context.Connection.ClientCertificate) is null)
        {
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        var request = context.Request;
        if (HttpMethods.IsPost(request.Method) && request.Path.Equals(BackChannelRoutes.Renewals, StringComparison.Ordinal))
        {
            await RenewAsync(context);
        }
        else if (HttpMethods.IsGet(request.Method) && request.Path.Equals(BackChannelRoutes.Health, StringComparison.Ordinal))
        {
            await TellHealthAsync(context);
        }
        else
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
        }
    }

    /// <summary>
    /// Renews a sign-in for a web process.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>A task that completes when it is answered.</returns>
    private static async Task RenewAsync(HttpContext context)
    {
        if (await ReadAsync(context) is not { } renewal)
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            return;
        }

        // From here on the request is the browser's: the rule of copied tokens, the audit trail and whatever else asks for the
        // client see the browser's address and program, never the web process's.
        context.Connection.RemoteIpAddress = IPAddress.TryParse(renewal.ClientAddress, out var address) ? address : null;
        context.Request.Headers.UserAgent = renewal.UserAgent;
        var client = new SignInClient(context.Connection.RemoteIpAddress?.ToString(), renewal.UserAgent);
        var renewals = context.RequestServices.GetRequiredService<ISignInRenewals>();
        var outcome = await renewals.RenewAsync(renewal.RefreshToken, provenGeneration: null, client, context.RequestAborted);
        await WriteAsync(context, RenewalResponse.Of(outcome));
    }

    /// <summary>
    /// Tells whether the signing key signs, and which one it is.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>A task that completes when it is answered.</returns>
    private static async Task TellHealthAsync(HttpContext context)
    {
        var services = context.RequestServices;
        var signs = await services.GetRequiredService<JwtKeyHealthCheck>().CheckHealthAsync(new HealthCheckContext(), context.RequestAborted);
        await WriteAsync(context, new BackChannelHealth(signs.Status == HealthStatus.Healthy, services.GetRequiredService<JwtSigningKey>().SecurityKey.KeyId));
    }

    /// <summary>
    /// Reads the request of a renewal, never more than <see cref="MaxRequest"/>.
    /// </summary>
    /// <param name="context">The request.</param>
    /// <returns>The request, or <see langword="null"/> for one that is none.</returns>
    private static async Task<RenewalRequest?> ReadAsync(HttpContext context)
    {
        var buffer = new byte[MaxRequest + 1];
        var length = await context.Request.Body.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, context.RequestAborted);
        if (length > MaxRequest)
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<RenewalRequest>(buffer.AsSpan(0, length), BackChannelJson.Options);
        }
        catch (JsonException)
        {
            // Told by the status alone: the message of the exception may quote the token.
            return null;
        }
    }

    /// <summary>
    /// Writes an answer.
    /// </summary>
    /// <typeparam name="T">Its contract.</typeparam>
    /// <param name="context">The request.</param>
    /// <param name="answer">The answer.</param>
    /// <returns>A task that completes when it is written.</returns>
    private static async Task WriteAsync<T>(HttpContext context, T answer)
    {
        var content = JsonSerializer.SerializeToUtf8Bytes(answer, BackChannelJson.Options);
        context.Response.ContentType = BackChannelJson.MediaType;
        context.Response.ContentLength = content.Length;
        context.Response.Headers.CacheControl = "no-store";
        await context.Response.Body.WriteAsync(content, context.RequestAborted);
    }

    /// <summary>
    /// Goes on with the trace of the browser's request, so the log and the audit entries of both processes name one.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>The activity, or <see langword="null"/> when no trace came.</returns>
    private static Activity? ContinueTrace(HttpRequest request)
        => TryReadTrace(request, out var trace)
            ? new Activity("back-channel").SetParentId(trace, ActivitySpanId.CreateRandom()).Start()
            : null;

    /// <summary>
    /// Reads the trace of a request.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <param name="trace">The trace.</param>
    /// <returns>Whether there is one.</returns>
    private static bool TryReadTrace(HttpRequest request, out ActivityTraceId trace)
    {
        var value = request.Headers[BackChannelRoutes.TraceHeader].ToString();
        if (value.Length == 32 && value.All(char.IsAsciiHexDigitLower) && value.Any(static digit => digit != '0'))
        {
            trace = ActivityTraceId.CreateFromString(value);
            return true;
        }

        trace = default;
        return false;
    }

    /// <summary>
    /// Logs a request that could not be answered.
    /// </summary>
    /// <param name="count">Such requests since the last line.</param>
    /// <param name="exception">The cause.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "A web process got no answer to a renewal: nobody is signed out, the sign-in is renewed when it asks again; {Count} such requests since the last line")]
    private partial void LogFailed(int count, Exception exception);
}
