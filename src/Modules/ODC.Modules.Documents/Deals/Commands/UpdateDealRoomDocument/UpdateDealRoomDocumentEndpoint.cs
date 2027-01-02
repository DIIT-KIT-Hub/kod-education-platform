using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.UpdateDealRoomDocument;

/// <summary>
/// <c>PUT /api/v1/deal-rooms/{id}/documents/{documentId}</c>.
/// </summary>
internal sealed class UpdateDealRoomDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/documents/{documentId:guid}", HandleAsync)
            .RequirePermission(Permissions.Deals.Manage)
            .RequireRateLimiting(DealRoomRateLimitPolicies.Documents);

    /// <summary>
    /// Shows or hides the draft of a document in an open deal room (only whoever manages the document), or moves it among the
    /// others.
    /// </summary>
    /// <param name="id">The room.</param>
    /// <param name="documentId">The document.</param>
    /// <param name="body">What to change.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid documentId,
        UpdateDealRoomDocumentRequestDto body,
        IRequestHandler<UpdateDealRoomDocumentCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateDealRoomDocumentCommand(id, documentId, body.ShowsDraft, body.Position), cancellationToken)).ToNoContent();
}
