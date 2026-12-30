using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Acquaintance.Domain;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Security;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Queries.PrintAcquaintanceSheet;

/// <summary>
/// <c>GET /api/v1/documents/{id}/acquaintance/rounds/{roundId}/sheet.pdf</c>.
/// </summary>
internal sealed class PrintAcquaintanceSheetEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/acquaintance/rounds/{roundId:guid}/sheet.pdf", HandleAsync)
            .RequireRateLimiting(RateLimitPolicies.ExpensiveReads)
            .RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint);

    /// <summary>
    /// Returns the sheet of a round as a PDF, for whoever keeps the rounds of the document: the document, the numbers and
    /// everybody the filters leave, up to 2 000 people.
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="roundId">The round.</param>
    /// <param name="unitId">Only people of this unit.</param>
    /// <param name="state">Only people in this state.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="response">The response.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <param name="inline">Whether the browser shows the PDF instead of saving it.</param>
    /// <returns>The PDF.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid roundId,
        Guid? unitId,
        AcquaintanceEntryState? state,
        IRequestHandler<PrintAcquaintanceSheetQuery, Result<DownloadableFile>> handler,
        HttpResponse response,
        CancellationToken cancellationToken,
        bool inline = false)
        => (await handler.HandleAsync(new PrintAcquaintanceSheetQuery(id, roundId, unitId, state), cancellationToken)).ToPrintedFile(response, inline);
}
