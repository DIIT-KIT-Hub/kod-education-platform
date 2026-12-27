using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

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
    /// Exports the lines of a journal (at most 10 000; more answers 400 <c>export_too_large</c>).
    /// </summary>
    /// <param name="id">The journal.</param>
    /// <param name="body">The filters and the format.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        Guid id,
        JournalExportRequestDto body,
        IRequestHandler<ExportJournalQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new ExportJournalQuery(id, body), cancellationToken)).ToFile();
}
