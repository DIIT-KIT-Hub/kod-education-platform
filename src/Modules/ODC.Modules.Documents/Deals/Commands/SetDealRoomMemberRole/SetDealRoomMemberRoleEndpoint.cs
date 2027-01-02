using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.SetDealRoomMemberRole;

/// <summary>
/// <c>PUT /api/v1/deal-rooms/{id}/members/{userId}</c>.
/// </summary>
internal sealed class SetDealRoomMemberRoleEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPut("{id:guid}/members/{userId:guid}", HandleAsync)
            .RequirePermission(Permissions.Deals.Manage)
            .RequireRateLimiting(DealRoomRateLimitPolicies.Members);

    /// <summary>
    /// Changes what a person does in a deal room (409 <c>deal_room_last_lead</c>: a room keeps at least one lead).
    /// </summary>
    /// <param name="id">The room.</param>
    /// <param name="userId">The person.</param>
    /// <param name="body">The role.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        Guid userId,
        DealRoomMemberRoleRequestDto body,
        IRequestHandler<SetDealRoomMemberRoleCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new SetDealRoomMemberRoleCommand(id, userId, body.Role!.Value), cancellationToken)).ToNoContent();
}
