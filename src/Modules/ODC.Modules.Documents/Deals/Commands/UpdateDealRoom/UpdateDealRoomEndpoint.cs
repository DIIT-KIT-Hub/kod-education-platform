using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.UpdateDealRoom;

/// <summary>
/// <c>PUT /api/v1/deal-rooms/{id}</c>.
/// </summary>
internal sealed class UpdateDealRoomEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}", HandleAsync)
            .RequirePermission(Permissions.Deals.Manage)
            .RequireRateLimiting(DealRoomRateLimitPolicies.Rooms);

    /// <summary>
    /// Changes an open deal room; its chat is renamed with it (409 <c>concurrency</c> for another revision, 409
    /// <c>deal_room_closed</c>).
    /// </summary>
    /// <param name="id">The room.</param>
    /// <param name="body">The room as it is to be.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        UpdateDealRoomRequestDto body,
        IRequestHandler<UpdateDealRoomCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new UpdateDealRoomCommand(id, body.Name, body.Description, body.CounterpartyIds ?? [], body.Revision), cancellationToken)).ToNoContent();
}
