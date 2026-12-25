using System.Net.Mime;
using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.Platform.Shared.Files;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Acquaintance.Queries.DownloadAcquaintanceSignature;

/// <summary>
/// <c>GET /api/v1/documents/{id}/acquaintance/rounds/{roundId}/entries/{entryId}/signature</c>.
/// </summary>
internal sealed class DownloadAcquaintanceSignatureEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapGet("{id:guid}/acquaintance/rounds/{roundId:guid}/entries/{entryId:guid}/signature", HandleAsync)
            .RequirePermission(Permissions.Documents.Create, Permissions.Documents.Manage, Permissions.Documents.Acquaint)
            .Produces(StatusCodes.Status200OK, contentType: MediaTypeNames.Application.Octet)
            .WithLongAnswer();

    /// <summary>
    /// Downloads the signed statement of an acknowledgement (<c>.p7s</c>, the statement inside it).
    /// </summary>
    /// <param name="id">The document.</param>
    /// <param name="roundId">The round.</param>
    /// <param name="entryId">The person's place in it.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>The file.</returns>
    private static async Task<Results<FileStreamHttpResult, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid roundId,
        Guid entryId,
        IRequestHandler<DownloadAcquaintanceSignatureQuery, Result<DownloadableFile>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DownloadAcquaintanceSignatureQuery(id, roundId, entryId), cancellationToken)).ToFile();
}
