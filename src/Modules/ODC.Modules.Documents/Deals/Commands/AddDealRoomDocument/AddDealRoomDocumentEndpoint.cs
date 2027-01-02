using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.AddDealRoomDocument;

/// <summary>
/// <c>POST /api/v1/deal-rooms/{id}/documents</c>.
/// </summary>
internal sealed class AddDealRoomDocumentEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/documents", HandleAsync)
            .RequirePermission(Permissions.Deals.Manage)
            .RequireRateLimiting(DealRoomRateLimitPolicies.Documents);

    /// <summary>
    /// Puts a document with its annexes into an open deal room: the members read it as it was last sent, guests too. Only a
    /// document the lead wrote or manages (409 <c>deal_room_document_unavailable</c>), once (409
    /// <c>deal_room_document_taken</c>), at most 200 (400 <c>deal_room_document_limit</c>).
    /// </summary>
    /// <param name="id">The room.</param>
    /// <param name="body">The document.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        AddDealRoomDocumentRequestDto body,
        IRequestHandler<AddDealRoomDocumentCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new AddDealRoomDocumentCommand(id, body.DocumentId!.Value, body.ShowsDraft is true), cancellationToken)).ToNoContent();
}
