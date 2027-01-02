using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.RemoveDealRoomDocument;

/// <summary>
/// <c>DELETE /api/v1/deal-rooms/{id}/documents/{documentId}</c>.
/// </summary>
internal sealed class RemoveDealRoomDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapDelete("{id:guid}/documents/{documentId:guid}", HandleAsync)
            .RequireRateLimiting(DealRoomRateLimitPolicies.Documents);

    /// <summary>
    /// Takes a document out of a deal room in any state (its leads, and whoever manages the document even outside the room).
    /// The document itself stays as it is.
    /// </summary>
    /// <param name="id">The room.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid documentId,
        IRequestHandler<RemoveDealRoomDocumentCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new RemoveDealRoomDocumentCommand(id, documentId), cancellationToken)).ToNoContent();
}
