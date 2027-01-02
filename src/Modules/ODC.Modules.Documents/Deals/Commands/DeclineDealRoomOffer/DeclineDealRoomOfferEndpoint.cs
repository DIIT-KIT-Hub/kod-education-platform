using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.DeclineDealRoomOffer;

/// <summary>
/// <c>POST /api/v1/deal-rooms/{id}/offers/{offerId}/refusal</c>.
/// </summary>
internal sealed class DeclineDealRoomOfferEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/offers/{offerId:guid}/refusal", HandleAsync)
            .RequirePermission(Permissions.Deals.Manage)
            .RequireRateLimiting(DealRoomRateLimitPolicies.Documents);

    /// <summary>
    /// Declines an offered file with a reason, also in a closed room. The file is deleted. One somebody decided on is 409
    /// <c>deal_room_offer_decided</c>.
    /// </summary>
    /// <param name="id">The room.</param>
    /// <param name="offerId">The offer.</param>
    /// <param name="body">The reason.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid offerId,
        DeclineDealRoomOfferRequestDto body,
        IRequestHandler<DeclineDealRoomOfferCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new DeclineDealRoomOfferCommand(id, offerId, body.Reason), cancellationToken)).ToNoContent();
}
