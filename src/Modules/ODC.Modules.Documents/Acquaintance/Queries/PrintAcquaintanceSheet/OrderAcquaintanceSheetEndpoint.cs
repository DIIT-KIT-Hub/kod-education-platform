using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Acquaintance.Queries.PrintAcquaintanceSheet;

/// <summary>
/// <c>POST /api/v1/documents/{id}/acquaintance/rounds/{roundId}/sheet.pdf</c>.
/// </summary>
internal sealed class OrderAcquaintanceSheetEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/acquaintance/rounds/{roundId:guid}/sheet.pdf", HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads)
            .RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint);

    /// <summary>
    /// Orders the sheet of a round as a file. The background service makes it; the person finds it
    /// among their jobs.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="roundId">The round.</param>
    /// <param name="unitId">Only people of this unit.</param>
    /// <param name="state">Only people in this state.</param>
    /// <param name="desk">Orders the file.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>202 with the job that makes the file.</returns>
    private static Task<Results<Accepted<JobDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid roundId,
        Guid? unitId,
        AcquaintanceEntryState? state,
        IReportDesk desk,
        HttpContext context,
        CancellationToken cancellationToken)
        => desk.OrderAsync(new PrintAcquaintanceSheetQuery(id, roundId, unitId, state), context, cancellationToken);
}
