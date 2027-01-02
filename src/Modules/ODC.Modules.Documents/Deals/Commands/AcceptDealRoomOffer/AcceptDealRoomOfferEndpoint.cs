using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Deals.Services;
using ODC.Modules.Documents.Documents.Dtos;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.AcceptDealRoomOffer;

/// <summary>
/// <c>POST /api/v1/deal-rooms/{id}/offers/{offerId}/acceptance</c>.
/// </summary>
internal sealed class AcceptDealRoomOfferEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/offers/{offerId:guid}/acceptance", HandleAsync)
            .RequirePermission(Permissions.Documents.Create)
            .RequireRateLimiting(DealRoomRateLimitPolicies.Documents);

    /// <summary>
    /// Makes a draft document of an offered file; its author is the lead who accepts it. A file somebody decided on, or whose
    /// time is over, is 409 <c>deal_room_offer_decided</c>.
    /// </summary>
    /// <param name="id">The room.</param>
    /// <param name="offerId">The offer.</param>
    /// <param name="body">What the document is registered with.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the identifier of the document.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid offerId,
        AcceptDealRoomOfferRequestDto body,
        IRequestHandler<AcceptDealRoomOfferCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
    {
        var command = new AcceptDealRoomOfferCommand(id, offerId, body.Title, body.TypeId!.Value, body.OrganizationUnitId!.Value, DocumentFieldInputDto.Read(body.Fields));
        return (await handler.HandleAsync(command, cancellationToken)).ToCreated(static document => $"{ApiRoutes.Root}/documents/{document}");
    }
}
