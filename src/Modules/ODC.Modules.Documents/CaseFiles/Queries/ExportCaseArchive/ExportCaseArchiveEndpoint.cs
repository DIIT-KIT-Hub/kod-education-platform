using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Infrastructure.Jobs;
using ODC.Platform.Security;
using ODC.SharedKernel.Access;

namespace ODC.Modules.Documents.CaseFiles.Queries.ExportCaseArchive;

/// <summary>
/// <c>POST /api/v1/case-files/{id}/archive</c>.
/// </summary>
internal sealed class ExportCaseArchiveEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/archive", HandleAsync)
            .RequirePermission(Permissions.Documents.KeepCaseFiles)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads);

    /// <summary>
    /// Orders a case as a ZIP: the documents, their signatures, the protocols, the inventory and a manifest with the
    /// digests (403 <c>casefile_documents_hidden</c> when the user does not see every document of it). The background
    /// service makes it; the person finds it among their jobs.
    /// </summary>
    /// <param name="id">The case.</param>
    /// <param name="desk">Orders the file.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>202 with the job that makes the file.</returns>
    private static Task<Results<Accepted<JobDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        IReportDesk desk,
        HttpContext context,
        CancellationToken cancellationToken)
        => desk.OrderAsync(new ExportCaseArchiveQuery(id), context, cancellationToken);
}
