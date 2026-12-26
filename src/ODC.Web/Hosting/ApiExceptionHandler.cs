using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Files;
using ODC.Platform.Infrastructure.Identity.BackChannel;
using ODC.Platform.Infrastructure.Identity.Tokens;
using ODC.Platform.Infrastructure.Telemetry;
using ODC.Platform.Infrastructure.Tenancy.Across;
using ODC.Platform.Infrastructure.Tenancy.Routing;
using ODC.Platform.Security;
using ODC.Platform.Shared.Errors;
using ODC.SharedKernel.Domain;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Results;
using ODC.Web.Logging;
using ODC.Web.Realtime;
using StackExchange.Redis;

namespace ODC.Web.Hosting;

/// <summary>
/// Converts unhandled exceptions of <c>/api</c> requests into RFC 9457 problem details without leaking internals.
/// Of other requests only one that cannot be read (<see cref="BadHttpRequestException"/>: anybody can send it, without a
/// sign-in) is answered here the same way, with a line of the log once a minute instead of an error for each (review PIPE-02);
/// the rest falls through to the framework's handler. Text PostgreSQL cannot store (U+0000 that got past
/// <see cref="NulCharacters"/>) answers 400 <c>invalid_characters</c> instead of 500, a change another request made first
/// (an optimistic concurrency token) 409 <c>concurrency</c> and a row another request wrote first (a unique key) 409
/// <c>duplicate</c>, a pending sign-in another request completed first 401 <c>no_pending_sign_in</c> (review R1-Q05; the sign-in
/// slices answer it themselves, this covers every other path that ends a pending sign-in), a change of one's own account by
/// a sign-in that was ended meanwhile 401 <c>unauthenticated</c> like any request of it (review R1-A02), and a database
/// that did not answer in time, refused the connection or gave up a statement 503 <c>database_busy</c> with
/// <c>Retry-After</c> (logged as an error all the same). A live connection that cannot begin because the backplane does not
/// answer is 503 <c>realtime_unavailable</c>, with one warning a minute: every open page asks again until it is back, and the
/// readiness tells of it (<see cref="BackplaneHealthCheck"/>). A sign-in a web process could not renew because the
/// authentication server gave no answer is 503 <c>sign_in_unavailable</c>, told the same way: nobody is signed out by it, so no
/// cookie changes and nothing is cleared. Every answer carries a <c>code</c>.
/// </summary>
/// <param name="problemDetails">The problem details service.</param>
/// <param name="throttle">Keeps what anybody can cause from filling the log.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class ApiExceptionHandler(IProblemDetailsService problemDetails, LogThrottle throttle, ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    /// <summary>
    /// When to ask again after the authentication server gave no answer: a restart of it takes seconds.
    /// </summary>
    private static readonly TimeSpan SignInRetryAfter = TimeSpan.FromSeconds(2);

    /// <inheritdoc />
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        if (!httpContext.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            if (exception is not BadHttpRequestException unreadable)
            {
                return false;
            }

            if (throttle.Count("unreadable-request") is { } count)
            {
                var path = SecretPaths.Hide(httpContext.Request.Path.Value ?? string.Empty);
                LogUnreadable(logger, path, unreadable.StatusCode, count);
            }
        }

        var invalidText = IsInvalidText(exception);
        var withoutBackplane = httpContext.Request.Path.StartsWithSegments(LiveHub.Route, StringComparison.OrdinalIgnoreCase) && IsBackplaneAway(exception);

        // Every answer names a machine code the client can rely on, as the answers of the slices do.
        var (status, detail, code) = exception switch
        {
            _ when invalidText => (StatusCodes.Status400BadRequest, NulCharacters.Refusal().Message, NulCharacters.ErrorCode),
            DomainException domain => (StatusCodes.Status400BadRequest, domain.Message, "validation"),
            BadHttpRequestException bad => (bad.StatusCode, ApiEndpoints.UnreadableRequest(bad.StatusCode).Message, ApiEndpoints.UnreadableRequest(bad.StatusCode).Code),
            UnauthorizedAccessException => (StatusCodes.Status403Forbidden, Texts.T("У Вас немає дозволу на цю дію. Якщо вона потрібна для роботи, зверніться до адміністратора."), "forbidden"),
            PendingSignInTakenException or SignInRefusedException => (StatusCodes.Status401Unauthorized, Texts.T("Час на підтвердження входу минув. Увійдіть знову."), "no_pending_sign_in"),
            SignInEndedException => (StatusCodes.Status401Unauthorized, Texts.T("Увійдіть, щоб продовжити."), "unauthenticated"),
            NoOrganizationException => (StatusCodes.Status409Conflict, Texts.T("Ви не працюєте в жодній організації. Попросіть адміністратора призначити Вам посаду."), "no_organization"),
            DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, Error.Concurrency().Message, Error.Concurrency().Code),
            DbUpdateException update when DomainErrors.IsDuplicate(update) => (StatusCodes.Status409Conflict, Error.Duplicate().Message, Error.Duplicate().Code),
            SigningKeyUnavailableException => (StatusCodes.Status503ServiceUnavailable, Texts.T("Сервер зараз не може підтвердити вхід. Спробуйте ще раз за кілька секунд."), "signing_unavailable"),
            SignInUnavailableException => (StatusCodes.Status503ServiceUnavailable, Texts.T("Сервер входу зараз не відповідає. Спробуйте ще раз за кілька секунд: входити знову не потрібно."), "sign_in_unavailable"),
            OrganizationUnavailableException => (StatusCodes.Status503ServiceUnavailable, Texts.T("Одна з організацій зараз недоступна, тож зміну не перевірено в усіх. Спробуйте пізніше."), "organization_unavailable"),
            StorageUnavailableException => (StatusCodes.Status503ServiceUnavailable, Texts.T("Сховище файлів зараз недоступне. Спробуйте ще раз за хвилину."), "storage_unavailable"),
            _ when withoutBackplane => (StatusCodes.Status503ServiceUnavailable, LiveBackplaneMiddleware.Refusal(), LiveBackplaneMiddleware.Code),
            _ when IsDatabaseBusy(exception) => (StatusCodes.Status503ServiceUnavailable, Texts.T("База даних зараз перевантажена або недоступна. Спробуйте ще раз за кілька секунд."), "database_busy"),
            _ => (StatusCodes.Status500InternalServerError, Texts.T("Сталася помилка на сервері. Спробуйте пізніше."), "internal_error"),
        };

        if (withoutBackplane)
        {
            if (throttle.Count("backplane-away") is { } refused)
            {
                LogBackplaneAway(logger, refused, exception);
            }
        }
        else if (exception is SignInUnavailableException)
        {
            if (throttle.Count("sign-in-unavailable") is { } unanswered)
            {
                LogSignInUnavailable(logger, unanswered, exception);
            }
        }
        else if (status >= StatusCodes.Status500InternalServerError && exception is not OrganizationUnavailableException)
        {
            var path = SecretPaths.Hide(httpContext.Request.Path.Value ?? string.Empty);
            LogUnhandled(logger, path, exception);
        }

        var problem = new ProblemDetails { Status = status, Detail = detail };
        problem.Extensions["code"] = code;
        problem.Extensions["traceId"] = OdcTelemetry.CurrentTraceId() ?? httpContext.TraceIdentifier;
        RequestStatistics.Current?.Answered(code);
        if (exception is SignInUnavailableException)
        {
            problem.Extensions[RetryAfter.Member] = SignInRetryAfter;
        }

        if (exception is SignInEndedException)
        {
            // The browser whose sign-in ended forgets what it kept, as after the handler's own 401 (review JWT-N3).
            ClearSiteData.Write(httpContext.Response);
            BearerChallenge.Write(httpContext.Response, tokenRefused: true);
        }

        httpContext.Response.StatusCode = status;
        return await problemDetails.TryWriteAsync(new ProblemDetailsContext
        {
            HttpContext = httpContext,
            Exception = exception,
            ProblemDetails = problem,
        });
    }

    /// <summary>
    /// Whether PostgreSQL refused a text value (U+0000, or a character the database encoding lacks), at any depth.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <returns>The result.</returns>
    private static bool IsInvalidText(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: PostgresErrorCodes.CharacterNotInRepertoire or PostgresErrorCodes.UntranslatableCharacter })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether the database failed in a way that passes by itself, at any depth: no answer in time, no free connection, a
    /// broken or refused one, a deadlock, a statement past the role's <c>statement_timeout</c>. A cancelled request is none.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <returns>The result.</returns>
    private static bool IsDatabaseBusy(Exception exception)
    {
        for (Exception? current = exception; current is not null and not OperationCanceledException; current = current.InnerException)
        {
            if (current is PostgresException { SqlState: PostgresErrorCodes.QueryCanceled } or NpgsqlException { IsTransient: true })
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Whether Redis, the backplane of the live connections, did not answer, at any depth.
    /// </summary>
    /// <param name="exception">The exception.</param>
    /// <returns>The result.</returns>
    private static bool IsBackplaneAway(Exception exception)
    {
        for (Exception? current = exception; current is not null and not OperationCanceledException; current = current.InnerException)
        {
            if (current is RedisConnectionException or RedisTimeoutException)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Logs live connections refused while the backplane does not answer.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The refused ones since the last line.</param>
    /// <param name="exception">The newest failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The backplane (Realtime:Redis) does not answer: {Count} live connections were refused with 503 since the last line")]
    private static partial void LogBackplaneAway(ILogger logger, int count, Exception exception);

    /// <summary>
    /// Logs requests refused while the authentication server does not answer.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="count">The refused ones since the last line.</param>
    /// <param name="exception">The newest failure.</param>
    [LoggerMessage(Level = LogLevel.Warning, Message = "The authentication server (Authentication:Server) does not answer: {Count} requests whose sign-in had to be renewed were refused with 503 since the last line")]
    private static partial void LogSignInUnavailable(ILogger logger, int count, Exception exception);

    /// <summary>
    /// Logs requests outside the API that could not be read.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="path">The path of the newest one.</param>
    /// <param name="status">Its answer.</param>
    /// <param name="count">The requests since the last line.</param>
    [LoggerMessage(Level = LogLevel.Information, Message = "A request for {Path} could not be read and was answered {Status}; {Count} such requests outside the API since the last line")]
    private static partial void LogUnreadable(ILogger logger, string path, int status, int count);

    /// <summary>
    /// Logs an unhandled exception.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="path">The request path.</param>
    /// <param name="exception">The exception.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception for {Path}")]
    private static partial void LogUnhandled(ILogger logger, string path, Exception exception);
}
