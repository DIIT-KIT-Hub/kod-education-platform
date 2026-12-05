using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using ODC.Web.Endpoints;
using ODC.Web.Infrastructure.Tenancy;
using ODC.Web.Shared.Kernel;
using ODC.Web.Shared.Localization;

namespace ODC.Web.Hosting;

/// <summary>
/// Converts unhandled exceptions of <c>/api</c> requests into RFC 9457 problem details without leaking internals.
/// Other requests fall through to the HTML error page. Text PostgreSQL cannot store (U+0000 that got past
/// <see cref="NulCharacters"/>) answers 400 <c>invalid_characters</c> instead of 500, and a change another request made
/// first (an optimistic concurrency token) 409 <c>concurrency</c>.
/// </summary>
/// <param name="problemDetails">The problem details service.</param>
/// <param name="logger">The logger.</param>
internal sealed partial class ApiExceptionHandler(IProblemDetailsService problemDetails, ILogger<ApiExceptionHandler> logger) : IExceptionHandler
{
    /// <inheritdoc />
    public async ValueTask<bool> TryHandleAsync(HttpContext httpContext, Exception exception, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);

        if (!httpContext.Request.Path.StartsWithSegments("/api", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        var invalidText = IsInvalidText(exception);
        var (status, detail) = exception switch
        {
            _ when invalidText => (StatusCodes.Status400BadRequest, NulCharacters.Refusal().Message),
            DomainException domain => (StatusCodes.Status400BadRequest, domain.Message),
            BadHttpRequestException bad => (bad.StatusCode, Texts.T("Некоректний запит.")),
            UnauthorizedAccessException => (StatusCodes.Status403Forbidden, Texts.T("Недостатньо прав для виконання дії.")),
            NoOrganizationException => (StatusCodes.Status409Conflict, Texts.T("Оберіть організацію: Ви не працюєте в жодній.")),
            DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, Texts.T("Дані щойно змінив інший користувач. Оновіть сторінку та спробуйте ще раз.")),
            OrganizationUnavailableException => (StatusCodes.Status503ServiceUnavailable, Texts.T("Одна з організацій зараз недоступна, тож зміну не перевірено в усіх. Спробуйте пізніше.")),
            _ => (StatusCodes.Status500InternalServerError, Texts.T("Сталася внутрішня помилка. Спробуйте пізніше.")),
        };

        if (status >= StatusCodes.Status500InternalServerError && exception is not OrganizationUnavailableException)
        {
            LogUnhandled(logger, httpContext.Request.Path, exception);
        }

        var problem = new ProblemDetails { Status = status, Detail = detail };
        if (exception is NoOrganizationException)
        {
            problem.Extensions["code"] = "no_organization";
        }
        else if (exception is OrganizationUnavailableException)
        {
            problem.Extensions["code"] = "organization_unavailable";
        }
        else if (exception is DbUpdateConcurrencyException)
        {
            problem.Extensions["code"] = "concurrency";
        }
        else if (invalidText)
        {
            problem.Extensions["code"] = NulCharacters.ErrorCode;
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
    /// Logs an unhandled exception.
    /// </summary>
    /// <param name="logger">The logger.</param>
    /// <param name="path">The request path.</param>
    /// <param name="exception">The exception.</param>
    [LoggerMessage(Level = LogLevel.Error, Message = "Unhandled exception for {Path}")]
    private static partial void LogUnhandled(ILogger logger, string path, Exception exception);
}
