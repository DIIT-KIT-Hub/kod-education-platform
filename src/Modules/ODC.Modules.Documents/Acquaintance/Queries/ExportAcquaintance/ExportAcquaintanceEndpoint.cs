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
            .RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint)
            .WorksWhileReadOnly("a read: an export");

    /// <summary>
    /// Writes the people of a round to a file. A longer list than a file takes at once (10 000
    /// rows, 2 000 of a PDF) answers 400 <c>export_too_large</c>, or, when the request allows it with
    /// <c>Prefer: respond-async</c>, 202 with the job that makes the file.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="roundId">The round.</param>
    /// <param name="body">The format and the filters.</param>
    /// <param name="desk">Answers with the file or its job.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, or the job that makes it.</returns>
    private static Task<Results<FileStreamHttpResult, Accepted<JobDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid roundId,
        AcquaintanceExportRequestDto body,
        IReportDesk desk,
        HttpContext context,
        CancellationToken cancellationToken)
        => desk.AnswerAsync(new ExportAcquaintanceQuery(id, roundId, body.Format!.Value, body.UnitId, body.State), context, cancellationToken);
}
