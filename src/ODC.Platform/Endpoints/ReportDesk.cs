using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Infrastructure.Reporting;
using ODC.Platform.Security;
using ODC.Platform.Shared.Files;
using ODC.Platform.Shared.Identity;
using ODC.SharedKernel.Localization;
using ODC.SharedKernel.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Platform.Endpoints;

/// <summary>
/// <see cref="IReportDesk"/>. A program with an API key orders nothing: a job belongs to a person, who finds its file on
/// their page.
/// </summary>
/// <param name="kinds">The kinds of exports.</param>
/// <param name="orders">Writes the orders.</param>
/// <param name="store">The queue.</param>
/// <param name="user">The person.</param>
internal sealed class ReportDesk(JobKinds kinds, JobOrders orders, JobStore store, ICurrentUser user) : IReportDesk
{
    /// <summary>
    /// The header by which a request that is repeated is known (the draft of the IETF httpapi group).
    /// </summary>
    public const string RequestKeyHeader = "Idempotency-Key";

    /// <inheritdoc />
    public async Task<Results<Accepted<JobDto>, ProblemHttpResult>> OrderAsync<TQuery>(TQuery query, HttpContext context, CancellationToken cancellationToken)
        where TQuery : IQuery<Result<DownloadableFile>>
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(context);
        var kind = kinds.FindReport(typeof(TQuery)) ?? throw new InvalidOperationException($"No kind of jobs makes {typeof(TQuery).Name}: register it with AddReportJob.");
        if (context.User.ApiKeyId is not null || !kind.Allows(user))
        {
            return Error.Forbidden().ToProblem();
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

        if (context.RequestServices.GetService<IReportOrderCheck<TQuery>>() is { } check && await check.CheckAsync(query, cancellationToken) is { } refusal)
        {
            return refusal.ToProblem();
        }

        // A guest has no page of files. They are told so only of what they may see: anything else is not found, as everywhere.
        if (!orders.CanOrder)
        {
            return Error.Forbidden().ToProblem();
        }

        var ordered = await orders.AddAsync(kind, JobJson.Write(query), FormatOf(query) ?? kind.Format, null, steppedUp: false, requestKey, cancellationToken);
        return ordered.IsSuccess
            ? TypedResults.Accepted($"{ApiRoutes.Root}/jobs/{ordered.Value.Id}", JobMapping.ToDto(ordered.Value, await store.NowAsync(cancellationToken)))
            : ordered.Error.ToProblem();
    }

    /// <summary>
    /// The format a query asks for.
    /// </summary>
    /// <typeparam name="TQuery">The type of the query.</typeparam>
    /// <param name="query">The query.</param>
    /// <returns>The name of the format, or <see langword="null"/> when the query names none.</returns>
    private static string? FormatOf<TQuery>(TQuery query)
        => (typeof(TQuery).GetProperty("Format")?.GetValue(query) as ReportFormat?)?.ToString();
}
