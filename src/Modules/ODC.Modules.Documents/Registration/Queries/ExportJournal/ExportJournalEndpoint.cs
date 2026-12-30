using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.Registration.Queries.ExportJournal;

/// <summary>
/// <c>POST /api/v1/registration-journals/{id}/exports</c>.
/// </summary>
internal sealed class ExportJournalEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/exports", HandleAsync)
            .RequirePermission(Permissions.Documents.Register, Permissions.Documents.Manage)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads);

    /// <summary>
    /// Exports the lines of a journal. The background service makes the file; the person finds
    /// it among their jobs.
    /// </summary>
    /// <param name="id">The journal.</param>
    /// <param name="body">The filters and the format.</param>
    /// <param name="desk">Orders the file.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>202 with the job that makes the file.</returns>
    private static Task<Results<Accepted<JobDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        JournalExportRequestDto body,
        IReportDesk desk,
        HttpContext context,
        CancellationToken cancellationToken)
        => desk.OrderAsync(new ExportJournalQuery(id, body), context, cancellationToken);
}
