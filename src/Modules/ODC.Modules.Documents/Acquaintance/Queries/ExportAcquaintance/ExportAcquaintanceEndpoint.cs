using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Acquaintance.Queries.ExportAcquaintance;

/// <summary>
/// <c>POST /api/v1/documents/{id}/acquaintance/rounds/{roundId}/exports</c>.
/// </summary>
internal sealed class ExportAcquaintanceEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/acquaintance/rounds/{roundId:guid}/exports", HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads)
            .RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint);

    /// <summary>
    /// Writes the people of a round to a file. The background service makes the file; the person finds
    /// it among their jobs.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="roundId">The round.</param>
    /// <param name="body">The format and the filters.</param>
    /// <param name="desk">Orders the file.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>202 with the job that makes the file.</returns>
    private static Task<Results<Accepted<JobDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid roundId,
        AcquaintanceExportRequestDto body,
        IReportDesk desk,
        HttpContext context,
        CancellationToken cancellationToken)
        => desk.OrderAsync(new ExportAcquaintanceQuery(id, roundId, body.Format!.Value, body.UnitId, body.State), context, cancellationToken);
}
