using Microsoft.AspNetCore.Http.HttpResults;
using ODC.Modules.Documents.Deals.Domain;
using ODC.Modules.Documents.Deals.Services;
using ODC.Platform.Endpoints;
using ODC.Platform.Messaging;
using ODC.SharedKernel.Access;
using ODC.SharedKernel.Results;

namespace ODC.Modules.Documents.Deals.Commands.AddDealRoomMembers;

/// <summary>
/// <c>POST /api/v1/deal-rooms/{id}/members</c>.
/// </summary>
internal sealed class AddDealRoomMembersEndpoint : IEndpoint
{
    /// <inheritdoc />
    public static void Map(IEndpointRouteBuilder group)
        => group.MapPost("{id:guid}/members", HandleAsync)
            .RequirePermission(Permissions.Deals.Manage)
            .RequireRateLimiting(DealRoomRateLimitPolicies.Members);

    /// <summary>
    /// Lets people into an open deal room and its chat: they read its documents from now on. Only people of the organization
    /// lead a room (409 <c>deal_room_member_taken</c> when one is in it already, 400 <c>deal_room_member_limit</c> beyond 50).
    /// </summary>
    /// <param name="id">The room.</param>
    /// <param name="body">The people.</param>
    /// <param name="handler">The handler.</param>
    /// <param name="cancellationToken">The cancellation token.</param>
    /// <returns>204 on success.</returns>
    private static async Task<Results<NoContent, ProblemHttpResult>> HandleAsync(
        Guid id,
        AddDealRoomMembersRequestDto body,
        IRequestHandler<AddDealRoomMembersCommand, Result> handler,
        CancellationToken cancellationToken)
        => (await handler.HandleAsync(new AddDealRoomMembersCommand(id, body.UserIds, body.Role ?? DealRoomRole.Member), cancellationToken)).ToNoContent();
}
