using System.Diagnostics;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Messaging;

/// <summary>
/// The outermost step of the pipeline: a logging scope for the request (its name, command or query, the user, the
/// organization), the request's safe values when it starts (identifiers, enums, numbers, flags and the sizes of lists —
/// never text: it may hold passwords, codes or personal data, OWASP ASVS), and how it ended: the time, the error type
/// and code of a failed result, the type of an exception. A changing request that succeeds is logged at Information, a
/// read at Debug, anything slower than a second as a warning, a refusal of access as a warning. The exception itself is
/// logged once by the exception handler. The same step opens the request's span (OpenTelemetry: <c>command
/// CreateDocument</c>, with the request's name, kind and organization and the person's identifier — no values of the
/// request), failed only for an exception or an unavailable service, records its duration and outcome
/// (<c>odc.request.duration</c>) and names the outermost request and its error code in the request's log line
/// (<see cref="RequestStatistics"/>).
/// </summary>
/// <typeparam name="TRequest">The request.</typeparam>
/// <typeparam name="TResponse">The answer.</typeparam>
/// <param name="inner">The next step.</param>
/// <param name="loggerFactory">Creates the <c>ODC.Platform.Messaging</c> logger.</param>
/// <param name="currentUser">The signed-in user (none for the server's own work or a container without one).</param>
/// <param name="organization">The organization of the request (none in a container without tenancy).</param>
/// <param name="metrics">The cabinet's metrics (none in a container without them).</param>
internal sealed partial class LoggingDecorator<TRequest, TResponse>(
    IRequestHandler<TRequest, TResponse> inner,
    ILoggerFactory loggerFactory,
    ICurrentUser? currentUser = null,
    OrganizationContext? organization = null,
    OdcMetrics? metrics = null)
    : IRequestHandler<TRequest, TResponse>
    where TRequest : IRequest<TResponse>
{
    /// <summary>
    /// A request slower than this is a warning.
    /// </summary>
    public const double SlowMilliseconds = 1000;

    /// <summary>
    /// The short name of the request type in log messages.
    /// </summary>
    private static readonly string RequestName = RequestNames.Of(typeof(TRequest));

    /// <summary>
    /// "command" for a request that changes something, else "query".
    /// </summary>
    private static readonly string Kind = IsCommand() ? "command" : "query";

    /// <summary>
    /// The name of the request's span: low in cardinality, as OpenTelemetry asks.
    /// </summary>
    private static readonly string SpanName = $"{Kind} {RequestName}";

    /// <summary>
    /// The logger shared by all requests.
    /// </summary>
    private readonly ILogger _logger = loggerFactory.CreateLogger("ODC.Platform.Messaging");

    /// <inheritdoc />
    public async Task<TResponse> HandleAsync(TRequest request, CancellationToken cancellationToken)
    {
        var userId = currentUser?.Id;
        var organizationCode = organization?.Current?.Code;
        using var scope = _logger.BeginScope(new Dictionary<string, object?>
        {
            ["Request"] = RequestName,
            ["RequestKind"] = Kind,
            ["UserId"] = userId,
            ["Organization"] = organizationCode,
        });
        using var activity = OdcTelemetry.Source.StartActivity(SpanName);
        if (activity is { IsAllDataRequested: true })
        {
            activity.SetTag(OdcTelemetry.RequestName, RequestName);
            activity.SetTag(OdcTelemetry.RequestKind, Kind);
            activity.SetTag(OdcTelemetry.Organization, organizationCode);
            activity.SetTag(OdcTelemetry.UserId, userId?.ToString());
        }

        RequestStatistics.Current?.Handling(RequestName);
        if (_logger.IsEnabled(LogLevel.Debug))
        {
            var values = RequestValues.Of(request);
            LogStarted(_logger, Kind, RequestName, values);
        }

        var started = Stopwatch.GetTimestamp();
        TResponse response;
        try
        {
            response = await inner.HandleAsync(request, cancellationToken);
        }
        catch (Exception exception)
        {
            var exceptionType = exception.GetType().Name;
            var failedAfter = Stopwatch.GetElapsedTime(started);
            LogThrew(_logger, Kind, RequestName, exceptionType, failedAfter.TotalMilliseconds);
            OdcTelemetry.Fail(activity, exception.GetType().FullName ?? exceptionType);
            metrics?.RecordRequest(RequestName, Kind, "exception", exceptionType, failedAfter);
            throw;
        }

        var duration = Stopwatch.GetElapsedTime(started);
        var elapsed = duration.TotalMilliseconds;
        if (response is IOutcome { Error: { } error })
        {
            var level = LevelOf(error.Type, elapsed);
            LogFailed(_logger, level, Kind, RequestName, error.Type, error.Code, elapsed);
            activity?.SetTag(OdcTelemetry.ErrorType, error.Code);
            if (error.Type == ErrorType.Unavailable)
            {
                // The server could not do it (a database down): a failure of the span; a refusal is an answer.
                OdcTelemetry.Fail(activity, error.Code);
            }

            metrics?.RecordRequest(RequestName, Kind, "failure", error.Code, duration);
            RequestStatistics.Current?.Answered(error.Code);
            return response;
        }

        metrics?.RecordRequest(RequestName, Kind, "success", null, duration);
        if (elapsed > SlowMilliseconds)
        {
            LogSlow(_logger, Kind, RequestName, elapsed);
        }
        else
        {
            LogHandled(_logger, Kind == "command" ? LogLevel.Information : LogLevel.Debug, Kind, RequestName, elapsed);
        }

        return response;
    }

    /// <summary>
    /// Whether the request changes something (a command).
    /// </summary>
    /// <returns>True for a command.</returns>
    private static bool IsCommand() =>
        typeof(TRequest).GetInterfaces().Any(static i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(ICommand<>));

    /// <summary>
    /// The level of a failed result: a refusal of access, a limit or an unavailable service is a warning, a slow one too;
    /// the rest (validation, not found, conflict) is the ordinary answer of a request.
    /// </summary>
    /// <param name="type">The error type.</param>
    /// <param name="elapsed">The duration in milliseconds.</param>
    /// <returns>The level.</returns>
    private static LogLevel LevelOf(ErrorType type, double elapsed) =>
        type is ErrorType.Forbidden or ErrorType.Unauthorized or ErrorType.TooManyRequests or ErrorType.Unavailable || elapsed > SlowMilliseconds
            ? LogLevel.Warning
            : LogLevel.Information;

    /// <summary>
    /// Logs a request as it starts, with its safe values.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="requestKind">Command or query.</param>
    /// <param name="request">The request name.</param>
    /// <param name="values">The request's safe values.</param>
    [LoggerMessage(Level = LogLevel.Debug, Message = "Handling {RequestKind} {Request} {@Values}")]
    private static partial void LogStarted(ILogger logger, string requestKind, string request, IReadOnlyDictionary<string, object?> values);

    /// <summary>
    /// Logs a handled request.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="level">Information for a command, Debug for a query.</param>
    /// <param name="requestKind">Command or query.</param>
    /// <param name="request">The request name.</param>
    /// <param name="elapsed">The duration in milliseconds.</param>
    [LoggerMessage(Message = "{RequestKind} {Request} handled in {Elapsed:0.0} ms")]
    private static partial void LogHandled(ILogger logger, LogLevel level, string requestKind, string request, double elapsed);

    /// <summary>
    /// Logs a request that succeeded slowly.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="requestKind">Command or query.</param>
    /// <param name="request">The request name.</param>
    /// <param name="elapsed">The duration in milliseconds.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "{RequestKind} {Request} was slow: {Elapsed:0.0} ms")]
    private static partial void LogSlow(ILogger logger, string requestKind, string request, double elapsed);

    /// <summary>
    /// Logs a request that ended with an error result.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="level">The level (<see cref="LevelOf"/>).</param>
    /// <param name="requestKind">Command or query.</param>
    /// <param name="request">The request name.</param>
    /// <param name="errorType">The error type.</param>
    /// <param name="code">The error code.</param>
    /// <param name="elapsed">The duration in milliseconds.</param>
    [LoggerMessage(Message = "{RequestKind} {Request} failed: {ErrorType} {Code} in {Elapsed:0.0} ms")]
    private static partial void LogFailed(ILogger logger, LogLevel level, string requestKind, string request, ErrorType errorType, string code, double elapsed);

    /// <summary>
    /// Logs a request that threw (the exception handler logs the exception itself).
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="requestKind">Command or query.</param>
    /// <param name="request">The request name.</param>
    /// <param name="exceptionType">The exception's type.</param>
    /// <param name="elapsed">The duration in milliseconds.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "{RequestKind} {Request} threw {ExceptionType} after {Elapsed:0.0} ms")]
    private static partial void LogThrew(ILogger logger, string requestKind, string request, string exceptionType, double elapsed);
}
