using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Counterparties.Queries.ExportCounterparties;

/// <summary>
/// <c>POST /api/v1/counterparties/exports</c>.
/// </summary>
internal sealed class ExportCounterpartiesEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("exports", HandleAsync)
            .RequirePermission(Permissions.Counterparties.Manage)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads);

    /// <summary>
    /// Orders a file of the directory, a row for each contact. The background service makes it; the person finds it among
    /// their jobs.
    /// </summary>
    /// <param name="body">The format and the filters.</param>
    /// <param name="desk">Orders the file.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>202 with the job that makes the file.</returns>
    private static Task<Results<Accepted<JobDto>, ProblemHttpResult>> HandleAsync(
        CounterpartyExportRequestDto body,
        IReportDesk desk,
        HttpContext context,
        CancellationToken cancellationToken)
        => desk.OrderAsync(new ExportCounterpartiesQuery(body.Search, body.Kind, body.IsActive, body.Format!.Value), context, cancellationToken);
}
