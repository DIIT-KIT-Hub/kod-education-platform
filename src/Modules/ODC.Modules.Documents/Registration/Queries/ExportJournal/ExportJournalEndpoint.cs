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
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads)
            .WorksWhileReadOnly("a read: an export");

    /// <summary>
    /// Exports the lines of a journal. A longer list than a file takes at once (10 000
    /// rows, 2 000 of a PDF) answers 400 <c>export_too_large</c>, or, when the request allows it with
    /// <c>Prefer: respond-async</c>, 202 with the job that makes the file.
    /// </summary>
    /// <param name="id">The journal.</param>
    /// <param name="body">The filters and the format.</param>
    /// <param name="desk">Answers with the file or its job.</param>
    /// <param name="context">The request.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file, or the job that makes it.</returns>
    private static Task<Results<FileStreamHttpResult, Accepted<JobDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        JournalExportRequestDto body,
        IReportDesk desk,
        HttpContext context,
        CancellationToken cancellationToken)
        => desk.AnswerAsync(new ExportJournalQuery(id, body), context, cancellationToken);
}
