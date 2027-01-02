using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.CreateDealRoom;

/// <summary>
/// <c>POST /api/v1/deal-rooms</c>.
/// </summary>
internal sealed class CreateDealRoomEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost(string.Empty, HandleAsync)
            .RequirePermission(Permissions.Deals.Manage)
            .RequireRateLimiting(DealRoomRateLimitPolicies.Rooms);

    /// <summary>
    /// Creates a deal room with its chat; whoever creates it leads it (400 <c>deal_room_limit</c> beyond 500 open ones).
    /// </summary>
    /// <param name="body">The room.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>201 with the new identifier.</returns>
    private static async Task<Results<Created<CreatedIdDto>, ProblemHttpResult>> HandleAsync(
        CreateDealRoomRequestDto body,
        IRequestHandler<CreateDealRoomCommand, Result<Guid>> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new CreateDealRoomCommand(body.Name, body.Description, body.OrganizationUnitId, body.CounterpartyIds ?? []), cancellationToken))
            .ToCreated(static id => $"{ApiRoutes.Root}/deal-rooms/{id}");
}
