using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Maintenance;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Domain.Maintenance;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Endpoints;

/// <summary>
/// <see cref="IReportDesk"/>: the export is always tried at once, with the small limit; only one that is too large, and only
/// for a caller that says <c>Prefer: respond-async</c>, becomes a job. A program with an API key is told to narrow its
/// request instead: a job belongs to a person.
/// </summary>
/// <param name="kinds">The kinds of exports.</param>
/// <param name="orders">Writes the orders.</param>
/// <param name="store">The queue.</param>
/// <param name="maintenance">Tells of a maintenance.</param>
/// <param name="bypass">Tells who works during one.</param>
/// <param name="time">The clock.</param>
internal sealed class ReportDesk(JobKinds kinds, JobOrders orders, JobStore store, MaintenanceState maintenance, MaintenanceBypass bypass, TimeProvider time) : IReportDesk
{
    /// <summary>
    /// The header by which a request that is repeated is known (the draft of the IETF httpapi group).
    /// </summary>
    public const string RequestKeyHeader = "Idempotency-Key";

    /// <summary>
    /// The preference of a caller that can wait for the result elsewhere (RFC 7240 §4.1).
    /// </summary>
    private const string RespondAsync = "respond-async";

    /// <inheritdoc />
    public async Task<Results<FileStreamHttpResult, Accepted<JobDto>, ProblemHttpResult>> AnswerAsync<TQuery>(TQuery query, HttpContext context, CancellationToken cancellationToken)
        where TQuery : IQuery<Result<DownloadableFile>>
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(context);
        var result = await context.RequestServices.GetRequiredService<IRequestHandler<TQuery, Result<DownloadableFile>>>().HandleAsync(query, cancellationToken);
        if (result.IsSuccess)
        {
            return TypedResults.File(result.Value.Content, result.Value.ContentType, result.Value.FileName, enableRangeProcessing: true);
        }

        if (result.Error.Code != ReportLimits.TooLargeCode
            || !PrefersAsync(context.Request)
            || kinds.FindReport(typeof(TQuery)) is not { } kind
            || context.User.ApiKeyId is not null
            || !orders.CanOrder)
        {
            return result.Error.ToProblem();
        }

        // An export is read, but a job is written: during a read-only maintenance the order is refused as any other change.
        var snapshot = maintenance.Snapshot;
        var now = time.GetUtcNow();
        if (snapshot.PhaseAt(now) is MaintenancePhase.ReadOnly or MaintenancePhase.Full && !bypass.IsOn(context, snapshot))
        {
            return MaintenanceRefusal.Describe(context, snapshot, now);
        }

        Guid? requestKey = null;
        if (context.Request.Headers.TryGetValue(RequestKeyHeader, out var given))
        {
            if (!Guid.TryParse(given.ToString(), out var key))
            {
                return Error.Validation(Texts.T("Запит сформовано неправильно. Оновіть сторінку та спробуйте ще раз."), JobOrders.RequestKeyCode).ToProblem();
            }

            requestKey = key;
        }

        var ordered = await orders.AddAsync(kind, JobJson.Write(query), FormatOf(query), null, steppedUp: false, requestKey, cancellationToken);
        if (!ordered.IsSuccess)
        {
            return ordered.Error.ToProblem();
        }

        context.Response.Headers["Preference-Applied"] = RespondAsync;
        return TypedResults.Accepted($"{ApiRoutes.Root}/jobs/{ordered.Value.Id}", JobMapping.ToDto(ordered.Value, await store.NowAsync(cancellationToken)));
    }

    /// <summary>
    /// Whether the caller can wait for the result elsewhere.
    /// </summary>
    /// <param name="request">The request.</param>
    /// <returns>Whether it says so.</returns>
    private static bool PrefersAsync(HttpRequest request)
        => request.Headers["Prefer"]
            .SelectMany(static value => (value ?? string.Empty).Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .Any(static preference => preference.Split(';')[0].Trim().Equals(RespondAsync, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// The format a query asks for, when it has one.
    /// </summary>
    /// <typeparam name="TQuery">The type of the query.</typeparam>
    /// <param name="query">The query.</param>
    /// <returns>The name of the format, or <see langword="null"/>.</returns>
    private static string? FormatOf<TQuery>(TQuery query)
        => typeof(TQuery).GetProperty("Format")?.GetValue(query) is ReportFormat format ? format.ToString() : null;
}
